pub const CONTROL: u8 = 0xe0;
pub const SHIFT: u8 = 0xe1;
pub const ALT: u8 = 0xe2;
pub const COMMAND: u8 = 0xe3;
pub const RIGHT_COMMAND: u8 = 0xe7;
pub const ENTER: u8 = 0x28;
pub const TAB: u8 = 0x2b;
pub const Q: u8 = 0x14;

pub fn is_modifier(usage: u8) -> bool {
    (CONTROL..=RIGHT_COMMAND).contains(&usage)
}

pub fn modifier_bit(usage: u8) -> u8 {
    if is_modifier(usage) { 1 << (usage - CONTROL) } else { 0 }
}

pub fn swapped(usage: u8) -> u8 {
    match usage {
        0xe0 => 0xe3,
        0xe3 => 0xe0,
        0xe4 => 0xe7,
        0xe7 => 0xe4,
        other => other,
    }
}

const PAIRS: &[(u8, Option<u16>, Option<u16>)] = &[
    (0x04, Some(0), Some(30)),
    (0x05, Some(11), Some(48)),
    (0x06, Some(8), Some(46)),
    (0x07, Some(2), Some(32)),
    (0x08, Some(14), Some(18)),
    (0x09, Some(3), Some(33)),
    (0x0a, Some(5), Some(34)),
    (0x0b, Some(4), Some(35)),
    (0x0c, Some(34), Some(23)),
    (0x0d, Some(38), Some(36)),
    (0x0e, Some(40), Some(37)),
    (0x0f, Some(37), Some(38)),
    (0x10, Some(46), Some(50)),
    (0x11, Some(45), Some(49)),
    (0x12, Some(31), Some(24)),
    (0x13, Some(35), Some(25)),
    (0x14, Some(12), Some(16)),
    (0x15, Some(15), Some(19)),
    (0x16, Some(1), Some(31)),
    (0x17, Some(17), Some(20)),
    (0x18, Some(32), Some(22)),
    (0x19, Some(9), Some(47)),
    (0x1a, Some(13), Some(17)),
    (0x1b, Some(7), Some(45)),
    (0x1c, Some(16), Some(21)),
    (0x1d, Some(6), Some(44)),
    (0x1e, Some(18), Some(2)),
    (0x1f, Some(19), Some(3)),
    (0x20, Some(20), Some(4)),
    (0x21, Some(21), Some(5)),
    (0x22, Some(23), Some(6)),
    (0x23, Some(22), Some(7)),
    (0x24, Some(26), Some(8)),
    (0x25, Some(28), Some(9)),
    (0x26, Some(25), Some(10)),
    (0x27, Some(29), Some(11)),
    (0x28, Some(36), Some(28)),
    (0x29, Some(53), Some(1)),
    (0x2a, Some(51), Some(14)),
    (0x2b, Some(48), Some(15)),
    (0x2c, Some(49), Some(57)),
    (0x2d, Some(27), Some(12)),
    (0x2e, Some(24), Some(13)),
    (0x2f, Some(33), Some(26)),
    (0x30, Some(30), Some(27)),
    (0x31, Some(42), Some(43)),
    (0x33, Some(41), Some(39)),
    (0x34, Some(39), Some(40)),
    (0x35, Some(50), Some(41)),
    (0x36, Some(43), Some(51)),
    (0x37, Some(47), Some(52)),
    (0x38, Some(44), Some(53)),
    (0x39, Some(57), Some(58)),
    (0x3a, Some(122), Some(59)),
    (0x3b, Some(120), Some(60)),
    (0x3c, Some(99), Some(61)),
    (0x3d, Some(118), Some(62)),
    (0x3e, Some(96), Some(63)),
    (0x3f, Some(97), Some(64)),
    (0x40, Some(98), Some(65)),
    (0x41, Some(100), Some(66)),
    (0x42, Some(101), Some(67)),
    (0x43, Some(109), Some(68)),
    (0x44, Some(103), Some(87)),
    (0x45, Some(111), Some(88)),
    (0x46, None, Some(99)),
    (0x47, None, Some(70)),
    (0x48, None, Some(119)),
    (0x49, Some(114), Some(110)),
    (0x4a, Some(115), Some(102)),
    (0x4b, Some(116), Some(104)),
    (0x4c, Some(117), Some(111)),
    (0x4d, Some(119), Some(107)),
    (0x4e, Some(121), Some(109)),
    (0x4f, Some(124), Some(106)),
    (0x50, Some(123), Some(105)),
    (0x51, Some(125), Some(108)),
    (0x52, Some(126), Some(103)),
    (0x53, Some(71), Some(69)),
    (0x54, Some(75), Some(98)),
    (0x55, Some(67), Some(55)),
    (0x56, Some(78), Some(74)),
    (0x57, Some(69), Some(78)),
    (0x58, Some(76), Some(96)),
    (0x59, Some(83), Some(79)),
    (0x5a, Some(84), Some(80)),
    (0x5b, Some(85), Some(81)),
    (0x5c, Some(86), Some(75)),
    (0x5d, Some(87), Some(76)),
    (0x5e, Some(88), Some(77)),
    (0x5f, Some(89), Some(71)),
    (0x60, Some(91), Some(72)),
    (0x61, Some(92), Some(73)),
    (0x62, Some(82), Some(82)),
    (0x63, Some(65), Some(83)),
    (0x64, Some(10), Some(86)),
    (0x65, Some(110), Some(127)),
    (0xe0, Some(59), Some(29)),
    (0xe1, Some(56), Some(42)),
    (0xe2, Some(58), Some(56)),
    (0xe3, Some(55), Some(125)),
    (0xe4, Some(62), Some(97)),
    (0xe5, Some(60), Some(54)),
    (0xe6, Some(61), Some(100)),
    (0xe7, Some(54), Some(126)),
];

const MEDIA: &[(u16, u16, u16)] = &[(0xcd, 16, 164), (0xb5, 17, 163), (0xb6, 18, 165), (0xe2, 7, 113), (0xe9, 0, 115), (0xea, 1, 114)];

pub fn from_mac(code: u16) -> Option<u8> {
    PAIRS.iter().find(|pair| pair.1 == Some(code)).map(|pair| pair.0)
}

pub fn to_mac(usage: u8) -> Option<u16> {
    PAIRS.iter().find(|pair| pair.0 == usage).and_then(|pair| pair.1)
}

pub fn from_linux(code: u16) -> Option<u8> {
    PAIRS.iter().find(|pair| pair.2 == Some(code)).map(|pair| pair.0)
}

pub fn to_linux(usage: u8) -> Option<u16> {
    PAIRS.iter().find(|pair| pair.0 == usage).and_then(|pair| pair.2)
}

pub fn media_to_mac(usage: u16) -> Option<u16> {
    MEDIA.iter().find(|pair| pair.0 == usage).map(|pair| pair.1)
}

pub fn media_to_linux(usage: u16) -> Option<u16> {
    MEDIA.iter().find(|pair| pair.0 == usage).map(|pair| pair.2)
}

pub fn media_from_linux(code: u16) -> Option<u16> {
    MEDIA.iter().find(|pair| pair.2 == code).map(|pair| pair.0)
}
