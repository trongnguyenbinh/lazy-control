use crate::layout::{Wheel, barriers, fraction};
use crate::start::{Access, Failure, Outcome};
use ashpd::desktop::Session;
use ashpd::desktop::input_capture::{
    Activated, ActivatedBarrier, Barrier, BarrierID, BarrierPosition, Capabilities, CreateSessionOptions, InputCapture, ReleaseOptions,
};
use futures_util::StreamExt;
use lazy_app::{ControlView, DeviceKind, Engine, LinkState, ScreenRect, Side};
use lazy_desk::keys;
use reis::ei;
use reis::event::{DeviceCapability, EiEvent};
use std::os::unix::net::UnixStream;
use std::sync::Arc;
use std::time::{Duration, Instant};
use tokio::sync::mpsc::UnboundedReceiver;

const CHECK: Duration = Duration::from_millis(500);
const ANSWER_LIMIT: Duration = Duration::from_millis(1500);
const BUTTONS: [(u32, u8); 5] = [(0x110, 1), (0x111, 2), (0x112, 4), (0x113, 8), (0x114, 16)];

pub enum Wish {
    Allow,
    Free { x: f64, y: f64 },
    Arrange,
}

pub async fn run(engine: Arc<Engine>, mut wishes: UnboundedReceiver<Wish>, access: Arc<Access>) {
    while let Some(wish) = wishes.recv().await {
        if !matches!(wish, Wish::Allow) {
            continue;
        }
        let result = follow(&engine, &mut wishes, &access).await;
        engine.note(format!("capture ended: {}", result.as_ref().map_or_else(|error| error.to_string(), |()| "closed".into())));
        access.captures(false);
        if result.is_err() {
            access.failed(Failure::Capture);
        }
        engine.come_home();
    }
}

struct Held {
    id: Option<u32>,
    since: Instant,
}

struct Capture<'a> {
    engine: &'a Engine,
    portal: &'a InputCapture,
    session: &'a Session<InputCapture>,
    screens: Vec<ScreenRect>,
    sides: Vec<Side>,
    lines: Vec<Side>,
    held: Option<Held>,
    wheel: Wheel,
}

async fn follow(engine: &Engine, wishes: &mut UnboundedReceiver<Wish>, access: &Access) -> Outcome<()> {
    let portal = InputCapture::new().await?;
    let wanted = CreateSessionOptions::default().set_capabilities(Capabilities::KEYBOARD | Capabilities::POINTER);
    let (session, _) = portal.create_session(None, wanted).await?;
    let stream = UnixStream::from(portal.connect_to_eis(&session, Default::default()).await?);
    stream.set_nonblocking(true)?;
    let context = ei::Context::new(stream)?;
    let (_connection, mut events) = context.handshake_tokio("lazy-control", ei::handshake::ContextType::Receiver).await?;
    let mut activated = Box::pin(portal.receive_activated().await?);
    let mut deactivated = Box::pin(portal.receive_deactivated().await?);
    let mut changed = Box::pin(portal.receive_zones_changed().await?);
    let mut closed = Box::pin(session.receive_closed().await?);
    let mut check = tokio::time::interval(CHECK);
    let mut capture =
        Capture { engine, portal: &portal, session: &session, screens: Vec::new(), sides: Vec::new(), lines: Vec::new(), held: None, wheel: Wheel::default() };
    access.captures(true);
    capture.arrange(true).await?;
    loop {
        tokio::select! {
            _ = closed.next() => return Ok(()),
            wish = wishes.recv() => match wish {
                None => return Ok(()),
                Some(Wish::Allow) => {}
                Some(Wish::Arrange) => capture.arrange(false).await?,
                Some(Wish::Free { x, y }) => capture.release(Some((x, y))).await?,
            },
            Some(event) = activated.next() => capture.touched(&event).await?,
            Some(event) = deactivated.next() => {
                if capture.held.as_ref().is_some_and(|held| held.id == event.activation_id()) {
                    capture.held = None;
                    engine.note("GNOME ended the capture".into());
                    engine.come_home();
                }
            }
            Some(_) = changed.next() => {
                engine.note("the screens changed".into());
                engine.come_home();
                capture.arrange(true).await?;
            }
            event = events.next() => {
                let event = event.ok_or("the input stream ended")??;
                if let EiEvent::SeatAdded(added) = &event {
                    added.seat.bind_capabilities(
                        DeviceCapability::Pointer | DeviceCapability::Keyboard | DeviceCapability::Button | DeviceCapability::Scroll,
                    );
                    context.flush()?;
                }
                capture.input(&event);
            }
            _ = check.tick() => {
                let is_lost = capture.held.as_ref().is_some_and(|held| held.since.elapsed() > ANSWER_LIMIT);
                if is_lost && !matches!(engine.snapshot().control, ControlView::There { .. }) {
                    capture.release(None).await?;
                }
            }
        }
    }
}

