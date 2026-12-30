#[cfg(target_os = "linux")]
mod bluetooth;
#[cfg(target_os = "linux")]
mod capture;
#[cfg(target_os = "linux")]
mod typing;

#[cfg(target_os = "linux")]
type Outcome<T> = Result<T, Box<dyn std::error::Error>>;

#[cfg(target_os = "linux")]
async fn ask(question: &str) -> String {
    use tokio::io::{AsyncBufReadExt, BufReader};
    println!("{question}");
    let mut line = String::new();
    let _ = BufReader::with_capacity(1, tokio::io::stdin()).read_line(&mut line).await;
    line.trim_end_matches(['\r', '\n']).to_owned()
}

#[cfg(target_os = "linux")]
#[tokio::main(flavor = "current_thread")]
async fn main() {
    let is_done = trial().await.inspect_err(|error| println!("DỪNG: {error}")).is_ok();
    std::process::exit(!is_done as i32);
}

#[cfg(target_os = "linux")]
async fn trial() -> Outcome<()> {
    match std::env::args().nth(1).as_deref() {
        Some("esc") => capture::by_escape().await,
        Some("crash") => capture::by_crash().await,
        Some("crash-child") => capture::child().await,
        Some("type") => typing::run().await,
        Some("bluetooth-look") => bluetooth::look().await,
        Some("bluetooth") => bluetooth::run().await,
        _ => Err("milestone-0 esc | crash | type | bluetooth-look | bluetooth".into()),
    }
}

#[cfg(not(target_os = "linux"))]
fn main() {
    eprintln!("This trial runs on Linux only.");
}
