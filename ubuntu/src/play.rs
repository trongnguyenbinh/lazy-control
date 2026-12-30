use crate::hands::Hands;
use crate::layout::keys_of;
use crate::start::{Access, Failure, Outcome, Screens};
use ashpd::desktop::clipboard::{Clipboard, SetSelectionOptions};
use ashpd::desktop::remote_desktop::{DeviceType, RemoteDesktop, SelectDevicesOptions};
use ashpd::desktop::{PersistMode, Session};
use futures_util::StreamExt;
use gtk::gio::{self, prelude::*};
use lazy_app::{Engine, LinkState, Played, Ticket};
use lazy_desk::keys;
use lazy_link::known::write_private;
use reis::tokio::EiConvertEventStream;
use std::cell::{Cell, RefCell};
use std::fs::File;
use std::io::{Read, Write};
use std::os::fd::OwnedFd;
use std::os::unix::net::UnixStream;
use std::path::{Path, PathBuf};
use std::rc::Rc;
use std::sync::Arc;
use std::time::Duration;
use tokio::sync::Notify;
use tokio::sync::mpsc::UnboundedReceiver;
use tokio::time::{sleep, timeout};

const TEXT: &str = "text/plain;charset=utf-8";
const TEXT_NAMES: [&str; 3] = [TEXT, "UTF8_STRING", "text/plain"];
const SECRET: &str = "x-kde-passwordManagerHint";
const KEPT: [&str; 6] = [TEXT, "UTF8_STRING", "text/plain", "text/html", "image/png", SECRET];
const CONTROL: u16 = 29;
const LETTER_V: u16 = 47;
const KEY_GAP: Duration = Duration::from_millis(12);
const PASTE_LIMIT: Duration = Duration::from_millis(400);
const SETTLE: Duration = Duration::from_millis(60);
const READ_LIMIT: Duration = Duration::from_secs(1);
const BUTTONS: [(u8, u32); 5] = [(1, 0x110), (2, 0x111), (4, 0x112), (8, 0x113), (16, 0x114)];

pub enum Wish {
    Allow,
    Play(Played, Arc<Ticket>),
    Clipboard(String),
}

type Contents = Vec<(String, Arc<[u8]>)>;

struct Player {
    engine: Arc<Engine>,
    hands: Hands,
    session: Session<RemoteDesktop>,
    clipboard: Option<Clipboard>,
    offered: RefCell<Contents>,
    kept: RefCell<Contents>,
    names: RefCell<Vec<String>>,
    is_owner: Cell<bool>,
    fetched: Notify,
}

async fn on_disk<T: Send + 'static>(token: &Path, work: impl FnOnce(&Path) -> T + Send + 'static) -> Outcome<T> {
    let token = token.to_owned();
    Ok(tokio::task::spawn_blocking(move || work(&token)).await?)
}

fn read_token(token: &Path) -> Option<String> {
    std::fs::read_to_string(token).ok()
}

fn forget_token(token: &Path) {
    let _ = std::fs::remove_file(token);
}

pub async fn run(engine: Arc<Engine>, mut wishes: UnboundedReceiver<Wish>, access: Arc<Access>, screens: Screens, folder: PathBuf) {
    let token = folder.join("control.token");
    let mut is_wanted = on_disk(&token, Path::exists).await.unwrap_or(false);
    loop {
        while !is_wanted {
            match wishes.recv().await {
                Some(wish) => is_wanted = matches!(wish, Wish::Allow),
                None => return,
            }
        }
        is_wanted = false;
        match open(&engine, &screens, &token).await {
            Ok((player, mut events)) => {
                access.plays(true, player.clipboard.is_some());
                let result = Rc::new(player).follow(&mut wishes, &mut events).await;
                engine.note(format!("control ended: {}", result.as_ref().map_or_else(|error| error.to_string(), |()| "closed".into())));
                access.plays(false, false);
                if result.is_err() {
                    access.failed(Failure::Control);
                }
            }
            Err(_) => {
                let _ = on_disk(&token, forget_token).await;
                access.failed(Failure::Control);
            }
        }
    }
}

async fn open(engine: &Arc<Engine>, screens: &Screens, token: &Path) -> Outcome<(Player, EiConvertEventStream)> {
    let (portal, clipboard) = (RemoteDesktop::new().await?, Clipboard::new().await?);
    let session = portal.create_session(Default::default()).await?;
    let saved = on_disk(token, read_token).await?;
    let wanted = SelectDevicesOptions::default()
        .set_devices(DeviceType::KEYBOARD | DeviceType::POINTER)
        .set_persist_mode(PersistMode::ExplicitlyRevoked)
        .set_restore_token(saved.as_deref());
    portal.select_devices(&session, wanted).await?;
    clipboard.request(&session, Default::default()).await?;
    let started = portal.start(&session, None, Default::default()).await?.response()?;
    if let Some(new) = started.restore_token().map(str::to_owned) {
        on_disk(token, move |token| write_private(token, new.as_bytes())).await??;
    }
    let stream = UnixStream::from(portal.connect_to_eis(&session, Default::default()).await?);
    let (hands, events) = Hands::open(stream, screens.clone()).await?;
    let player = Player {
        engine: engine.clone(),
        hands,
        session,
        clipboard: started.is_clipboard_enabled().then_some(clipboard),
        offered: RefCell::default(),
        kept: RefCell::default(),
        names: RefCell::default(),
        is_owner: Cell::new(false),
        fetched: Notify::new(),
    };
    Ok((player, events))
}

