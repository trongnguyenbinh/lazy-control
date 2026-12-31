use crate::hello::Device;
use crate::message::{Connection, Enter, Kind, Message, Readiness, is_clipboard, refusal_of_manage};
use crate::node::{Event, Shared};
use crate::session_end::EndReason;
use crate::tls::{Channel, Receiver, Sender};
use std::io;
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};
use tokio::sync::{Notify, mpsc, oneshot};

const MOST_INPUTS: u32 = 2000;
const INPUT_TIME: Duration = Duration::from_secs(1);
const REST_TIME: Duration = Duration::from_millis(200);
const WORTH_TELLING: Duration = Duration::from_millis(500);

#[derive(Default)]
pub(crate) struct Inputs {
    since: Option<Instant>,
    count: u32,
}

impl Inputs {
    pub fn is_too_much(&mut self, now: Instant) -> bool {
        if self.since.is_none_or(|since| now.duration_since(since) >= INPUT_TIME) {
            (self.since, self.count) = (Some(now), 0);
        }
        self.count += 1;
        self.count > MOST_INPUTS
    }
}

#[derive(Default)]
pub(crate) struct Told {
    pub inputs: Inputs,
    pub is_quiet: bool,
    pub short_since: Option<Instant>,
    pub reply: Option<oneshot::Sender<bool>>,
    pub readiness: Option<Readiness>,
    pub takes_clipboard: bool,
    pub data: Option<Sender>,
}

pub(crate) struct Session {
    pub id: String,
    pub name: String,
    pub device: Device,
    pub version: i64,
    pub token: String,
    pub is_own: bool,
    pub sender: Sender,
    pub attach: mpsc::Sender<Channel>,
    pub stop: Notify,
    pub changed: Notify,
    pub told: Mutex<Told>,
    pub telling: tokio::sync::Mutex<()>,
}

impl Session {
    pub fn shorten(&self, is_short: bool) {
        self.told.lock().unwrap().short_since = is_short.then(Instant::now);
        self.changed.notify_one();
    }

    pub fn is_quiet(&self) -> bool {
        self.told.lock().unwrap().is_quiet
    }

    pub fn reply(&self, is_accepted: bool) {
        if let Some(reply) = self.told.lock().unwrap().reply.take() {
            let _ = reply.send(is_accepted);
        }
    }

    pub async fn run(self: Arc<Self>, shared: Arc<Shared>, mut control: Receiver, data: Option<Receiver>, mut attached: mpsc::Receiver<Channel>) {
        let (end, reason) = tokio::select! {
            ended = self.serve(&shared, &mut control, data, &mut attached) => {
                if ended.as_ref().is_err_and(is_closed) {
                    let _ = tokio::time::timeout(REST_TIME, self.hear_the_rest(&shared, &mut control)).await;
                }
                ended.err().map_or((EndReason::There, String::new()), |error| (EndReason::of(&error), error.to_string()))
            }
            _ = self.stop.notified() => (EndReason::Here, "stopped on this side".to_owned()),
        };
        let quiet = control.last_heard.elapsed().as_millis();
        self.reply(false);
        shared.ended(&self, end, format!("{reason}; last heard {quiet} ms ago")).await;
    }

    async fn hear_the_rest(&self, shared: &Shared, control: &mut Receiver) -> io::Result<()> {
        loop {
            let message = control.next(Connection::Session).await?;
            self.handle(shared, message).await?;
        }
    }

    async fn serve(&self, shared: &Shared, control: &mut Receiver, mut data: Option<Receiver>, attached: &mut mpsc::Receiver<Channel>) -> io::Result<()> {
        shared.greet(self).await?;
        loop {
            let before = control.last_heard;
            let wait = self.keep_alive(shared, before).await?;
            tokio::select! {
                message = control.next(Connection::Session) => {
                    self.heard(shared, before, control.last_heard).await;
                    self.handle(shared, message?).await?;
                }
                message = read(&mut data) => self.take_clipboard(shared, message?).await,
                Some(channel) = attached.recv(), if data.is_none() => {
                    self.told.lock().unwrap().data = Some(channel.sender);
                    data = Some(channel.receiver);
                }
                _ = tokio::time::sleep(wait) => {}
                _ = self.changed.notified() => {}
            }
        }
    }

    async fn keep_alive(&self, shared: &Shared, heard: Instant) -> io::Result<std::time::Duration> {
        let short_since = self.told.lock().unwrap().short_since;
        let times = &shared.times;
        if heard.elapsed() >= times.silence {
            return Err(io::Error::new(io::ErrorKind::TimedOut, "silent"));
        }
        let (alive, left) = match short_since {
            Some(since) => {
                let quiet = heard.max(since).elapsed();
                if quiet >= times.control_silence {
                    self.end_control(shared, quiet).await?;
                    return Ok(Duration::ZERO);
                }
                (times.control_alive, times.control_silence - quiet)
            }
            None => (times.alive, times.silence.saturating_sub(heard.elapsed())),
        };
        if self.sender.last_sent().elapsed() >= alive {
            self.sender.send(&Message::new(Kind::Alive, [])).await?;
        }
        Ok(left.min(alive.saturating_sub(self.sender.last_sent().elapsed())))
    }

