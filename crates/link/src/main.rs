use lazy_link::hello::Device;
use lazy_link::identity::Identity;
use lazy_link::known::{KnownDevices, write_private};
use lazy_link::message::Enter;
use lazy_link::node::{Event, Node, PairingResult};
use lazy_link::times::Times;
use std::io::{self, BufRead, Write};
use std::path::{Path, PathBuf};
use std::sync::Arc;
use std::time::{Duration, Instant};
use tokio::net::TcpListener;
use tokio::sync::mpsc::Receiver;

const USAGE: &str = "lazy-link id <folder>
lazy-link wait <folder> <name> <listen>            let another device pair with this one
lazy-link pair <folder> <name> <listen> <address>  pair with the device at this address
lazy-link hold <folder> <name> <listen> <seconds>  keep the sessions of paired devices
lazy-link delay <folder> <name> <listen> <count>   measure enter and enterReply with each paired device";

fn identity(folder: &Path) -> io::Result<Arc<Identity>> {
    std::fs::create_dir_all(folder)?;
    let (certificate, key) = (folder.join("device.cer"), folder.join("device.key"));
    if key.exists() {
        return Ok(Arc::new(Identity::from_parts(std::fs::read(certificate)?, std::fs::read(key)?)));
    }
    let identity = Identity::create()?;
    write_private(&certificate, &identity.certificate)?;
    write_private(&key, identity.secret_key())?;
    Ok(Arc::new(identity))
}

async fn start(folder: &Path, name: &str, listen: &str) -> io::Result<(Arc<Node>, Receiver<Event>)> {
    let known = KnownDevices::open(&folder.join("known.json"))?;
    let listener = TcpListener::bind(listen).await?;
    println!("listening on {}", listener.local_addr()?);
    let (node, events) = Node::start(identity(folder)?, name, Device::Pc, known, listener, Times::default())?;
    Ok((Arc::new(node), events))
}

fn typed_digits(line: &[u8]) -> String {
    let mut digits = String::new();
    let mut bytes = line.iter().copied().peekable();
    while let Some(byte) = bytes.next() {
        if byte == 0x1b {
            if bytes.next_if_eq(&b'[').is_some() {
                while bytes.next().is_some_and(|byte| !(0x40..=0x7e).contains(&byte)) {}
            }
        } else if byte.is_ascii_digit() {
            digits.push(byte as char);
        }
    }
    digits
}

fn sees_the_same(input: &mut impl BufRead, digits: &str) -> bool {
    loop {
        print!("Type the 6 digits shown on the OTHER computer, then Enter: ");
        let _ = io::stdout().flush();
        let mut line = Vec::new();
        if !matches!(input.read_until(b'\n', &mut line), Ok(count) if count > 0) {
            println!("Could not read the keyboard.");
            return false;
        }
        let typed = typed_digits(&line);
        if typed == digits {
            println!("They match. Waiting for the other computer to confirm.");
            return true;
        }
        println!("Read {} digits that do not match this computer. Type them again, or press Ctrl+C if the two computers show different digits.", typed.len());
    }
}

fn words(result: PairingResult) -> &'static str {
    match result {
        PairingResult::Paired => "PAIRED",
        PairingResult::Cancelled => "FAILED: this computer cancelled",
        PairingResult::Crossed => "FAILED: both computers called each other, this one gave way",
        PairingResult::Busy => "FAILED: this computer is already pairing or being controlled",
        PairingResult::TimedOut => "FAILED: the 60 seconds are over",
        PairingResult::LeftByPeer => "FAILED: the other computer left, refused, or is not waiting for a pairing",
        PairingResult::Broken => "FAILED: the other computer sent wrong data",
        PairingResult::Failed => "FAILED: could not connect",
    }
}

async fn answer(node: &Arc<Node>, events: &mut Receiver<Event>) -> Option<PairingResult> {
    while let Some(event) = events.recv().await {
        match event {
            Event::Digits { name, digits } => {
                let node = node.clone();
                println!("\nThe other computer is {name}. This one shows: {digits}");
                tokio::task::spawn_blocking(move || {
                    if !sees_the_same(&mut io::stdin().lock(), &digits) {
                        node.cancel_pairing();
                    } else if !node.confirm(&digits) {
                        println!("This pairing ended before it was confirmed.");
                    }
                });
            }
            Event::PairingEnded(result) => return Some(result),
            _ => {}
        }
    }
    None
}

