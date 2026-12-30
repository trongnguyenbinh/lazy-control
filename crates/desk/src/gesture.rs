const FIRST: u8 = 0x68;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Gesture {
    Back,
    Forward,
    ZoomIn,
    ZoomOut,
    SpaceLeft,
    SpaceRight,
    Overview,
    AppWindows,
    Apps,
    ShowDesktop,
}

impl Gesture {
    pub const ALL: [Gesture; 10] = [
        Gesture::Back,
        Gesture::Forward,
        Gesture::ZoomIn,
        Gesture::ZoomOut,
        Gesture::SpaceLeft,
        Gesture::SpaceRight,
        Gesture::Overview,
        Gesture::AppWindows,
        Gesture::Apps,
        Gesture::ShowDesktop,
    ];

    pub fn usage(self) -> u8 {
        FIRST + self as u8
    }

    pub fn of(usage: u8) -> Option<Gesture> {
        usage.checked_sub(FIRST).and_then(|place| Self::ALL.get(place as usize)).copied()
    }
}
