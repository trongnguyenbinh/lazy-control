use lazy_link::hello::Device;
use lazy_link::session_end::EndReason;
use serde_json::{Map, Value, json};
use std::collections::BTreeMap;
use std::fs::{self, OpenOptions};
use std::io::Write;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering::Relaxed};
use std::sync::{Mutex, Once};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};

pub const BUILD: &str = env!("LAZY_BUILD");
const KEPT_DAYS: u64 = 7;
const LARGEST: u64 = 5 * 1024 * 1024;
const MOST_LINES: usize = 500;
const DETAIL_TIME: Duration = Duration::from_secs(3600);
const DAY: u64 = 86_400_000;
const PART: Duration = Duration::from_millis(500);
const RUNNING: &str = "running";
const DETAIL: &str = "detail.log";

#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct JournalLine {
    pub at: f64,
    pub text: String,
    pub is_fault: bool,
}

pub enum Happening<'a> {
    Started,
    Stopped,
    Unclean,
    Crash(&'a str),
    Connected,
    Lost(EndReason),
    Quiet { millis: u64, is_over: bool },
    Controls,
    ControlEnds,
    Guest,
    GuestLeaves,
    Refused,
    Note(&'a str),
}

pub struct Journal {
    folder: PathBuf,
    letters: Mutex<BTreeMap<String, String>>,
    detail_since: Mutex<Option<Instant>>,
    is_in_use: AtomicBool,
    day: AtomicU64,
}

static LAST: Mutex<Option<PathBuf>> = Mutex::new(None);
static HOOK: Once = Once::new();

fn now() -> u64 {
    SystemTime::now().duration_since(UNIX_EPOCH).unwrap_or_default().as_millis() as u64
}

fn day_name(day: u64) -> String {
    let shifted = day + 719_468;
    let era = shifted / 146_097;
    let of_era = shifted % 146_097;
    let year_of_era = (of_era - of_era / 1460 + of_era / 36_524 - of_era / 146_096) / 365;
    let of_year = of_era - (365 * year_of_era + year_of_era / 4 - year_of_era / 100);
    let part = (5 * of_year + 2) / 153;
    let (day, month) = (of_year - (153 * part + 2) / 5 + 1, if part < 10 { part + 3 } else { part - 9 });
    format!("{:04}-{month:02}-{day:02}", year_of_era + era * 400 + u64::from(month <= 2))
}

fn size(path: &Path) -> u64 {
    fs::metadata(path).map_or(0, |found| found.len())
}

fn append(path: &Path, line: &str) {
    if size(path) >= LARGEST {
        return;
    }
    let mut options = OpenOptions::new();
    #[cfg(unix)]
    std::os::unix::fs::OpenOptionsExt::mode(&mut options, 0o600);
    if let Ok(mut file) = options.create(true).append(true).open(path) {
        let _ = file.write_all(format!("{line}\n").as_bytes());
    }
}

fn plain(text: &str) -> String {
    text.chars().filter(|c| c.is_ascii_alphanumeric() || " .,:_-/()".contains(*c)).take(120).collect()
}

fn write(folder: &Path, happening: &Happening, peer: Option<(&str, Device)>) {
    let at = now();
    let mut line = Map::from_iter([("t".to_owned(), json!(at)), ("build".to_owned(), json!(BUILD)), ("on".to_owned(), json!(std::env::consts::OS))]);
    let mut put = |name: &str, value: Value| drop(line.insert(name.to_owned(), value));
    if let Some((letter, device)) = peer {
        put("peer", json!(letter));
        put("peerKind", json!(device.wire()));
    }
    let kind = match happening {
        Happening::Started => "started",
        Happening::Stopped => "stopped",
        Happening::Unclean => "unclean",
        Happening::Crash(place) => {
            put("why", json!(plain(place)));
            "crash"
        }
        Happening::Connected => "connected",
        Happening::Lost(reason) => {
            put("why", json!(reason.wire()));
            "lost"
        }
        Happening::Quiet { millis, is_over } => {
            put("ms", json!(millis));
            if *is_over { "heard" } else { "quiet" }
        }
        Happening::Controls => "controls",
        Happening::ControlEnds => "controlEnds",
        Happening::Guest => "guest",
        Happening::GuestLeaves => "guestLeaves",
        Happening::Refused => "refused",
        Happening::Note(what) => {
            put("why", json!(plain(what)));
            "note"
        }
    };
    put("k", json!(kind));
    append(&folder.join(format!("{}.jsonl", day_name(at / DAY))), &Value::Object(line).to_string());
}

fn watch_panics(folder: &Path) {
    *LAST.lock().unwrap() = Some(folder.to_owned());
    HOOK.call_once(|| {
        let before = std::panic::take_hook();
        std::panic::set_hook(Box::new(move |info| {
            if let (Ok(folder), Some(place)) = (LAST.try_lock(), info.location())
                && let Some(folder) = &*folder
            {
                let file = place.file().rsplit('/').next().unwrap_or_default();
                write(folder, &Happening::Crash(&format!("{file}:{}", place.line())), None);
            }
            before(info);
        }));
    });
}

impl Journal {
    pub fn open(folder: PathBuf) -> Journal {
        let _ = fs::create_dir_all(&folder);
        prune(&folder, now() / DAY);
        let saved = fs::read(folder.join("peers.json")).ok().and_then(|content| serde_json::from_slice::<BTreeMap<String, String>>(&content).ok());
        let journal = Journal {
            folder,
            letters: Mutex::new(saved.unwrap_or_default()),
            detail_since: Mutex::default(),
            is_in_use: AtomicBool::new(false),
            day: AtomicU64::new(now() / DAY),
        };
        watch_panics(&journal.folder);
        journal.write(Happening::Started, None);
        journal.set_in_use(true);
        journal
    }

    fn turn_page(&self, today: u64) {
        if self.day.swap(today, Relaxed) != today {
            prune(&self.folder, today);
        }
    }

    pub fn write(&self, happening: Happening, peer: Option<(&str, Device)>) {
        self.turn_page(now() / DAY);
        let letter = peer.map(|(id, device)| (self.letter(id), device));
        write(&self.folder, &happening, letter.as_ref().map(|(letter, device)| (letter.as_str(), *device)));
    }

    pub fn set_in_use(&self, is_in_use: bool) {
        if self.is_in_use.swap(is_in_use, Relaxed) == is_in_use {
            return;
        }
        let mark = self.folder.join(RUNNING);
        if is_in_use {
            if mark.exists() {
                self.write(Happening::Unclean, None);
            }
            let _ = fs::write(mark, "");
        } else {
            let _ = fs::remove_file(mark);
        }
    }

    pub fn stop(&self) {
        self.write(Happening::Stopped, None);
        self.set_in_use(false);
    }

    fn letter(&self, id: &str) -> String {
        let mut letters = self.letters.lock().unwrap();
        if let Some(letter) = letters.get(id) {
            return letter.clone();
        }
        let count = letters.len();
        let letter = if count < 26 { char::from(b'A' + count as u8).to_string() } else { format!("A{count}") };
        letters.insert(id.to_owned(), letter.clone());
        let _ = lazy_link::known::write_private(&self.folder.join("peers.json"), json!(*letters).to_string().as_bytes());
        letter
    }

    pub fn set_detail(&self, is_on: bool) {
        *self.detail_since.lock().unwrap() = is_on.then(Instant::now);
    }

    pub fn is_detailed(&self) -> bool {
        self.detail_since.lock().unwrap().is_some_and(|since| since.elapsed() < DETAIL_TIME)
    }

    pub fn detail(&self, what: &str) {
        if self.is_detailed() {
            append(&self.folder.join(DETAIL), &format!("{} {}", now(), what.replace(['\n', '\r'], " ")));
        }
    }

    pub fn text(&self) -> String {
        days(&self.folder).iter().filter_map(|(_, path)| fs::read_to_string(path).ok()).collect()
    }

    pub fn lines(&self) -> Vec<JournalLine> {
        self.text().lines().rev().filter_map(line_of).take(MOST_LINES).collect()
    }
}

fn days(folder: &Path) -> Vec<(String, PathBuf)> {
    let mut all: Vec<_> = fs::read_dir(folder)
        .into_iter()
        .flatten()
        .flatten()
        .map(|entry| entry.path())
        .filter(|path| path.extension().is_some_and(|kind| kind == "jsonl"))
        .filter_map(|path| Some((path.file_stem()?.to_str()?.to_owned(), path)))
        .collect();
    all.sort();
    all
}

fn prune(folder: &Path, today: u64) {
    let first = day_name(today.saturating_sub(KEPT_DAYS - 1));
    let mut left = Vec::new();
    for (day, path) in days(folder) {
        if day < first {
            let _ = fs::remove_file(path);
        } else {
            left.push(path);
        }
    }
    let mut total: u64 = left.iter().map(|path| size(path)).sum();
    for path in left {
        if total <= LARGEST {
            break;
        }
        total -= size(&path);
        let _ = fs::remove_file(path);
    }
    let detail = folder.join(DETAIL);
    let is_old = fs::metadata(&detail).and_then(|found| found.modified()).is_ok_and(|at| at.elapsed().is_ok_and(|age| age.as_secs() > KEPT_DAYS * 86_400));
    if is_old || size(&detail) > LARGEST {
        let _ = fs::remove_file(detail);
    }
}

fn line_of(line: &str) -> Option<JournalLine> {
    let saved: Value = serde_json::from_str(line).ok()?;
    let word = |name: &str| saved[name].as_str().unwrap_or_default();
    let peer = match word("peerKind") {
        "phone" => format!("Điện thoại {}", word("peer")),
        _ => format!("Máy {}", word("peer")),
    };
    let seconds = format!("{:.1}", saved["ms"].as_u64().unwrap_or(0) as f64 / 1000.0).replace('.', ",");
    let (text, is_fault) = match word("k") {
        "started" => (format!("Mở app, bản {}", word("build")), false),
        "stopped" => ("Thoát app".into(), false),
        "unclean" => ("Lần trước app dừng đột ngột".into(), true),
        "crash" => (format!("App gặp lỗi ở {}", word("why")), true),
        "connected" => (format!("Đã nối với {peer}"), false),
        "lost" => match word("why") {
            "here" => (format!("Đã ngắt {peer}"), false),
            "there" => (format!("{peer} đã đóng kết nối"), false),
            "silent" => (format!("Rớt {peer}: quá lâu không nghe thấy"), true),
            _ => (format!("Rớt {peer}: lỗi mạng"), true),
        },
        "quiet" => (format!("Mạng khựng {seconds} giây, đã trả chuột phím"), true),
        "heard" => (format!("Nghe lại {peer} sau {seconds} giây"), false),
        "controls" => (format!("Bắt đầu điều khiển {peer}"), false),
        "controlEnds" => (format!("Thôi điều khiển {peer}"), false),
        "guest" => (format!("{peer} điều khiển máy này"), false),
        "guestLeaves" => (format!("{peer} thôi điều khiển"), false),
        "refused" => (format!("{peer} chưa cho điều khiển"), false),
        "note" => (format!("Hệ thống: {}", word("why")), false),
        _ => return None,
    };
    Some(JournalLine { at: saved["t"].as_u64()? as f64 / 1000.0, text, is_fault })
}

#[derive(Default)]
pub struct Tally {
    kind: &'static str,
    started: Option<Instant>,
    last: Option<Instant>,
    gap: Duration,
    count: u32,
    left: f64,
    right: f64,
    up: f64,
    down: f64,
}

impl Tally {
    pub fn add(&mut self, kind: &'static str, (dx, dy): (f64, f64), now: Instant) -> Option<String> {
        let is_full = self.started.is_some_and(|at| self.kind != kind || now - at >= PART);
        let line = if is_full { self.take() } else { None };
        self.kind = kind;
        self.started.get_or_insert(now);
        self.gap = self.gap.max(self.last.map_or(Duration::ZERO, |last| now - last));
        self.last = Some(now);
        self.count += 1;
        self.left += (-dx).max(0.0);
        self.right += dx.max(0.0);
        self.up += (-dy).max(0.0);
        self.down += dy.max(0.0);
        line
    }

    pub fn take(&mut self) -> Option<String> {
        let part = std::mem::take(self);
        self.last = part.last;
        let span = part.last? - part.started?;
        Some(format!(
            "{}: {} moves in {} ms, left {:.0} right {:.0} up {:.0} down {:.0}, longest gap {} ms",
            part.kind,
            part.count,
            span.as_millis(),
            part.left,
            part.right,
            part.up,
            part.down,
            part.gap.as_millis()
        ))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn folder(name: &str) -> PathBuf {
        let folder = std::env::temp_dir().join(format!("lazy-journal-{}-{name}", std::process::id()));
        let _ = fs::remove_dir_all(&folder);
        folder
    }

    #[test]
    fn days_have_their_names() {
        assert_eq!([0, 59, 20_816, 11_016].map(day_name), ["1970-01-01", "1970-03-01", "2026-12-29", "2000-02-29"]);
    }

    #[test]
    fn a_stop_in_the_middle_is_told_the_next_time_and_a_clean_one_is_not() {
        let folder = folder("unclean");
        drop(Journal::open(folder.clone()));
        let second = Journal::open(folder.clone());
        assert!(second.lines().iter().any(|line| line.is_fault && line.text.contains("đột ngột")));
        second.stop();
        let count = |journal: &Journal| journal.lines().iter().filter(|line| line.text.contains("đột ngột")).count();
        assert_eq!(count(&Journal::open(folder)), 1);
    }

    #[test]
    fn old_and_large_files_go() {
        let folder = folder("prune");
        fs::create_dir_all(&folder).unwrap();
        for day in 1..=9 {
            fs::write(folder.join(format!("{}.jsonl", day_name(100 + day))), "{}\n").unwrap();
        }
        prune(&folder, 109);
        assert_eq!(days(&folder).len(), 7);
        fs::write(folder.join(format!("{}.jsonl", day_name(103))), vec![b'x'; LARGEST as usize]).unwrap();
        prune(&folder, 109);
        assert_eq!(days(&folder).len(), 6);
    }

    #[test]
    fn an_app_that_stays_open_drops_old_days_and_stops_at_a_full_file() {
        let folder = folder("open");
        let journal = Journal::open(folder.clone());
        let today = now() / DAY;
        let old = folder.join(format!("{}.jsonl", day_name(today - 5)));
        fs::write(&old, "{}\n").unwrap();
        journal.turn_page(today);
        assert!(old.exists());
        journal.turn_page(today + 2);
        assert!(!old.exists());
        let full = folder.join(format!("{}.jsonl", day_name(today)));
        fs::write(&full, vec![b'x'; LARGEST as usize]).unwrap();
        append(&full, "one more");
        assert_eq!(size(&full), LARGEST);
    }

    #[test]
    fn a_peer_is_a_letter_and_detail_is_off_until_asked() {
        let folder = folder("letters");
        let journal = Journal::open(folder.clone());
        journal.write(Happening::Connected, Some(("secret-id", Device::Pc)));
        journal.write(Happening::Quiet { millis: 1001, is_over: false }, Some(("secret-id", Device::Pc)));
        journal.write(Happening::Crash("Máy của ai đó 192.0.2.1\u{1f642}"), None);
        journal.detail("not written");
        assert!(!folder.join(DETAIL).exists());
        let (text, lines) = (journal.text(), journal.lines());
        assert!(!text.contains("secret-id") && text.contains("\"peer\":\"A\"") && text.contains(BUILD));
        assert!(lines.iter().any(|line| line.text == "Đã nối với Máy A") && lines.iter().any(|line| line.text.contains("1,0 giây")));
        journal.set_detail(true);
        journal.detail("written");
        assert!(folder.join(DETAIL).exists());
    }
}
