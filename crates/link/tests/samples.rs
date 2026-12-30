use lazy_link::message::{Connection, Decoder, Kind};
use lazy_link::pairing::{digits, sha256};
use serde_json::Value;
use std::io::Write;

const FILE_TYPES: std::ops::RangeInclusive<u64> = 17..=23;

fn samples() -> Option<Value> {
    let read = std::env::var("PC_LINK_SAMPLES")
        .map_err(|_| "PC_LINK_SAMPLES is not set".to_owned())
        .and_then(|path| std::fs::read(&path).map_err(|error| format!("{path}: {error}")));
    match read {
        Ok(content) => Some(serde_json::from_slice(&content).unwrap()),
        Err(reason) => {
            let line = format!("\nSKIPPED {}: {reason}\n", std::thread::current().name().unwrap_or("samples"));
            std::io::stderr().write_all(line.as_bytes()).unwrap();
            None
        }
    }
}

fn bytes(text: &str) -> Vec<u8> {
    (0..text.len()).step_by(2).map(|at| u8::from_str_radix(&text[at..at + 2], 16).unwrap()).collect()
}

fn connection_of(number: u64) -> Connection {
    match number {
        1 => Connection::Hello,
        2..=4 => Connection::Pair,
        14 | 15 => Connection::Data,
        _ => Connection::Session,
    }
}

fn valid(samples: &Value, group: &str) -> usize {
    let mut run = 0;
    for sample in samples[group].as_array().unwrap() {
        let number = sample["type"].as_u64().unwrap();
        if FILE_TYPES.contains(&number) {
            continue;
        }
        let whole = bytes(sample["message"].as_str().unwrap());
        let mut decoder = Decoder::default();
        for part in whole.chunks(3) {
            decoder.feed(part);
        }
        let message = decoder.next(connection_of(number)).unwrap_or_else(|e| panic!("{}: {e}", sample["name"])).unwrap();
        assert_eq!(message.kind as u64, number, "{}", sample["name"]);
        assert_eq!(message.pack(), whole, "{}", sample["name"]);
        if let Some(content) = sample["content"].as_str() {
            assert_eq!(message.content, bytes(content), "{}", sample["name"]);
        }
        assert!(decoder.next(connection_of(number)).unwrap().is_none());
        run += 1;
    }
    run
}

fn invalid(samples: &Value, group: &str) -> usize {
    let mut run = 0;
    for sample in samples[group].as_array().unwrap() {
        let whole = bytes(sample["message"].as_str().unwrap());
        let number = whole[4] as u64;
        if FILE_TYPES.contains(&number) {
            continue;
        }
        let mut decoder = Decoder::default();
        decoder.feed(&whole);
        assert!(decoder.next(connection_of(number)).is_err(), "{} was accepted", sample["name"]);
        run += 1;
    }
    run
}

#[test]
fn valid_messages() {
    let Some(samples) = samples() else { return };
    assert_eq!(valid(&samples, "messages"), 30);
}

#[test]
fn valid_messages_with_a_phone() {
    let Some(samples) = samples() else { return };
    assert_eq!(valid(&samples, "phoneMessages"), 11);
}

#[test]
fn valid_messages_of_a_remote_phone() {
    let Some(samples) = samples() else { return };
    assert_eq!(valid(&samples, "remoteMessages"), 29);
}

#[test]
fn invalid_messages() {
    let Some(samples) = samples() else { return };
    assert_eq!(invalid(&samples, "invalid"), 38);
}

#[test]
fn invalid_messages_with_a_phone() {
    let Some(samples) = samples() else { return };
    assert_eq!(invalid(&samples, "phoneInvalid"), 3);
}

#[test]
fn clipboard_content() {
    let Some(samples) = samples() else { return };
    for (group, accepted) in [("accepted", true), ("refused", false)] {
        for sample in samples["clipboard"][group].as_array().unwrap() {
            let kind = Kind::of(sample["type"].as_u64().unwrap() as u8).unwrap();
            let content = bytes(sample["content"].as_str().unwrap());
            assert_eq!(lazy_link::message::is_clipboard(kind, &content), accepted, "{}", sample["name"]);
        }
    }
}

