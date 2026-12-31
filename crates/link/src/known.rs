use crate::hello::Device;
use crate::pairing::is_id;
use serde_json::{Value, json};
use std::io::{self, Write};
use std::os::unix::fs::OpenOptionsExt;
use std::path::{Path, PathBuf};

#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct Rights {
    pub controls: bool,
    pub gets_clipboard: bool,
    pub sends_clipboard: bool,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Right {
    Controls,
    GetsClipboard,
    SendsClipboard,
}

impl Rights {
    pub fn set(&mut self, right: Right, is_on: bool) {
        match right {
            Right::Controls => self.controls = is_on,
            Right::GetsClipboard => self.gets_clipboard = is_on,
            Right::SendsClipboard => self.sends_clipboard = is_on,
        }
    }

    pub fn has_more_than(self, other: Rights) -> bool {
        self.controls && !other.controls || self.gets_clipboard && !other.gets_clipboard || self.sends_clipboard && !other.sends_clipboard
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Known {
    pub id: String,
    pub name: String,
    pub device: Device,
    pub address: Option<String>,
    pub rights: Rights,
}

pub struct KnownDevices {
    path: PathBuf,
    all: Vec<Known>,
    is_saved: bool,
}

impl KnownDevices {
    pub fn open(path: &Path) -> io::Result<KnownDevices> {
        let all = match std::fs::read(path) {
            Err(error) if error.kind() == io::ErrorKind::NotFound => Vec::new(),
            Err(error) => return Err(error),
            Ok(content) => {
                let entries = serde_json::from_slice::<Value>(&content).ok().and_then(|v| v.as_array().cloned());
                let read: Vec<Known> = entries.iter().flatten().filter_map(known_of).collect();
                if entries.is_none_or(|entries| entries.len() != read.len()) {
                    std::fs::copy(path, path.with_extension("bad"))?;
                }
                read
            }
        };
        Ok(KnownDevices { path: path.into(), all, is_saved: true })
    }

    pub fn is_saved(&self) -> bool {
        self.is_saved
    }

    pub fn all(&self) -> &[Known] {
        &self.all
    }

    pub fn find(&self, id: &str) -> Option<&Known> {
        self.all.iter().find(|known| known.id == id)
    }

    pub fn paired(&mut self, id: &str, name: &str, device: Device, address: Option<String>) -> io::Result<()> {
        self.replace(id, Some(Known { id: id.into(), name: name.into(), device, address, rights: Rights::default() }))
    }

    pub fn met(&mut self, id: &str, name: &str, device: Device, address: Option<String>) -> io::Result<()> {
        let Some(old) = self.find(id) else { return Ok(()) };
        let rights = if old.device == device { old.rights } else { Rights::default() };
        let address = address.or_else(|| old.address.clone());
        self.replace(id, Some(Known { id: id.into(), name: name.into(), device, address, rights }))
    }

    pub fn allow(&mut self, id: &str, rights: Rights) -> io::Result<()> {
        let Some(old) = self.find(id) else { return Ok(()) };
        self.replace(id, Some(Known { rights, ..old.clone() }))
    }

    pub fn forget(&mut self, id: &str) -> io::Result<()> {
        self.replace(id, None)
    }

    fn replace(&mut self, id: &str, new: Option<Known>) -> io::Result<()> {
        if self.is_saved && self.find(id) == new.as_ref() {
            return Ok(());
        }
        let place = self.all.iter().position(|known| known.id == id).unwrap_or(self.all.len());
        self.all.retain(|known| known.id != id);
        if let Some(new) = new {
            self.all.insert(place, new);
        }
        let result = self.save();
        self.is_saved = result.is_ok();
        result
    }

    fn save(&self) -> io::Result<()> {
        let entries: Vec<Value> = self
            .all
            .iter()
            .map(|known| {
                json!({
                    "id": known.id, "name": known.name, "kind": known.device.wire(), "address": known.address,
                    "controls": known.rights.controls, "getsClipboard": known.rights.gets_clipboard, "sendsClipboard": known.rights.sends_clipboard,
                })
            })
            .collect();
        write_private(&self.path, Value::from(entries).to_string().as_bytes())
    }
}

fn known_of(entry: &Value) -> Option<Known> {
    let right = |name: &str| entry[name].as_bool() == Some(true);
    let id = entry["id"].as_str().filter(|id| is_id(id))?;
    Some(Known {
        id: id.into(),
        name: crate::hello::clean_name(entry["name"].as_str()?),
        device: Device::of(entry.get("kind")),
        address: entry["address"].as_str().map(str::to_owned),
        rights: Rights { controls: right("controls"), gets_clipboard: right("getsClipboard"), sends_clipboard: right("sendsClipboard") },
    })
}

pub fn write_private(path: &Path, content: &[u8]) -> io::Result<()> {
    let temporary = path.with_extension("new");
    let _ = std::fs::remove_file(&temporary);
    let mut file = std::fs::OpenOptions::new().write(true).create_new(true).mode(0o600).open(&temporary)?;
    file.write_all(content)?;
    file.sync_all()?;
    std::fs::rename(&temporary, path)
}