    async fn end_control(&self, shared: &Shared, quiet: Duration) -> io::Result<()> {
        {
            let mut told = self.told.lock().unwrap();
            (told.is_quiet, told.short_since) = (true, None);
        }
        self.reply(false);
        shared.tell(Event::Quiet { id: self.id.clone(), lasted: quiet, is_over: false }).await;
        if shared.release(&self.id, true).await {
            self.sender.send(&Message::new(Kind::TakeBack, [])).await?;
        }
        if shared.stop_controlling(&self.id) {
            shared.tell(Event::TakenBack { id: self.id.clone() }).await;
            self.sender.send(&Message::new(Kind::Leave, [])).await?;
        }
        Ok(())
    }

    async fn heard(&self, shared: &Shared, before: Instant, now: Instant) {
        let (was_quiet, since) = {
            let mut told = self.told.lock().unwrap();
            (std::mem::take(&mut told.is_quiet), told.short_since)
        };
        let from = match since {
            Some(since) => before.max(since),
            None if was_quiet => before,
            None => return,
        };
        let lasted = now.saturating_duration_since(from);
        if lasted >= WORTH_TELLING {
            shared.tell(Event::Quiet { id: self.id.clone(), lasted, is_over: true }).await;
        }
    }

    async fn handle(&self, shared: &Shared, message: Message) -> io::Result<()> {
        match message.kind {
            Kind::Enter => {
                let enter = Enter::read(&message.content)?;
                let turn = shared.enter_asked(self);
                let is_accepted = turn.is_some();
                if let Some(turn) = turn {
                    shared.tell(Event::Controlled { id: self.id.clone(), by: Some(enter), turn }).await;
                }
                self.sender.send(&Message::flag(Kind::EnterReply, is_accepted)).await?;
                if is_accepted {
                    self.sender.send(&Message::new(Kind::Alive, [])).await?;
                }
            }
            Kind::Leave => {
                if shared.release(&self.id, false).await {
                    self.shorten(false);
                }
            }
            Kind::Report => shared.input(self, message).await?,
            Kind::Write if self.device == Device::Phone => shared.input(self, message).await?,
            Kind::EnterReply => self.reply(message.is_on()),
            Kind::TakeBack => {
                self.reply(false);
                if shared.stop_controlling(&self.id) {
                    self.shorten(false);
                    shared.tell(Event::TakenBack { id: self.id.clone() }).await;
                }
            }
            Kind::Edge | Kind::Blocked if shared.is_controlling(&self.id) => shared.tell(Event::Answer { id: self.id.clone(), message }).await,
            Kind::ControlState if self.device != shared.device => {
                let readiness = crate::message::ControlState::read(&message.content)?.readiness;
                self.told.lock().unwrap().readiness = Some(readiness);
                shared.tell(Event::Readiness { id: self.id.clone(), readiness }).await;
                if readiness != Readiness::Ready {
                    self.reply(false);
                    if shared.stop_controlling(&self.id) {
                        self.shorten(false);
                        shared.tell(Event::TakenBack { id: self.id.clone() }).await;
                    }
                }
            }
            Kind::ClipboardOn if self.device != shared.device => {
                self.told.lock().unwrap().takes_clipboard = message.is_on();
                shared.tell(Event::TakesClipboard { id: self.id.clone() }).await;
            }
            Kind::Place if self.device == Device::Pc => shared.tell(Event::Place { id: self.id.clone(), edge: message.content[0] }).await,
            Kind::Manage => self.sender.send(&refusal_of_manage(&message.content)?).await?,
            _ => {}
        }
        Ok(())
    }

    async fn take_clipboard(&self, shared: &Shared, message: Message) {
        if !shared.rights_of(&self.id).sends_clipboard {
            return;
        }
        if !is_clipboard(message.kind, &message.content) {
            self.stop.notify_one();
        } else if message.kind == Kind::Text {
            shared.tell(Event::Clipboard { id: self.id.clone(), message }).await;
        }
    }
}

fn is_closed(error: &io::Error) -> bool {
    matches!(error.kind(), io::ErrorKind::UnexpectedEof | io::ErrorKind::BrokenPipe | io::ErrorKind::ConnectionReset)
}

async fn read(data: &mut Option<Receiver>) -> io::Result<Message> {
    match data {
        Some(receiver) => receiver.next(Connection::Data).await,
        None => std::future::pending().await,
    }
}
