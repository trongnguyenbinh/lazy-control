use lazy_app::*;
use lazy_link::hello::Device;
use lazy_link::identity::Identity;
use lazy_link::known::{KnownDevices, Rights as Allowed, write_private};
use std::path::{Path, PathBuf};
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering::Relaxed};
use std::time::{Duration, Instant};

#[derive(Default)]
struct Counting {
    is_captured: AtomicBool,
    played: AtomicUsize,
}

impl Platform for Counting {
    fn changed(&self) {}

    fn capture(&self) {
        self.is_captured.store(true, Relaxed);
    }

    fn free(&self, _x: f64, _y: f64) {
        self.is_captured.store(false, Relaxed);
    }

    fn play(&self, _played: Played, _ticket: Arc<Ticket>) {
        self.played.fetch_add(1, Relaxed);
    }

    fn set_clipboard(&self, _text: String) {}
}

fn prepare(folder: &Path, address: &str) {
    let folders = [folder.join("listens"), folder.join("calls")];
    let identities = [Identity::create().unwrap(), Identity::create().unwrap()];
    for (own, other) in [(0, 1), (1, 0)] {
        std::fs::create_dir_all(&folders[own]).unwrap();
        write_private(&folders[own].join("device.cer"), &identities[own].certificate).unwrap();
        write_private(&folders[own].join("device.key"), identities[own].secret_key()).unwrap();
        let mut known = KnownDevices::open(&folders[own].join("known.json")).unwrap();
        let id = &identities[other].id;
        known.paired(id, "Test", Device::Pc, (own == 1).then(|| address.to_owned())).unwrap();
        known.allow(id, Allowed { controls: true, gets_clipboard: false, sends_clipboard: false }).unwrap();
        let edge = if own == 0 { 0 } else { 2 };
        let places = format!(r#"{{"places":{{"{id}":{{"edge":{edge},"isTold":true}}}}}}"#);
        write_private(&folders[own].join("settings.json"), places.as_bytes()).unwrap();
    }
}

fn main() {
    let words: Vec<String> = std::env::args().skip(1).collect();
    let [mode, folder, address, seconds] = &words[..] else { panic!("prepare|move|wait <folder> <address> <seconds>") };
    if mode == "prepare" {
        return prepare(Path::new(folder), address);
    }
    let hands = Arc::new(Counting::default());
    let setup = Setup {
        folder: PathBuf::from(folder).to_string_lossy().into(),
        name: "Test".into(),
        kind: DeviceKind::Computer,
        listen: address.clone(),
        default_side: None,
        certificate: None,
        key: None,
    };
    let engine = Engine::new(setup, hands.clone()).unwrap();
    engine.set_host(HostState::Ready);
    engine.set_screens(vec![ScreenRect { x: 0.0, y: 0.0, width: 1600.0, height: 1000.0 }]);
    let side = engine.snapshot().devices[0].side.unwrap();
    let outward = if side == Side::Left { -1.0 } else { 1.0 };
    let edge = if side == Side::Left { 0.0 } else { 1600.0 };
    let (start, limit) = (Instant::now(), Duration::from_secs(seconds.parse().unwrap()));
    let (mut visits, mut was_captured, mut count) = (0, false, 0_u64);
    while start.elapsed() < limit {
        std::thread::sleep(Duration::from_millis(4));
        if mode != "move" {
            continue;
        }
        let is_captured = hands.is_captured.load(Relaxed);
        visits += usize::from(is_captured && !was_captured);
        was_captured = is_captured;
        count += 1;
        if is_captured {
            let way = if count / 100 % 2 == 0 { 1.0 } else { -1.0 };
            engine.local_moved(edge, 400.0, 3.0 * way * outward, 1.0);
        } else {
            engine.local_moved(edge, 400.0, 30.0 * outward, 0.0);
        }
    }
    println!("visits {visits}, played {}", hands.played.load(Relaxed));
    engine.close();
}
