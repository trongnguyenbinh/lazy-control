#[cfg_attr(not(target_os = "linux"), allow(dead_code))]
mod layout;

#[cfg(target_os = "linux")]
mod capture;
#[cfg(target_os = "linux")]
mod hands;
#[cfg(target_os = "linux")]
mod journal;
#[cfg(target_os = "linux")]
mod language;
#[cfg(target_os = "linux")]
mod play;
#[cfg(target_os = "linux")]
mod shortcut;
#[cfg(target_os = "linux")]
mod start;
#[cfg(target_os = "linux")]
mod texts;
#[cfg(target_os = "linux")]
mod window;

#[cfg(target_os = "linux")]
fn main() {
    start::run();
}

#[cfg(not(target_os = "linux"))]
fn main() {
    eprintln!("Lazy Control for Ubuntu runs on Linux only.");
}
