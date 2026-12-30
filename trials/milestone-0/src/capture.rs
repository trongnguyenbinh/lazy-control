use crate::{Outcome, ask};
use ashpd::desktop::Session;
use ashpd::desktop::input_capture::{Barrier, BarrierID, BarrierPosition, Capabilities, CreateSessionOptions, InputCapture, ReleaseOptions};
use futures_util::StreamExt;
use reis::ei;
use reis::event::{DeviceCapability, EiEvent};
use std::os::unix::net::UnixStream;
use std::time::Duration;
use tokio::io::{AsyncBufReadExt, BufReader};
use tokio::time::{Instant, sleep, sleep_until, timeout};

const ROUNDS: usize = 10;
const ESCAPE: u32 = 1;
const HOLD_LIMIT: Duration = Duration::from_secs(8);
const ROUND_LIMIT: Duration = Duration::from_secs(40);
const QUIET: Duration = Duration::from_millis(500);

struct Edge {
    portal: InputCapture,
    session: Session<InputCapture>,
    context: ei::Context,
    _connection: reis::event::Connection,
    events: reis::tokio::EiConvertEventStream,
    x: i32,
    middle: i32,
}

async fn open() -> Outcome<Edge> {
    let portal = InputCapture::new().await?;
    let wanted = CreateSessionOptions::default().set_capabilities(Capabilities::KEYBOARD | Capabilities::POINTER);
    let (session, _) = portal.create_session(None, wanted).await?;
    let stream = UnixStream::from(portal.connect_to_eis(&session, Default::default()).await?);
    stream.set_nonblocking(true)?;
    let context = ei::Context::new(stream)?;
    let (connection, events) = context.handshake_tokio("lazy-control-test", ei::handshake::ContextType::Receiver).await?;
    let zones = portal.zones(&session, Default::default()).await?.response()?;
    let zone = zones.regions().iter().max_by_key(|zone| zone.x_offset() + zone.width() as i32).ok_or("no screen")?;
    let (x, top, height) = (zone.x_offset() + zone.width() as i32, zone.y_offset(), zone.height() as i32);
    let barrier = Barrier::new(BarrierID::new(1).ok_or("barrier")?, BarrierPosition::new(x, top, x, top + height - 1));
    let answer = portal.set_pointer_barriers(&session, &[barrier], zones.zone_set(), Default::default()).await?.response()?;
    if !answer.failed_barriers().is_empty() {
        return Err("the edge was refused".into());
    }
    Ok(Edge { portal, session, context, _connection: connection, events, x, middle: top + height / 2 })
}

fn bind(context: &ei::Context, event: &EiEvent) {
    if let EiEvent::SeatAdded(added) = event {
        added.seat.bind_capabilities(DeviceCapability::Pointer | DeviceCapability::Keyboard | DeviceCapability::Button | DeviceCapability::Scroll);
        let _ = context.flush();
    }
}

fn is_input(event: &EiEvent) -> bool {
    matches!(event, EiEvent::PointerMotion(_) | EiEvent::KeyboardKey(_) | EiEvent::Button(_))
}

fn is_escape(event: &EiEvent) -> bool {
    matches!(event, EiEvent::KeyboardKey(key) if key.key == ESCAPE && key.state == ei::keyboard::KeyState::Press)
}

pub async fn by_escape() -> Outcome<()> {
    println!("Bấm Allow trong hộp thoại nếu có.");
    let mut edge = open().await?;
    let mut activated = Box::pin(edge.portal.receive_activated().await?);
    edge.portal.enable(&edge.session, Default::default()).await?;
    println!("Làm {ROUNDS} lần: đẩy chuột sát mép PHẢI, lắc chuột, bấm Esc, rồi di chuột lại.");
    println!("Nếu Esc không ăn, máy tự nhả sau {} giây.", HOLD_LIMIT.as_secs());
    let mut released = 0;
    for round in 1..=ROUNDS {
        let start = Instant::now() + ROUND_LIMIT;
        let held = loop {
            tokio::select! {
                _ = sleep_until(start) => break None,
                Some(held) = activated.next() => break Some(held),
                Some(event) = edge.events.next() => bind(&edge.context, &event?),
            }
        };
        let Some(held) = held else {
            println!("lần {round}: không thấy chuột chạm mép, bỏ qua");
            continue;
        };
        let until = Instant::now() + HOLD_LIMIT;
        let by_escape = loop {
            tokio::select! {
                _ = sleep_until(until) => break false,
                Some(event) = edge.events.next() => if is_escape(&event?) { break true },
            }
        };
        let place = (edge.x as f64 - 80.0, edge.middle as f64);
        let options = ReleaseOptions::default().set_activation_id(held.activation_id()).set_cursor_position(place);
        edge.portal.release(&edge.session, options).await?;
        sleep(QUIET).await;
        while let Ok(Some(event)) = timeout(Duration::from_millis(1), edge.events.next()).await {
            event?;
        }
        let still_held = timeout(QUIET, async {
            while let Some(Ok(event)) = edge.events.next().await {
                if is_input(&event) {
                    return true;
                }
            }
            false
        })
        .await
        .unwrap_or(false);
        let is_good = by_escape && !still_held;
        released += is_good as usize;
        println!(
            "lần {round}: {}",
            if is_good {
                "ĐẠT"
            } else if by_escape {
                "HỎNG, vẫn còn giữ chuột"
            } else {
                "HỎNG, không nhận được Esc"
            }
        );
    }
    edge.portal.disable(&edge.session, Default::default()).await?;
    println!("KẾT QUẢ esc: {released}/{ROUNDS}");
    Ok(())
}

pub async fn child() -> Outcome<()> {
    let mut edge = open().await?;
    let mut activated = Box::pin(edge.portal.receive_activated().await?);
    edge.portal.enable(&edge.session, Default::default()).await?;
    println!("ready");
    loop {
        tokio::select! {
            Some(_) = activated.next() => println!("held"),
            Some(event) = edge.events.next() => bind(&edge.context, &event?),
            _ = sleep(ROUND_LIMIT) => return Err("no touch of the edge".into()),
        }
    }
}

pub async fn by_crash() -> Outcome<()> {
    println!("Làm {ROUNDS} lần: bấm Allow, đẩy chuột sát mép PHẢI. Chương trình tự chết sau nửa giây.");
    println!("Chuột phải tự quay về. Lần sau chạm mép được nghĩa là lần trước đã nhả.");
    let mut held = 0;
    for round in 1..=ROUNDS {
        let mut child =
            tokio::process::Command::new(std::env::current_exe()?).arg("crash-child").stdout(std::process::Stdio::piped()).kill_on_drop(true).spawn()?;
        let mut lines = BufReader::new(child.stdout.take().ok_or("no output")?).lines();
        let is_held = timeout(ROUND_LIMIT * 2, async {
            while let Ok(Some(line)) = lines.next_line().await {
                match line.as_str() {
                    "ready" => println!("lần {round}: đẩy chuột vào mép phải"),
                    "held" => return true,
                    _ => {}
                }
            }
            false
        })
        .await
        .unwrap_or(false);
        if is_held {
            sleep(QUIET).await;
        }
        child.kill().await?;
        held += is_held as usize;
        println!("lần {round}: {}", if is_held { "đã giữ rồi bị tắt đột ngột" } else { "không giữ được chuột" });
    }
    let answer = ask("Giờ chuột và bàn phím có chạy bình thường không? Gõ y hoặc n rồi Enter:").await;
    let released = if answer == "y" { held } else { held.saturating_sub(1) };
    println!("KẾT QUẢ crash: {released}/{ROUNDS}");
    Ok(())
}
