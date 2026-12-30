use std::process::Command;

fn main() {
    println!("cargo:rerun-if-env-changed=LAZY_BUILD");
    println!("cargo:rerun-if-changed=build.txt");
    println!("cargo:rerun-if-changed=../../.git/logs/HEAD");
    let written = std::fs::read_to_string("build.txt").unwrap_or_default();
    let asked = || Command::new("git").args(["rev-parse", "--short=7", "HEAD"]).output().ok().filter(|out| out.status.success());
    let build = std::env::var("LAZY_BUILD")
        .ok()
        .or_else(|| (!written.starts_with('$')).then(|| written.trim().chars().take(7).collect()))
        .or_else(|| asked().map(|out| String::from_utf8_lossy(&out.stdout).trim().to_owned()))
        .unwrap_or_else(|| "unknown".into());
    println!("cargo:rustc-env=LAZY_BUILD={build}");
}