fn put(target: OwnedFd, content: &[u8]) -> std::io::Result<()> {
    File::from(target).write_all(content)
}

fn take(source: OwnedFd) -> std::io::Result<Vec<u8>> {
    let mut content = Vec::new();
    File::from(source).read_to_end(&mut content)?;
    Ok(content)
}

fn saved(schema: &str, key: &str) -> Vec<String> {
    let known = gio::SettingsSchemaSource::default().and_then(|source| source.lookup(schema, true));
    if !known.is_some_and(|known| known.has_key(key)) {
        return Vec::new();
    }
    let value = gio::Settings::new(schema).value(key);
    value.get::<Vec<String>>().or_else(|| value.get::<String>().map(|one| vec![one])).unwrap_or_default()
}

fn text_contents(text: &str) -> Contents {
    let bytes: Arc<[u8]> = text.as_bytes().into();
    TEXT_NAMES.iter().map(|name| (name.to_string(), bytes.clone())).collect()
}

fn typed_contents(text: &str) -> Contents {
    let mut contents = text_contents(text);
    contents.push((SECRET.to_owned(), b"secret".as_slice().into()));
    contents
}

impl Player {
    async fn follow(self: Rc<Self>, wishes: &mut UnboundedReceiver<Wish>, events: &mut EiConvertEventStream) -> Outcome<()> {
        let mut closed = Box::pin(self.session.receive_closed().await?);
        let clipboard = self.clone().follow_clipboard();
        tokio::pin!(clipboard);
        let mut is_following = true;
        let playing = async {
            let mut next = None;
            loop {
                let Some(wish) = (match next.take() {
                    Some(wish) => Some(wish),
                    None => wishes.recv().await,
                }) else {
                    return Ok(());
                };
                match wish {
                    Wish::Allow => {}
                    Wish::Clipboard(text) => {
                        *self.kept.borrow_mut() = text_contents(&text);
                        self.offer(text_contents(&text)).await?;
                    }
                    Wish::Play(_, ticket) if !ticket.starts() => {}
                    Wish::Play(Played::Move { mut x, mut y, mut dx, mut dy }, _) => {
                        while let Ok(following) = wishes.try_recv() {
                            if let Wish::Play(Played::Move { x: new_x, y: new_y, dx: more_x, dy: more_y }, ticket) = following {
                                if ticket.starts() {
                                    (x, y) = (new_x, new_y);
                                    dx += more_x;
                                    dy += more_y;
                                }
                            } else {
                                next = Some(following);
                                break;
                            }
                        }
                        self.hands.moved(x, y, dx, dy)?;
                    }
                    Wish::Play(played, ticket) => self.play(played, &ticket).await?,
                }
            }
        };
        tokio::pin!(playing);
        loop {
            tokio::select! {
                _ = closed.next() => return Ok(()),
                result = &mut playing => return result,
                event = events.next() => self.hands.hear(&event.ok_or("the control stream ended")??)?,
                _ = &mut clipboard, if is_following => is_following = false,
            }
        }
    }

    async fn play(&self, played: Played, ticket: &Ticket) -> Outcome<()> {
        match played {
            Played::Stay => self.hands.stay(),
            Played::Place { x, y } => self.hands.place(x, y)?,
            Played::Move { x, y, dx, dy } => self.hands.moved(x, y, dx, dy)?,
            Played::Button { button, down, .. } => {
                if let Some((_, code)) = BUTTONS.iter().find(|(own, _)| *own == button) {
                    self.hands.button(*code, down)?;
                }
            }
            Played::Scroll { vertical, horizontal } => self.hands.scroll(vertical, horizontal)?,
            Played::Key { usage, down } => {
                if let Some(code) = keys::to_linux(usage) {
                    self.hands.key(code, down)?;
                }
            }
            Played::Media { usage, down } => {
                if let Some(code) = keys::media_to_linux(usage) {
                    self.hands.key(code, down)?;
                }
            }
            Played::Text { text } => self.paste(&text, ticket).await?,
            Played::Gesture { gesture } => {
                let keys = keys_of(gesture, saved).unwrap_or_default();
                for (code, is_down) in keys.iter().map(|code| (*code, true)).chain(keys.iter().rev().map(|code| (*code, false))) {
                    self.hands.key(code, is_down)?;
                    sleep(KEY_GAP).await;
                }
            }
        }
        Ok(())
    }

