use crate::{Outcome, ask};
use std::collections::{HashMap, HashSet};
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;
use tokio::time::{Instant, sleep};
use zbus::object_server::SignalEmitter;
use zbus::{Connection, ObjectPath, OwnedObjectPath, OwnedVariant, Proxy, Variant, fdo, interface};

const BLUEZ: &str = "org.bluez";
const ROOT: &str = "/lazycontrol";
const SERVICE: &str = "/lazycontrol/service0";
const KEYBOARD: &str = "/lazycontrol/service0/char2";
const MOUSE: &str = "/lazycontrol/service0/char3";
const ADVERT: &str = "/lazycontrol/advert";
const AGENT: &str = "/lazycontrol/agent";
const PHRASE: &str = "lazy control test 20";
const KEY_GAP: Duration = Duration::from_millis(25);
const PAIR_LIMIT: Duration = Duration::from_secs(120);

const REPORT_MAP: &[u8] = &[
    0x05, 0x01, 0x09, 0x06, 0xa1, 0x01, 0x85, 0x01, 0x05, 0x07, 0x19, 0xe0, 0x29, 0xe7, 0x15, 0x00, 0x25, 0x01, 0x75, 0x01, 0x95, 0x08, 0x81, 0x02, 0x95, 0x01,
    0x75, 0x08, 0x81, 0x01, 0x95, 0x06, 0x75, 0x08, 0x15, 0x00, 0x25, 0x65, 0x05, 0x07, 0x19, 0x00, 0x29, 0x65, 0x81, 0x00, 0xc0, 0x05, 0x01, 0x09, 0x02, 0xa1,
    0x01, 0x85, 0x02, 0x09, 0x01, 0xa1, 0x00, 0x05, 0x09, 0x19, 0x01, 0x29, 0x03, 0x15, 0x00, 0x25, 0x01, 0x95, 0x03, 0x75, 0x01, 0x81, 0x02, 0x95, 0x01, 0x75,
    0x05, 0x81, 0x01, 0x05, 0x01, 0x09, 0x30, 0x09, 0x31, 0x15, 0x81, 0x25, 0x7f, 0x75, 0x08, 0x95, 0x02, 0x81, 0x06, 0xc0, 0xc0,
];

type Options = HashMap<String, OwnedVariant>;
type Properties = HashMap<String, OwnedVariant>;
type Objects = HashMap<OwnedObjectPath, HashMap<String, Properties>>;

struct Service;

#[interface(name = "org.bluez.GattService1")]
impl Service {
    #[zbus(property, name = "UUID")]
    fn uuid(&self) -> String {
        "1812".into()
    }

    #[zbus(property)]
    fn primary(&self) -> bool {
        true
    }
}

struct Characteristic {
    uuid: &'static str,
    flags: &'static [&'static str],
    value: Vec<u8>,
    is_heard: Arc<AtomicBool>,
}

#[interface(name = "org.bluez.GattCharacteristic1")]
impl Characteristic {
    #[zbus(property, name = "UUID")]
    fn uuid(&self) -> String {
        self.uuid.into()
    }

    #[zbus(property)]
    fn service(&self) -> OwnedObjectPath {
        ObjectPath::from_static_str_unchecked(SERVICE).into()
    }

    #[zbus(property)]
    fn flags(&self) -> Vec<String> {
        self.flags.iter().map(|flag| flag.to_string()).collect()
    }

    #[zbus(property)]
    fn value(&self) -> Vec<u8> {
        self.value.clone()
    }

    fn read_value(&self, _options: Options) -> Vec<u8> {
        self.value.clone()
    }

    fn write_value(&self, _value: Vec<u8>, _options: Options) {}

    fn start_notify(&self) {
        self.is_heard.store(true, Ordering::Relaxed);
    }

    fn stop_notify(&self) {
        self.is_heard.store(false, Ordering::Relaxed);
    }
}

struct Reference {
    characteristic: &'static str,
    report: u8,
}

#[interface(name = "org.bluez.GattDescriptor1")]
impl Reference {
    #[zbus(property, name = "UUID")]
    fn uuid(&self) -> String {
        "2908".into()
    }

    #[zbus(property)]
    fn characteristic(&self) -> OwnedObjectPath {
        ObjectPath::from_static_str_unchecked(self.characteristic).into()
    }

    #[zbus(property)]
    fn flags(&self) -> Vec<String> {
        vec!["encrypt-read".into()]
    }

    fn read_value(&self, _options: Options) -> Vec<u8> {
        vec![self.report, 1]
    }
}

struct Advert;

