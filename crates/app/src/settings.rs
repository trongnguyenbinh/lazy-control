use crate::model::Options;
use lazy_desk::{Combo, Edge, Remap};
use lazy_link::known::write_private;
use serde_json::{Map, Value, json};
use std::collections::HashMap;
use std::io;
use std::path::{Path, PathBuf};

const MOST_REMAPS: usize = 40;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Place {
    pub edge: Edge,
    pub is_told: bool,
}

pub struct Settings {
    path: PathBuf,
    pub options: Options,
    pub places: HashMap<String, Place>,
    remaps: HashMap<String, Vec<Remap>>,
    pub is_saved: bool,
}

impl Settings {
    pub fn open(path: &Path) -> Settings {
        let saved: Value = std::fs::read(path).ok().and_then(|content| serde_json::from_slice(&content).ok()).unwrap_or_default();
        let number = |name: &str| saved[name].as_u64();
        let combo = Combo {
            modifiers: number("shortcutModifiers").and_then(|n| n.try_into().ok()).unwrap_or_default(),
            usage: number("shortcutUsage").and_then(|n| n.try_into().ok()).unwrap_or_default(),
        };
        let combo = if combo.is_usable() { combo } else { Combo::default() };
        let options = Options {
            swaps_command: saved["swapsCommand"].as_bool().unwrap_or(true),
            speed_percent: number("speedPercent").map_or(100, |n| n.clamp(50, 200) as u32),
            shortcut_modifiers: combo.modifiers,
            shortcut_usage: combo.usage,
        };
        let places = saved["places"].as_object().into_iter().flatten().filter_map(|(id, place)| {
            let edge = place["edge"].as_u64().and_then(|edge| Edge::of(edge.try_into().ok()?))?;
            Some((id.clone(), Place { edge, is_told: place["isTold"].as_bool().unwrap_or(false) }))
        });
        let remaps = saved["shortcuts"].as_object().into_iter().flatten();
        let remaps = remaps.map(|(id, rows)| (id.clone(), rows.as_array().into_iter().flatten().filter_map(remap_of).collect()));
        Settings { path: path.into(), options, places: places.collect(), remaps: remaps.collect(), is_saved: true }
    }

    pub fn remaps(&self, id: &str) -> Vec<Remap> {
        self.remaps.get(id).cloned().unwrap_or_else(Remap::usual)
    }

    pub fn set_remaps(&mut self, id: &str, rows: Vec<Remap>) -> bool {
        let is_double =
            |(place, row): (usize, &Remap)| row.is_on && rows[..place].iter().any(|other| other.is_on && other.is_from(row.from_modifiers, row.from_usage));
        if rows.len() > MOST_REMAPS || !rows.iter().all(Remap::is_usable) || rows.iter().enumerate().any(is_double) {
            return false;
        }
        if rows == Remap::usual() {
            self.remaps.remove(id)
        } else {
            self.remaps.insert(id.to_owned(), rows)
        };
        true
    }

    pub fn forget(&mut self, id: &str) {
        self.places.remove(id);
        self.remaps.remove(id);
    }

    pub fn save(&mut self) {
        self.is_saved = self.write().is_ok();
    }

    fn write(&self) -> io::Result<()> {
        let places: Map<String, Value> =
            self.places.iter().map(|(id, place)| (id.clone(), json!({ "edge": place.edge as u8, "isTold": place.is_told }))).collect();
        let shortcuts: Map<String, Value> = self.remaps.iter().map(|(id, rows)| (id.clone(), rows.iter().map(value_of).collect())).collect();
        let content = json!({
            "shortcuts": shortcuts,
            "swapsCommand": self.options.swaps_command, "speedPercent": self.options.speed_percent,
            "shortcutModifiers": self.options.shortcut_modifiers, "shortcutUsage": self.options.shortcut_usage, "places": places,
        });
        write_private(&self.path, content.to_string().as_bytes())
    }

    pub fn put(&mut self, id: &str, place: Place) -> bool {
        let taken = self.places.iter().find(|(other, saved)| *other != id && saved.edge == place.edge).map(|(other, _)| other.clone());
        if place.is_told && (taken.is_some() || self.places.contains_key(id)) {
            return false;
        }
        if let Some(other) = taken {
            self.places.remove(&other);
        }
        self.places.insert(id.to_owned(), place) != Some(place)
    }
}

fn value_of(row: &Remap) -> Value {
    json!({
        "isOn": row.is_on, "fromModifiers": row.from_modifiers, "fromUsage": row.from_usage, "toModifiers": row.to_modifiers, "toUsage": row.to_usage,
    })
}

fn remap_of(saved: &Value) -> Option<Remap> {
    let byte = |name: &str| saved[name].as_u64().and_then(|n| u8::try_from(n).ok());
    let row = Remap {
        is_on: saved["isOn"].as_bool()?,
        from_modifiers: byte("fromModifiers")?,
        from_usage: byte("fromUsage")?,
        to_modifiers: byte("toModifiers")?,
        to_usage: byte("toUsage"),
    };
    row.is_usable().then_some(row)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn another_computer_may_place_itself_once_and_only_at_a_free_edge() {
        let mut settings = Settings::open(Path::new("/nonexistent/settings.json"));
        let told = |edge| Place { edge, is_told: true };
        assert!(settings.put("a", told(Edge::Right)));
        assert!(!settings.put("a", told(Edge::Left)) && !settings.put("a", told(Edge::Top)));
        assert!(!settings.put("b", told(Edge::Right)));
        assert_eq!(settings.places["a"].edge, Edge::Right);
        assert!(settings.put("a", Place { edge: Edge::Left, is_told: false }));
        assert!(!settings.put("a", told(Edge::Top)));
        settings.forget("a");
        assert!(settings.put("a", told(Edge::Top)));
    }

    #[test]
    fn a_failed_save_is_remembered_until_one_succeeds() {
        let folder = std::env::temp_dir().join(format!("lazy-settings-{}", std::process::id()));
        let mut settings = Settings::open(&folder.join("settings.json"));
        settings.save();
        assert!(!settings.is_saved);
        std::fs::create_dir_all(&folder).unwrap();
        settings.save();
        assert!(settings.is_saved);
    }
}
