#[cfg_attr(not(target_os = "linux"), allow(dead_code))]
mod layout;
#[cfg_attr(not(target_os = "linux"), allow(dead_code))]
mod pages;
#[cfg_attr(not(target_os = "linux"), allow(dead_code))]
mod search;

#[cfg(target_os = "linux")]
mod capture;
#[cfg(target_os = "linux")]
mod devices;
#[cfg(target_os = "linux")]
mod find;
#[cfg(target_os = "linux")]
mod hands;
#[cfg(target_os = "linux")]
mod home;
#[cfg(target_os = "linux")]
mod journal;
#[cfg(target_os = "linux")]
mod language;
#[cfg(target_os = "linux")]
mod pairing;
#[cfg(target_os = "linux")]
mod play;
#[cfg(target_os = "linux")]
mod sections;
#[cfg(target_os = "linux")]
mod settings;
#[cfg(target_os = "linux")]
mod shortcut;
#[cfg(all(target_os = "linux", feature = "trial"))]
mod shots;
#[cfg(target_os = "linux")]
mod sidebar;
#[cfg(target_os = "linux")]
mod start;
#[cfg(target_os = "linux")]
mod texts;
#[cfg(target_os = "linux")]
mod widgets;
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
