use crate::{Outcome, ask};
use ashpd::desktop::clipboard::{Clipboard, SetSelectionOptions};
use ashpd::desktop::remote_desktop::{DeviceType, KeyState, RemoteDesktop, SelectDevicesOptions};
use ashpd::desktop::{PersistMode, Session};
use futures_util::StreamExt;
use std::fs::File;
use std::io::{Read, Write};
use std::os::fd::OwnedFd;
use std::sync::{Arc, Mutex};
use std::time::Duration;
use tokio::sync::Notify;
use tokio::time::{sleep, timeout};

const PHRASE: &str = "Tiếng Việt có dấu";
const TEXT: &str = "text/plain;charset=utf-8";
const OFFERED: &[&str] = &[TEXT, "UTF8_STRING", "text/plain"];
const CONTROL: i32 = 0xffe3;
const SHIFT: i32 = 0xffe1;
const RETURN: i32 = 0xff0d;
const KEY_GAP: Duration = Duration::from_millis(12);
const PASTE_LIMIT: Duration = Duration::from_millis(400);
const SETTLE: Duration = Duration::from_millis(60);
const FOCUS_TIME: u64 = 6;

struct Typist {
    portal: RemoteDesktop,
    clipboard: Clipboard,
    session: Session<RemoteDesktop>,
    offered: Mutex<String>,
    is_fetched: Notify,
}

fn put(target: OwnedFd, text: String) -> std::io::Result<()> {
    File::from(target).write_all(text.as_bytes())
}

fn take(source: OwnedFd) -> std::io::Result<String> {
    let mut text = String::new();
    File::from(source).read_to_string(&mut text)?;
    Ok(text)
}

impl Typist {
    async fn serve(self: Arc<Self>) -> Outcome<()> {
        let mut asked = Box::pin(self.clipboard.receive_selection_transfer::<RemoteDesktop>().await?);
        while let Some((_, _, serial)) = asked.next().await {
            let text = self.offered.lock().unwrap().clone();
            let target = self.clipboard.selection_write(&self.session, serial).await?;
            let is_done = tokio::task::spawn_blocking(move || put(target.into(), text)).await?.is_ok();
            self.clipboard.selection_write_done(&self.session, serial, is_done).await?;
            self.is_fetched.notify_one();
        }
        Ok(())
    }

    async fn key(&self, key: i32, state: KeyState) -> Outcome<()> {
        self.portal.notify_keyboard_keysym(&self.session, key, state, Default::default()).await?;
        sleep(KEY_GAP).await;
        Ok(())
    }

    async fn press(&self, held: &[i32], key: i32) -> Outcome<()> {
        for &modifier in held {
            self.key(modifier, KeyState::Pressed).await?;
        }
        self.key(key, KeyState::Pressed).await?;
        self.key(key, KeyState::Released).await?;
        for &modifier in held.iter().rev() {
            self.key(modifier, KeyState::Released).await?;
        }
        Ok(())
    }

    async fn paste(&self, word: &str, held: &[i32]) -> Outcome<()> {
        *self.offered.lock().unwrap() = word.to_owned();
        self.clipboard.set_selection(&self.session, SetSelectionOptions::default().set_mime_types(OFFERED)).await?;
        sleep(SETTLE).await;
        let _ = timeout(Duration::ZERO, self.is_fetched.notified()).await;
        self.press(held, 'v' as i32).await?;
        let _ = timeout(PASTE_LIMIT, self.is_fetched.notified()).await;
        sleep(SETTLE).await;
        Ok(())
    }

    async fn write(&self, held: &[i32]) -> Outcome<()> {
        for word in PHRASE.split_inclusive(' ') {
            if word.is_ascii() {
                for letter in word.chars() {
                    self.press(&[], letter as i32).await?;
                }
            } else {
                self.paste(word, held).await?;
            }
        }
        Ok(())
    }

    async fn copy_all(&self) -> Outcome<String> {
        self.press(&[CONTROL], 'a' as i32).await?;
        self.press(&[CONTROL], 'c' as i32).await?;
        sleep(PASTE_LIMIT).await;
        let source = self.clipboard.selection_read(&self.session, TEXT).await?;
        Ok(timeout(Duration::from_secs(2), tokio::task::spawn_blocking(move || take(source.into()))).await???)
    }
}

fn verdict(place: &str, got: &str) -> usize {
    let is_same = got.trim() == PHRASE;
    let count = got.trim().chars().count();
    println!("{place}: {}", if is_same { "ĐẠT".into() } else { format!("HỎNG, nhận {count} ký tự, cần {}", PHRASE.chars().count()) });
    is_same as usize
}

pub async fn run() -> Outcome<()> {
    println!("Mở sẵn Text Editor với trang TRỐNG và một thẻ trình duyệt mới. Clipboard hiện tại sẽ bị thay.");
    println!("Trong hộp thoại: bật cho phép điều khiển VÀ Allow Clipboard Access, rồi bấm Share.");
    let (portal, clipboard) = (RemoteDesktop::new().await?, Clipboard::new().await?);
    let session = portal.create_session(Default::default()).await?;
    let wanted = SelectDevicesOptions::default().set_devices(DeviceType::KEYBOARD | DeviceType::POINTER).set_persist_mode(PersistMode::DoNot);
    portal.select_devices(&session, wanted).await?;
    clipboard.request(&session, Default::default()).await?;
    let started = portal.start(&session, None, Default::default()).await?.response()?;
    if !started.is_clipboard_enabled() {
        println!("KẾT QUẢ type: chưa bật Allow Clipboard Access, chạy lại");
        return Ok(());
    }
    let typist = Arc::new(Typist { portal, clipboard, session, offered: Mutex::default(), is_fetched: Notify::new() });
    let serving = tokio::task::LocalSet::new();
    serving.spawn_local(typist.clone().serve_quietly());
    serving.run_until(check(&typist)).await?;
    typist.session.close().await?;
    Ok(())
}

impl Typist {
    async fn serve_quietly(self: Arc<Self>) {
        if self.serve().await.is_err() {
            println!("Không đưa được chữ cho app.");
        }
    }
}

async fn check(typist: &Arc<Typist>) -> Outcome<()> {
    println!("1/3: bấm vào cửa sổ terminal này rồi bỏ tay khỏi bàn phím {FOCUS_TIME} giây.");
    sleep(Duration::from_secs(FOCUS_TIME)).await;
    let read = tokio::task::spawn_local(ask(""));
    typist.write(&[CONTROL, SHIFT]).await?;
    typist.press(&[], RETURN).await?;
    let mut good = verdict("terminal", &timeout(Duration::from_secs(5), read).await.unwrap_or(Ok(String::new()))?);
    for (step, place) in [("2/3", "Text Editor"), ("3/3", "ô địa chỉ trình duyệt")] {
        println!("{step}: bấm vào {place}, bỏ tay khỏi bàn phím. Có {FOCUS_TIME} giây.");
        sleep(Duration::from_secs(FOCUS_TIME)).await;
        typist.write(&[CONTROL]).await?;
        good += verdict(place, &typist.copy_all().await.unwrap_or_default());
    }
    println!("KẾT QUẢ type: {good}/3");
    Ok(())
}
