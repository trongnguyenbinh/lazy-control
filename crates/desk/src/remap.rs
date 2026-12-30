use crate::keys::is_modifier;

const FUNCTION_KEYS: std::ops::RangeInclusive<u8> = 0x3a..=0x45;
const PLAYABLE: std::ops::RangeInclusive<u8> = 0x04..=0x65;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Remap {
    pub is_on: bool,
    pub from_modifiers: u8,
    pub from_usage: u8,
    pub to_modifiers: u8,
    pub to_usage: Option<u8>,
}

pub fn one_side(bits: u8) -> u8 {
    (bits | bits >> 4) & 0x0f
}

impl Remap {
    pub fn is_usable(&self) -> bool {
        let is_from = PLAYABLE.contains(&self.from_usage) && (one_side(self.from_modifiers) != 0 || FUNCTION_KEYS.contains(&self.from_usage));
        let is_to = self.to_usage.map_or(self.to_modifiers != 0, |usage| PLAYABLE.contains(&usage) && !is_modifier(usage));
        is_from && is_to
    }

    pub fn is_from(&self, modifiers: u8, usage: u8) -> bool {
        self.from_usage == usage && one_side(self.from_modifiers) == one_side(modifiers)
    }

    pub fn usual() -> Vec<Remap> {
        let row = |from_usage, to_modifiers, to_usage| Remap { is_on: false, from_modifiers: 0x01, from_usage, to_modifiers, to_usage };
        vec![row(0x52, 0x08, None), row(0x50, 0x0c, Some(0x50)), row(0x4f, 0x0c, Some(0x4f)), row(0x51, 0x08, Some(0x04))]
    }
}
