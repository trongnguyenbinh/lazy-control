use crate::layout::steps_to;
use crate::start::{Outcome, Screens};
use futures_util::StreamExt;
use reis::ei;
use reis::event::{Connection, Device, DeviceCapability, EiEvent};
use reis::tokio::EiConvertEventStream;
use std::cell::{Cell, RefCell};
use std::io;
use std::os::unix::net::UnixStream;
use std::time::{Duration, Instant};
use tokio::time::timeout;

const READY_LIMIT: Duration = Duration::from_secs(3);
const UNITS_PER_STEP: i32 = 120;
const PHONE_STEP: f32 = 6.0;

pub struct Hands {
    connection: Connection,
    devices: RefCell<Vec<Device>>,
    screens: Screens,
    is_placed: Cell<bool>,
    emulations: Cell<u32>,
    since: Instant,
}

impl Hands {
    pub async fn open(stream: UnixStream, screens: Screens) -> Outcome<(Hands, EiConvertEventStream)> {
        stream.set_nonblocking(true)?;
        let context = ei::Context::new(stream)?;
        let (connection, mut events) = context.handshake_tokio("lazy-control", ei::handshake::ContextType::Sender).await?;
        let (devices, since) = (RefCell::default(), Instant::now());
        let hands = Hands { connection, devices, screens, is_placed: Cell::new(false), emulations: Cell::new(0), since };
        let ready = async {
            while !hands.is_ready() {
                hands.hear(&events.next().await.ok_or("the control stream ended")??)?;
            }
            Outcome::Ok(())
        };
        timeout(READY_LIMIT, ready).await??;
        Ok((hands, events))
    }

    fn is_ready(&self) -> bool {
        self.find::<ei::PointerAbsolute>().is_some() && self.find::<ei::Pointer>().is_some() && self.find::<ei::Keyboard>().is_some()
    }

    pub fn hear(&self, event: &EiEvent) -> io::Result<()> {
        match event {
            EiEvent::SeatAdded(added) => added.seat.bind_capabilities(
                DeviceCapability::PointerAbsolute
                    | DeviceCapability::Pointer
                    | DeviceCapability::Keyboard
                    | DeviceCapability::Button
                    | DeviceCapability::Scroll,
            ),
            EiEvent::DeviceResumed(resumed) => {
                self.emulations.set(self.emulations.get() + 1);
                resumed.device.device().start_emulating(resumed.serial, self.emulations.get());
                self.devices.borrow_mut().push(resumed.device.clone());
            }
            EiEvent::DevicePaused(paused) => self.devices.borrow_mut().retain(|device| *device != paused.device),
            EiEvent::DeviceRemoved(removed) => self.devices.borrow_mut().retain(|device| *device != removed.device),
            EiEvent::Disconnected(_) => return Err(io::ErrorKind::ConnectionAborted.into()),
            _ => return Ok(()),
        }
        Ok(self.connection.flush()?)
    }

    fn find<T: ei::Interface>(&self) -> Option<(Device, T)> {
        self.devices.borrow().iter().find_map(|device| Some((device.clone(), device.interface::<T>()?)))
    }

    fn send<T: ei::Interface>(&self, act: impl FnOnce(T)) -> io::Result<()> {
        let Some((device, interface)) = self.find::<T>() else { return Ok(()) };
        act(interface);
        device.device().frame(self.connection.serial(), self.since.elapsed().as_micros() as u64);
        Ok(self.connection.flush()?)
    }

    pub fn stay(&self) {
        self.is_placed.set(false);
    }

    pub fn place(&self, x: f64, y: f64) -> io::Result<()> {
        self.is_placed.set(true);
        self.moved(x, y, 0.0, 0.0)
    }

    pub fn moved(&self, x: f64, y: f64, dx: f64, dy: f64) -> io::Result<()> {
        if !self.is_placed.get() {
            return self.send(|pointer: ei::Pointer| pointer.motion_relative(dx as f32, dy as f32));
        }
        if self.find::<ei::PointerAbsolute>().is_some() {
            return self.send(|pointer: ei::PointerAbsolute| pointer.motion_absolute(x as f32, y as f32));
        }
        for (dx, dy) in steps_to(&self.screens.lock().unwrap(), x, y) {
            self.send(|pointer: ei::Pointer| pointer.motion_relative(dx as f32, dy as f32))?;
        }
        Ok(())
    }