#[test]
fn pairing_digits() {
    let Some(samples) = samples() else { return };
    for sample in samples["pairing"].as_array().unwrap() {
        let text = |name: &str| sample[name].as_str().unwrap();
        let (a, b) = (bytes(text("numberA")), bytes(text("numberB")));
        assert_eq!(sha256(&[&a]).to_vec(), bytes(text("hashA")));
        assert_eq!(sha256(&[&b]).to_vec(), bytes(text("hashB")));
        assert_eq!(digits(text("fingerprintA"), &a, text("fingerprintB"), &b), text("digits"));
        assert_eq!(digits(text("fingerprintB"), &b, text("fingerprintA"), &a), text("digits"));
    }
}

#[test]
#[cfg(target_os = "macos")]
fn typing_of_a_phone() {
    use lazy_link::typing::TypedText;
    use std::process::{Command, Stdio};

    let Some(samples) = samples() else { return };
    let entries = samples["remoteTyping"].as_array().unwrap();
    let mut asked = Vec::new();
    for step in entries.iter().flat_map(|entry| entry["steps"].as_array().unwrap()) {
        asked.push(serde_json::json!({ "text": step["text"], "finished": step["finished"] }));
    }
    let script = concat!(env!("CARGO_MANIFEST_DIR"), "/tests/clusters.swift");
    let mut swift = Command::new("swift").arg(script).stdin(Stdio::piped()).stdout(Stdio::piped()).spawn().unwrap();
    swift.stdin.take().unwrap().write_all(&serde_json::to_vec(&asked).unwrap()).unwrap();
    let output = swift.wait_with_output().unwrap();
    assert!(output.status.success());
    let split: Vec<(Vec<String>, usize)> = serde_json::from_slice::<Vec<Value>>(&output.stdout)
        .unwrap()
        .iter()
        .map(|step| {
            let clusters = step["clusters"].as_array().unwrap().iter().map(|c| c.as_str().unwrap().to_owned()).collect();
            (clusters, step["finished"].as_u64().unwrap() as usize)
        })
        .collect();

    let mut next = split.iter();
    for entry in entries {
        let mut typed = TypedText::default();
        for step in entry["steps"].as_array().unwrap() {
            let (clusters, finished) = next.next().unwrap();
            let sent: Vec<Vec<u8>> = typed.change(clusters, *finished).iter().map(|m| m.pack()).collect();
            let wanted: Vec<Vec<u8>> = step["messages"].as_array().unwrap().iter().map(|m| bytes(m.as_str().unwrap())).collect();
            assert_eq!(sent, wanted, "{}: {}", entry["name"], step["text"]);
        }
    }
    assert_eq!(entries.len(), 7);
}

#[test]
fn a_type_that_is_not_known_is_skipped() {
    let mut decoder = Decoder::default();
    decoder.feed(&[3, 0, 0, 0, 200, 1, 2, 3]);
    decoder.feed(&[0, 0, 0, 0, 5]);
    assert_eq!(decoder.next(Connection::Session).unwrap().unwrap().kind, Kind::Alive);
}

#[test]
fn a_message_on_the_wrong_connection_is_refused_before_its_content() {
    for (connection, number) in [
        (Connection::Hello, 15),
        (Connection::Session, 15),
        (Connection::Session, 1),
        (Connection::Session, 21),
        (Connection::Data, 9),
        (Connection::Pair, 6),
        (Connection::Session, 0),
    ] {
        let mut decoder = Decoder::default();
        decoder.feed(&[9, 0, 0, 0, number]);
        assert!(decoder.next(connection).is_err(), "{number}");
    }
}

#[test]
fn random_bytes_never_panic() {
    let mut seed = 0x9e37_79b9_7f4a_7c15_u64;
    let mut random = move || {
        seed ^= seed << 13;
        seed ^= seed >> 7;
        seed ^= seed << 17;
        seed
    };
    for _ in 0..200_000 {
        let size = random() % 40;
        let mut message = (size as u32).to_le_bytes().to_vec();
        message.push((random() % 32) as u8);
        message.extend((0..size).map(|_| random() as u8));
        for connection in [Connection::Hello, Connection::Pair, Connection::Session, Connection::Data] {
            let mut decoder = Decoder::default();
            decoder.feed(&message);
            let _ = decoder.next(connection);
        }
    }
}