#[interface(name = "org.bluez.LEAdvertisement1")]
impl Advert {
    #[zbus(property, name = "Type")]
    fn kind(&self) -> String {
        "peripheral".into()
    }

    #[zbus(property, name = "ServiceUUIDs")]
    fn services(&self) -> Vec<String> {
        vec!["1812".into()]
    }

    #[zbus(property)]
    fn local_name(&self) -> String {
        "Lazy Test".into()
    }

    #[zbus(property)]
    fn appearance(&self) -> u16 {
        0x03c1
    }

    #[zbus(property)]
    fn discoverable(&self) -> bool {
        true
    }

    fn release(&self) {}
}

struct Agent;

#[interface(name = "org.bluez.Agent1")]
impl Agent {
    async fn request_confirmation(&self, _device: OwnedObjectPath, passkey: u32) -> fdo::Result<()> {
        let answer = ask(&format!("iPhone có hiện số {passkey:06} không? Gõ y hoặc n rồi Enter:")).await;
        if answer == "y" { Ok(()) } else { Err(fdo::Error::AccessDenied("the numbers differ".into())) }
    }

    async fn request_authorization(&self, _device: OwnedObjectPath) -> fdo::Result<()> {
        let answer = ask("Máy vừa xin ghép có phải iPhone của bạn không? Gõ y hoặc n rồi Enter:").await;
        if answer == "y" { Ok(()) } else { Err(fdo::Error::AccessDenied("not the expected phone".into())) }
    }

    fn cancel(&self) {}

    fn release(&self) {}
}

async fn objects(bus: &Connection) -> Outcome<Objects> {
    Ok(Proxy::new(bus, BLUEZ, "/", "org.freedesktop.DBus.ObjectManager").await?.call("GetManagedObjects", &()).await?)
}

async fn adapter(bus: &Connection) -> Outcome<(OwnedObjectPath, bool)> {
    let all = objects(bus).await?;
    let (path, found) = all.iter().find(|(_, found)| found.contains_key("org.bluez.Adapter1")).ok_or("Máy này không có Bluetooth")?;
    let is_powered = bool::try_from(&found["org.bluez.Adapter1"]["Powered"]).unwrap_or(false);
    println!("bộ Bluetooth {path}: bật {is_powered}, phát được {}", found.contains_key("org.bluez.LEAdvertisingManager1"));
    Ok((path.clone(), is_powered && found.contains_key("org.bluez.LEAdvertisingManager1")))
}

async fn paired(bus: &Connection) -> Outcome<HashSet<OwnedObjectPath>> {
    let is_paired = |found: &HashMap<String, Properties>| {
        found.get("org.bluez.Device1").and_then(|device| device.get("Paired")).is_some_and(|paired| bool::try_from(paired).unwrap_or(false))
    };
    Ok(objects(bus).await?.into_iter().filter(|(_, found)| is_paired(found)).map(|(path, _)| path).collect())
}

pub async fn look() -> Outcome<()> {
    let (_, is_usable) = adapter(&Connection::system().await?).await?;
    println!("KẾT QUẢ bluetooth-look: {}", if is_usable { "thử được" } else { "không thử được" });
    Ok(())
}

fn usage(letter: char) -> u8 {
    match letter {
        'a'..='z' => 4 + letter as u8 - b'a',
        '1'..='9' => 0x1e + letter as u8 - b'1',
        '0' => 0x27,
        _ => 0x2c,
    }
}

async fn send(bus: &Connection, path: &'static str, report: Vec<u8>) -> Outcome<()> {
    let place = bus.object_server().interface::<_, Characteristic>(path).await?;
    let mut characteristic = place.get_mut().await;
    characteristic.value = report;
    let emitter = SignalEmitter::new(bus, path)?;
    characteristic.value_changed(&emitter).await?;
    drop(characteristic);
    sleep(KEY_GAP).await;
    Ok(())
}

async fn play(bus: &Connection) -> Outcome<()> {
    for letter in PHRASE.chars() {
        send(bus, KEYBOARD, vec![0, 0, usage(letter), 0, 0, 0, 0, 0]).await?;
        send(bus, KEYBOARD, vec![0; 8]).await?;
    }
    for (dx, dy) in [(4u8, 0u8), (0, 4), (0xfc, 0), (0, 0xfc)] {
        for _ in 0..40 {
            send(bus, MOUSE, vec![0, dx, dy]).await?;
        }
    }
    Ok(())
}