async fn hold(events: &mut Receiver<Event>, seconds: u64) {
    let start = Instant::now();
    let (mut connected, mut lost) = (0, 0);
    let _ = tokio::time::timeout(Duration::from_secs(seconds), async {
        while let Some(event) = events.recv().await {
            let at = start.elapsed().as_secs_f32();
            match event {
                Event::Connected { name, .. } => {
                    connected += 1;
                    println!("{at:8.1} s  connected to {name}");
                }
                Event::Disconnected { .. } => {
                    lost += 1;
                    println!("{at:8.1} s  connection lost");
                }
                Event::WrongCertificate { .. } => println!("{at:8.1} s  another device answers at the stored address"),
                _ => {}
            }
        }
    })
    .await;
    println!("{seconds} s: connected {connected} times, lost {lost} times");
}

async fn delay(node: &Node, events: &mut Receiver<Event>, count: usize) -> io::Result<()> {
    let wait = tokio::time::timeout(Duration::from_secs(20), async {
        loop {
            if let Event::Connected { id, name, .. } = events.recv().await? {
                return Some((id, name));
            }
        }
    });
    let Ok(Some((id, name))) = wait.await else { return Err(io::ErrorKind::TimedOut.into()) };
    let mut taken = Vec::with_capacity(count);
    for _ in 0..count {
        let start = Instant::now();
        if node.enter(&id, Enter { edge: None, fraction: 0.0 }).await? {
            node.leave(&id).await?;
        }
        taken.push(start.elapsed().as_secs_f64() * 1000.0);
        tokio::time::sleep(Duration::from_millis(8)).await;
    }
    taken.sort_by(f64::total_cmp);
    let at = |part: f64| taken[((taken.len() - 1) as f64 * part) as usize];
    println!("{name}: {count} round trips, p50 {:.2} ms, p95 {:.2} ms, p99 {:.2} ms, most {:.2} ms", at(0.5), at(0.95), at(0.99), at(1.0));
    Ok(())
}

#[tokio::main]
async fn main() -> io::Result<()> {
    let given: Vec<String> = std::env::args().skip(1).collect();
    let given: Vec<&str> = given.iter().map(String::as_str).collect();
    let folder = given.get(1).map(PathBuf::from).unwrap_or_default();
    match given[..] {
        ["id", _] => println!("{}", identity(&folder)?.id),
        ["wait", _, name, listen] => {
            let (node, mut events) = start(&folder, name, listen).await?;
            node.open_pairing(true);
            println!("Waiting for the other computer to call.");
            println!("\n{}", words(answer(&node, &mut events).await.unwrap_or(PairingResult::Failed)));
        }
        ["pair", _, name, listen, address] => {
            let (node, mut events) = start(&folder, name, listen).await?;
            let result = tokio::select! {
                result = node.pair(address, None) => result,
                _ = answer(&node, &mut events) => PairingResult::Failed,
            };
            println!("\n{}", words(result));
            tokio::time::sleep(Duration::from_millis(300)).await;
        }
        ["hold", _, name, listen, seconds] => {
            let (_node, mut events) = start(&folder, name, listen).await?;
            hold(&mut events, seconds.parse().map_err(io::Error::other)?).await;
        }
        ["delay", _, name, listen, count] => {
            let (node, mut events) = start(&folder, name, listen).await?;
            delay(&node, &mut events, count.parse().map_err(io::Error::other)?).await?;
        }
        _ => println!("{USAGE}"),
    }
    std::process::exit(0);
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn stray_characters_do_not_change_the_digits() {
        for line in [
            &b"303091\n"[..],
            b"  303 091 \r\n",
            b"\x1b[200~303091\x1b[201~\n",
            b"\x1b\x1b[A303091\n",
            b"\xc3303091\n",
            "\u{200b}\u{feff}303\u{301}091\n".as_bytes(),
            "yé303091\n".as_bytes(),
        ] {
            assert_eq!(typed_digits(line), "303091", "{line:?}");
        }
    }

    #[test]
    fn a_wrong_entry_can_be_repeated_and_the_end_of_input_is_no_agreement() {
        assert!(sees_the_same(&mut &b"yes\n123456\n\n303091\n"[..], "303091"));
        assert!(!sees_the_same(&mut &b"yes\n303092\n"[..], "303091"));
        assert!(!sees_the_same(&mut &b""[..], "303091"));
    }
}