    async fn paste(&self, text: &str, ticket: &Ticket) -> Outcome<()> {
        if self.clipboard.is_none() {
            return Ok(());
        }
        if !self.is_owner.get() {
            let kept = self.read_all().await;
            *self.kept.borrow_mut() = kept;
        }
        self.offer(typed_contents(text)).await?;
        sleep(SETTLE).await;
        let _ = timeout(Duration::ZERO, self.fetched.notified()).await;
        if !ticket.is_over() {
            for (code, is_down) in [(CONTROL, true), (LETTER_V, true), (LETTER_V, false), (CONTROL, false)] {
                self.hands.key(code, is_down)?;
                sleep(KEY_GAP).await;
            }
            let _ = timeout(PASTE_LIMIT, self.fetched.notified()).await;
            sleep(SETTLE).await;
        }
        let kept = self.kept.borrow().clone();
        self.offer(kept).await
    }

    async fn offer(&self, contents: Contents) -> Outcome<()> {
        let Some(clipboard) = &self.clipboard else { return Ok(()) };
        let names: Vec<String> = contents.iter().map(|(name, _)| name.clone()).collect();
        *self.offered.borrow_mut() = contents;
        self.is_owner.set(true);
        let names: Vec<&str> = names.iter().map(String::as_str).collect();
        clipboard.set_selection(&self.session, SetSelectionOptions::default().set_mime_types(&names)).await?;
        Ok(())
    }

    async fn read(&self, name: &str) -> Option<Vec<u8>> {
        let source = self.clipboard.as_ref()?.selection_read(&self.session, name).await.ok()?;
        timeout(READ_LIMIT, tokio::task::spawn_blocking(move || take(source.into()))).await.ok()?.ok()?.ok()
    }

    async fn read_all(&self) -> Contents {
        let names = self.names.borrow().clone();
        let mut contents = Contents::new();
        for name in names.iter().filter(|name| KEPT.contains(&name.as_str())) {
            if let Some(content) = self.read(name).await {
                contents.push((name.clone(), content.into()));
            }
        }
        contents
    }

    async fn follow_clipboard(self: Rc<Self>) -> Outcome<()> {
        let Some(clipboard) = &self.clipboard else { return Ok(()) };
        let mut asked = Box::pin(clipboard.receive_selection_transfer::<RemoteDesktop>().await?);
        let mut changed = Box::pin(clipboard.receive_selection_owner_changed::<RemoteDesktop>().await?);
        loop {
            tokio::select! {
                Some((_, name, serial)) = asked.next() => self.serve(clipboard, &name, serial).await?,
                Some((_, change)) = changed.next() => {
                    let is_owner = change.session_is_owner().unwrap_or(false);
                    self.is_owner.set(is_owner);
                    if !is_owner {
                        *self.names.borrow_mut() = change.mime_types().to_vec();
                        self.tell_copied().await;
                    }
                }
                else => return Ok(()),
            }
        }
    }

    async fn serve(&self, clipboard: &Clipboard, name: &str, serial: u32) -> Outcome<()> {
        let found = self.offered.borrow().iter().find(|(own, _)| own == name).map(|(_, content)| content.clone());
        let is_done = match found {
            Some(content) => {
                let target = clipboard.selection_write(&self.session, serial).await?;
                tokio::task::spawn_blocking(move || put(target.into(), &content)).await?.is_ok()
            }
            None => false,
        };
        clipboard.selection_write_done(&self.session, serial, is_done).await?;
        self.fetched.notify_one();
        Ok(())
    }

    async fn tell_copied(&self) {
        let is_wanted = self.engine.snapshot().devices.iter().any(|device| device.link == LinkState::Connected && device.rights.gets_clipboard);
        let name = {
            let names = self.names.borrow();
            let is_secret = names.iter().any(|name| name == SECRET);
            TEXT_NAMES.iter().find(|name| !is_secret && names.iter().any(|offered| offered == *name)).copied()
        };
        let Some(name) = name.filter(|_| is_wanted) else { return };
        if let Some(text) = self.read(name).await.and_then(|content| String::from_utf8(content).ok()) {
            self.engine.copied(text);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn slow_disk(token: &Path) -> PathBuf {
        std::thread::sleep(Duration::from_millis(200));
        token.to_owned()
    }

    #[tokio::test]
    async fn a_slow_disk_does_not_hold_the_mouse_and_keyboard() {
        let slow = on_disk(Path::new("token"), slow_disk);
        tokio::pin!(slow);
        let mut turns = 0;
        let found = loop {
            tokio::select! {
                found = &mut slow => break found.unwrap(),
                _ = sleep(Duration::from_millis(5)) => turns += 1,
            }
        };
        assert_eq!(found, Path::new("token"));
        assert!(turns >= 5, "{turns}");
    }

    #[test]
    fn typed_text_is_marked_so_that_clipboard_histories_leave_it_out() {
        let of = |contents: Contents, name: &str| contents.into_iter().find(|(own, _)| own == name).map(|(_, content)| content.to_vec());
        assert_eq!(of(typed_contents("mật khẩu"), SECRET).as_deref(), Some(b"secret".as_slice()));
        assert_eq!(of(typed_contents("mật khẩu"), TEXT).as_deref(), Some("mật khẩu".as_bytes()));
        assert_eq!(of(text_contents("chữ"), SECRET), None);
    }
}