pub async fn run() -> Outcome<()> {
    let bus = Connection::system().await?;
    let (adapter, is_usable) = adapter(&bus).await?;
    if !is_usable {
        return Err("Bluetooth đang tắt hoặc không phát được. Không tự bật, dừng ở đây".into());
    }
    let known = paired(&bus).await?;
    let (keys, moves) = (Arc::new(AtomicBool::new(false)), Arc::new(AtomicBool::new(false)));
    let place = |uuid, flags, value: &[u8]| Characteristic { uuid, flags, value: value.to_vec(), is_heard: Arc::default() };
    let input =
        |heard: &Arc<AtomicBool>, size| Characteristic { uuid: "2a4d", flags: &["encrypt-read", "notify"], value: vec![0; size], is_heard: heard.clone() };
    let server = bus.object_server();
    server.at(ROOT, fdo::ObjectManager).await?;
    server.at(SERVICE, Service).await?;
    server.at("/lazycontrol/service0/char0", place("2a4a", &["encrypt-read"], &[0x11, 0x01, 0x00, 0x03])).await?;
    server.at("/lazycontrol/service0/char1", place("2a4b", &["encrypt-read"], REPORT_MAP)).await?;
    server.at(KEYBOARD, input(&keys, 8)).await?;
    server.at("/lazycontrol/service0/char2/desc0", Reference { characteristic: KEYBOARD, report: 1 }).await?;
    server.at(MOUSE, input(&moves, 3)).await?;
    server.at("/lazycontrol/service0/char3/desc0", Reference { characteristic: MOUSE, report: 2 }).await?;
    server.at("/lazycontrol/service0/char4", place("2a4c", &["write-without-response"], &[0])).await?;
    server.at("/lazycontrol/service0/char5", place("2a4e", &["read", "write-without-response"], &[1])).await?;
    server.at(ADVERT, Advert).await?;
    server.at(AGENT, Agent).await?;

    let none: HashMap<&str, Variant<'_>> = HashMap::new();
    let path = |text: &'static str| ObjectPath::from_static_str_unchecked(text);
    let agents = Proxy::new(&bus, BLUEZ, "/org/bluez", "org.bluez.AgentManager1").await?;
    let services = Proxy::new(&bus, BLUEZ, adapter.clone(), "org.bluez.GattManager1").await?;
    let adverts = Proxy::new(&bus, BLUEZ, adapter.clone(), "org.bluez.LEAdvertisingManager1").await?;
    agents.call::<_, _, ()>("RegisterAgent", &(path(AGENT), "DisplayYesNo")).await?;
    agents.call::<_, _, ()>("RequestDefaultAgent", &(path(AGENT),)).await?;
    services.call::<_, _, ()>("RegisterApplication", &(path(ROOT), &none)).await?;
    println!("BlueZ nhận dịch vụ bàn phím và chuột: ĐẠT");
    adverts.call::<_, _, ()>("RegisterAdvertisement", &(path(ADVERT), &none)).await?;
    println!("Trên iPhone: Cài đặt, Bluetooth, chọn Lazy Test. Nhớ bật AssistiveTouch. Chờ tối đa {} giây.", PAIR_LIMIT.as_secs());

    let limit = Instant::now() + PAIR_LIMIT;
    while !(keys.load(Ordering::Relaxed) && moves.load(Ordering::Relaxed)) && Instant::now() < limit {
        sleep(Duration::from_millis(200)).await;
    }
    println!("iPhone đăng ký nghe: phím {}, chuột {}", keys.load(Ordering::Relaxed), moves.load(Ordering::Relaxed));
    let mut good = 0;
    if keys.load(Ordering::Relaxed) || moves.load(Ordering::Relaxed) {
        ask("Mở Ghi chú trên iPhone, bấm vào chỗ gõ, rồi bấm Enter ở đây.").await;
        play(&bus).await?;
        good += (ask(&format!("iPhone có hiện đúng \"{PHRASE}\" không? y/n:")).await == "y") as usize;
        good += (ask("Con trỏ trên iPhone có chạy một hình vuông không? y/n:").await == "y") as usize;
    }
    let _ = adverts.call::<_, _, ()>("UnregisterAdvertisement", &(path(ADVERT),)).await;
    let _ = services.call::<_, _, ()>("UnregisterApplication", &(path(ROOT),)).await;
    let _ = agents.call::<_, _, ()>("UnregisterAgent", &(path(AGENT),)).await;
    let owner = Proxy::new(&bus, BLUEZ, adapter, "org.bluez.Adapter1").await?;
    for added in paired(&bus).await?.difference(&known) {
        owner.call::<_, _, ()>("RemoveDevice", &(added,)).await?;
        println!("Đã xoá ghép vừa tạo trên Ubuntu. Trên iPhone, bấm Quên thiết bị Lazy Test.");
    }
    println!("KẾT QUẢ bluetooth: {good}/2");
    Ok(())
}