impl Capture<'_> {
    async fn arrange(&mut self, is_forced: bool) -> Outcome<()> {
        let snapshot = self.engine.snapshot();
        let is_guest = matches!(snapshot.control, ControlView::Guest { .. });
        let is_near = |link: LinkState, kind: DeviceKind| link == LinkState::Connected && kind == DeviceKind::Computer && !is_guest;
        let sides: Vec<Side> = snapshot.devices.iter().filter(|device| is_near(device.link, device.kind)).filter_map(|device| device.side).collect();
        if !is_forced && sides == self.sides {
            return Ok(());
        }
        self.sides = sides;
        if self.sides.is_empty() {
            self.engine.detail("barriers off".into());
            self.portal.disable(self.session, Default::default()).await?;
            return Ok(());
        }
        let zones = self.portal.zones(self.session, Default::default()).await?.response()?;
        self.screens = zones
            .regions()
            .iter()
            .map(|zone| ScreenRect { x: zone.x_offset() as f64, y: zone.y_offset() as f64, width: zone.width() as f64, height: zone.height() as f64 })
            .collect();
        let lines: Vec<_> = self.sides.iter().flat_map(|side| barriers(&self.screens, *side).into_iter().map(|line| (*side, line))).collect();
        self.lines = lines.iter().map(|(side, _)| *side).collect();
        let wanted: Vec<Barrier> = lines
            .iter()
            .zip(1..)
            .filter_map(|((_, (x1, y1, x2, y2)), number)| Some(Barrier::new(BarrierID::new(number)?, BarrierPosition::new(*x1, *y1, *x2, *y2))))
            .collect();
        self.portal.set_pointer_barriers(self.session, &wanted, zones.zone_set(), Default::default()).await?.response()?;
        self.portal.enable(self.session, Default::default()).await?;
        self.engine.detail("barriers on".into());
        Ok(())
    }

    async fn touched(&mut self, event: &Activated) -> Outcome<()> {
        self.engine.detail(format!("a barrier is touched at {:?}", event.cursor_position()));
        self.held = Some(Held { id: event.activation_id(), since: Instant::now() });
        self.wheel = Wheel::default();
        let known = match event.barrier_id() {
            Some(ActivatedBarrier::Barrier(id)) => self.lines.get(id.get() as usize - 1).copied(),
            _ => None,
        };
        let side = known.or(self.lines.first().copied());
        let is_guest = matches!(self.engine.snapshot().control, ControlView::Guest { .. });
        let (Some(side), Some((x, y)), false) = (side, event.cursor_position(), is_guest) else { return self.release(None).await };
        self.engine.edge_touched(side, fraction(&self.screens, side, (x as f64, y as f64)));
        Ok(())
    }

    async fn release(&mut self, place: Option<(f64, f64)>) -> Outcome<()> {
        if let Some(held) = self.held.take() {
            let options = ReleaseOptions::default().set_activation_id(held.id).set_cursor_position(place);
            self.portal.release(self.session, options).await?;
        }
        Ok(())
    }

    fn input(&mut self, event: &EiEvent) {
        if self.held.is_none() {
            return;
        }
        match event {
            EiEvent::PointerMotion(motion) => {
                self.engine.local_moved(0.0, 0.0, motion.dx as f64, motion.dy as f64);
            }
            EiEvent::Button(button) => {
                if let Some((_, own)) = BUTTONS.iter().find(|(code, _)| *code == button.button) {
                    self.engine.local_button(*own, button.state == ei::button::ButtonState::Press);
                }
            }
            EiEvent::ScrollDiscrete(scroll) => {
                let (vertical, horizontal) = self.wheel.units(scroll.discrete_dx, scroll.discrete_dy);
                self.engine.local_scrolled(vertical, horizontal);
            }
            EiEvent::ScrollDelta(scroll) => {
                let (vertical, horizontal) = self.wheel.pixels(scroll.dx, scroll.dy);
                self.engine.local_scrolled(vertical, horizontal);
            }
            EiEvent::KeyboardKey(key) => {
                let (code, is_down) = (key.key as u16, key.state == ei::keyboard::KeyState::Press);
                if let Some(usage) = keys::from_linux(code) {
                    self.engine.local_key(usage, is_down);
                } else if let Some(usage) = keys::media_from_linux(code).filter(|_| is_down) {
                    self.engine.local_media(usage);
                }
            }
            _ => {}
        }
    }
}