    pub fn button(&self, code: u32, is_down: bool) -> io::Result<()> {
        let state = if is_down { ei::button::ButtonState::Press } else { ei::button::ButtonState::Released };
        self.send(|button: ei::Button| button.button(code, state))
    }

    pub fn scroll(&self, vertical: i8, horizontal: i8) -> io::Result<()> {
        if !self.is_placed.get() {
            let (x, y) = (horizontal as f32 * PHONE_STEP, -(vertical as f32) * PHONE_STEP);
            return self.send(|scroll: ei::Scroll| scroll.scroll(x, y));
        }
        self.send(|scroll: ei::Scroll| scroll.scroll_discrete(horizontal as i32 * UNITS_PER_STEP, -(vertical as i32) * UNITS_PER_STEP))
    }

    pub fn key(&self, code: u16, is_down: bool) -> io::Result<()> {
        let state = if is_down { ei::keyboard::KeyState::Press } else { ei::keyboard::KeyState::Released };
        self.send(|keyboard: ei::Keyboard| keyboard.key(code as u32, state))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use lazy_app::ScreenRect;
    use lazy_desk::{Act, Desk, Do, Point, Rect, Screens as DeskScreens};
    use lazy_link::message::{Enter, Kind, Message};
    use reis::PendingRequestResult;
    use reis::eis::{self, device::DeviceType};
    use reis::handshake::EisHandshaker;
    use reis::request::{DeviceCapability as Can, EisRequest, EisRequestConverter};
    use std::sync::{Arc, Mutex};

    const DISTORTION: f32 = 0.5;

    #[derive(Default)]
    struct Desktop {
        at: (f32, f32),
        keys: Vec<(u32, bool)>,
        buttons: Vec<u32>,
        steps: Vec<(i32, i32)>,
        smooth: Vec<(f32, f32)>,
        frames: usize,
        is_emulated: bool,
    }

    fn serve(stream: UnixStream, desktop: Arc<Mutex<Desktop>>) {
        let context = eis::Context::new(stream).unwrap();
        let (mut handshaker, mut converter) = (EisHandshaker::new(&context, 1), None::<EisRequestConverter>);
        while context.read().is_ok() {
            while let Some(PendingRequestResult::Request(request)) = context.pending_request() {
                let Some(converter) = &mut converter else {
                    if let Some(answer) = handshaker.handle_request(request).unwrap() {
                        let made = EisRequestConverter::new(&context, answer, 1);
                        let _ = made.handle().add_seat(Some("seat"), Can::Pointer | Can::PointerAbsolute | Can::Keyboard | Can::Button | Can::Scroll);
                        converter = Some(made);
                    }
                    continue;
                };
                converter.handle_request(request).unwrap();
                while let Some(request) = converter.next_request() {
                    let mut desktop = desktop.lock().unwrap();
                    match request {
                        EisRequest::Bind(bind) => {
                            for (name, can) in [
                                ("relative", Can::Pointer | Can::Button | Can::Scroll),
                                ("keys", Can::Keyboard.into()),
                                ("absolute", Can::PointerAbsolute | Can::Button | Can::Scroll),
                            ] {
                                bind.seat.add_device(Some(name), DeviceType::Virtual, can, |_| {}).resumed();
                            }
                        }
                        EisRequest::DeviceStartEmulating(_) => desktop.is_emulated = true,
                        EisRequest::PointerMotionAbsolute(to) => desktop.at = (to.dx_absolute, to.dy_absolute),
                        EisRequest::PointerMotion(by) => {
                            let (x, y) = (desktop.at.0 + by.dx * DISTORTION, desktop.at.1 + by.dy * DISTORTION);
                            desktop.at = (x.clamp(0.0, 1919.0), y.clamp(0.0, 1079.0));
                        }
                        EisRequest::KeyboardKey(key) => desktop.keys.push((key.key, key.state == eis::keyboard::KeyState::Press)),
                        EisRequest::Button(button) => desktop.buttons.push(button.button),
                        EisRequest::ScrollDiscrete(scroll) => desktop.steps.push((scroll.discrete_dx, scroll.discrete_dy)),
                        EisRequest::ScrollDelta(scroll) => desktop.smooth.push((scroll.dx, scroll.dy)),
                        EisRequest::Frame(_) => desktop.frames += 1,
                        _ => {}
                    }
                }
            }
            let _ = context.flush();
            std::thread::sleep(Duration::from_millis(1));
        }
    }

    async fn opened() -> (Hands, Arc<Mutex<Desktop>>) {
        let (own, other) = UnixStream::pair().unwrap();
        other.set_nonblocking(true).unwrap();
        let desktop = Arc::new(Mutex::new(Desktop { at: (700.0, 300.0), ..Desktop::default() }));
        let shared = desktop.clone();
        std::thread::spawn(move || serve(other, shared));
        let screens = Screens::new(Mutex::new(vec![ScreenRect { x: 0.0, y: 0.0, width: 1920.0, height: 1080.0 }]));
        (Hands::open(own, screens).await.unwrap().0, desktop)
    }

    async fn after(desktop: &Mutex<Desktop>, frames: usize) -> (f32, f32) {
        for _ in 0..3000 {
            let (at, heard) = {
                let now = desktop.lock().unwrap();
                (now.at, now.frames)
            };
            if heard >= frames {
                return at;
            }
            tokio::time::sleep(Duration::from_millis(1)).await;
        }
        panic!("the desktop did not hear the movement");
    }

    fn act(hands: &Hands, acts: Vec<Act>) -> usize {
        acts.into_iter()
            .map(|act| match act {
                Act::Do(Do::Place { x, y }) => hands.place(x, y).map(|()| 1).unwrap(),
                Act::Do(Do::Move { x, y, dx, dy }) => hands.moved(x, y, dx, dy).map(|()| 1).unwrap(),
                _ => 0,
            })
            .sum()
    }

    #[tokio::test]
    async fn the_real_pointer_stands_where_the_desk_thinks_even_when_the_desktop_changes_lengths() {
        let (hands, desktop) = opened().await;
        let mut desk = Desk::new(DeskScreens::new(vec![Rect { x: 0.0, y: 0.0, width: 1920.0, height: 1080.0 }]));
        let now = Instant::now();
        let mut frames = act(&hands, desk.guest_enters("mac", false, Enter { edge: Some(2), fraction: 0.5 }));
        assert_eq!(after(&desktop, frames).await, (1879.0, 539.5));
        assert!(desktop.lock().unwrap().is_emulated);
        for (count, dx, dy) in [(16, -23_i16, -29_i16), (61, 2, 4), (31, 3, 3), (48, 6, 4), (90, -25, 0), (90, 7, -20)] {
            for _ in 0..count {
                let ([x1, x2], [y1, y2]) = (dx.to_le_bytes(), dy.to_le_bytes());
                frames += act(&hands, desk.guest_input("mac", &Message::new(Kind::Report, [2, 0, x1, x2, y1, y2, 0, 0]), now));
            }
            let Point { x, y } = desk.guest_at().unwrap();
            assert_eq!(after(&desktop, frames).await, (x as f32, y as f32));
        }
    }

    #[tokio::test]
    async fn a_phone_moves_from_where_the_pointer_is_and_the_rest_arrives() {
        let (hands, desktop) = opened().await;
        hands.stay();
        hands.moved(5.0, 5.0, 20.0, -10.0).unwrap();
        assert_eq!(after(&desktop, 1).await, (710.0, 295.0));
        hands.key(30, true).unwrap();
        hands.key(30, false).unwrap();
        hands.button(0x110, true).unwrap();
        hands.scroll(-1, 2).unwrap();
        hands.place(5.0, 5.0).unwrap();
        hands.scroll(-1, 2).unwrap();
        after(&desktop, 7).await;
        let desktop = desktop.lock().unwrap();
        assert_eq!(desktop.smooth, [(12.0, 6.0)]);
        assert_eq!((&desktop.keys[..], &desktop.buttons[..], &desktop.steps[..]), (&[(30, true), (30, false)][..], &[0x110][..], &[(240, 120)][..]));
    }
}
