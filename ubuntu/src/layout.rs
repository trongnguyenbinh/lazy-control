use lazy_app::{Gesture, ScreenRect, Side};

const FAR: f64 = 100_000.0;
const UNITS_PER_STEP: f64 = 120.0;
const PIXELS_PER_STEP: f64 = 10.0;

fn low(all: &[ScreenRect]) -> (f64, f64) {
    all.iter().fold((f64::INFINITY, f64::INFINITY), |(x, y), rect| (x.min(rect.x), y.min(rect.y)))
}

fn high(all: &[ScreenRect]) -> (f64, f64) {
    all.iter().fold((f64::NEG_INFINITY, f64::NEG_INFINITY), |(x, y), rect| (x.max(rect.x + rect.width), y.max(rect.y + rect.height)))
}

pub fn barriers(all: &[ScreenRect], side: Side) -> Vec<(i32, i32, i32, i32)> {
    let ((left, top), (right, bottom)) = (low(all), high(all));
    all.iter()
        .filter_map(|rect| {
            let (x, y, end_x, end_y) = (rect.x, rect.y, rect.x + rect.width, rect.y + rect.height);
            let (is_outer, line) = match side {
                Side::Left => (x == left, (x, y, x, end_y - 1.0)),
                Side::Right => (end_x == right, (end_x, y, end_x, end_y - 1.0)),
                Side::Top => (y == top, (x, y, end_x - 1.0, y)),
                Side::Bottom => (end_y == bottom, (x, end_y, end_x - 1.0, end_y)),
            };
            is_outer.then_some((line.0 as i32, line.1 as i32, line.2 as i32, line.3 as i32))
        })
        .collect()
}

pub fn fraction(all: &[ScreenRect], side: Side, at: (f64, f64)) -> f64 {
    let (from, to) = (low(all), high(all));
    let part = match side {
        Side::Left | Side::Right => (at.1 - from.1) / (to.1 - from.1 - 1.0).max(1.0),
        Side::Top | Side::Bottom => (at.0 - from.0) / (to.0 - from.0 - 1.0).max(1.0),
    };
    part.clamp(0.0, 1.0)
}

pub fn steps_to(all: &[ScreenRect], x: f64, y: f64) -> [(f64, f64); 2] {
    let corner = all
        .iter()
        .filter(|rect| rect.x == low(all).0)
        .fold((0.0, f64::NEG_INFINITY), |corner, rect| if rect.y + rect.height > corner.1 { (rect.x, rect.y + rect.height) } else { corner });
    [(-FAR, FAR), (x - corner.0, y - (corner.1 - 1.0))]
}

const CONTROL: u16 = 29;
const ALT: u16 = 56;
const SUPER: u16 = 125;

pub fn keys_of(gesture: Gesture, saved: impl Fn(&str, &str) -> Vec<String>) -> Option<Vec<u16>> {
    const KEYS: [(&str, &[u16]); 8] = [
        ("<Control><Alt>Left", &[CONTROL, ALT, 105]),
        ("<Super>Page_Up", &[SUPER, 104]),
        ("<Control><Alt>Right", &[CONTROL, ALT, 106]),
        ("<Super>Page_Down", &[SUPER, 109]),
        ("<Super>a", &[SUPER, 30]),
        ("<Super>d", &[SUPER, 32]),
        ("<Primary><Super>d", &[CONTROL, SUPER, 32]),
        ("<Super>s", &[SUPER, 31]),
    ];
    let (window, shell) = ("org.gnome.desktop.wm.keybindings", "org.gnome.shell.keybindings");
    let chosen = |schema: &str, key: &str| {
        let own = saved(schema, key);
        KEYS.iter().find(|(name, _)| own.iter().any(|saved| saved == name)).map(|(_, keys)| keys.to_vec())
    };
    match gesture {
        Gesture::Back => Some(vec![ALT, 105]),
        Gesture::Forward => Some(vec![ALT, 106]),
        Gesture::ZoomIn => Some(vec![CONTROL, 13]),
        Gesture::ZoomOut => Some(vec![CONTROL, 12]),
        Gesture::SpaceLeft => chosen(window, "switch-to-workspace-left"),
        Gesture::SpaceRight => chosen(window, "switch-to-workspace-right"),
        Gesture::Overview | Gesture::AppWindows => {
            let is_usual = saved("org.gnome.mutter", "overlay-key").iter().any(|key| key.starts_with("Super"));
            chosen(shell, "toggle-overview").or(is_usual.then(|| vec![SUPER]))
        }
        Gesture::Apps => chosen(shell, "toggle-application-view"),
        Gesture::ShowDesktop => chosen(window, "show-desktop"),
    }
}

#[derive(Default)]
pub struct Wheel {
    rest: (f64, f64),
}

impl Wheel {
    pub fn units(&mut self, dx: i32, dy: i32) -> (i32, i32) {
        self.add(dx as f64 / UNITS_PER_STEP, dy as f64 / UNITS_PER_STEP)
    }

    pub fn pixels(&mut self, dx: f32, dy: f32) -> (i32, i32) {
        self.add(dx as f64 / PIXELS_PER_STEP, dy as f64 / PIXELS_PER_STEP)
    }

    fn add(&mut self, dx: f64, dy: f64) -> (i32, i32) {
        self.rest.0 += dx;
        self.rest.1 -= dy;
        let whole = (self.rest.1.trunc(), self.rest.0.trunc());
        self.rest.1 -= whole.0;
        self.rest.0 -= whole.1;
        (whole.0 as i32, whole.1 as i32)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn rect(x: f64, y: f64, width: f64, height: f64) -> ScreenRect {
        ScreenRect { x, y, width, height }
    }

    #[test]
    fn only_outer_edges_get_a_barrier() {
        let all = [rect(0.0, 0.0, 1920.0, 1080.0), rect(1920.0, 0.0, 2560.0, 1440.0)];
        assert_eq!(barriers(&all, Side::Right), [(4480, 0, 4480, 1439)]);
        assert_eq!(barriers(&all, Side::Left), [(0, 0, 0, 1079)]);
        assert_eq!(barriers(&all, Side::Top), [(0, 0, 1919, 0), (1920, 0, 4479, 0)]);
        assert_eq!(barriers(&all, Side::Bottom), [(1920, 1440, 4479, 1440)]);
    }

    #[test]
    fn the_fraction_runs_along_the_edge() {
        let all = [rect(0.0, 0.0, 1920.0, 1080.0)];
        assert_eq!(fraction(&all, Side::Right, (1919.0, 0.0)), 0.0);
        assert_eq!(fraction(&all, Side::Right, (1919.0, 1079.0)), 1.0);
        assert_eq!(fraction(&all, Side::Top, (5000.0, 0.0)), 1.0);
    }

    #[test]
    fn relative_steps_reach_the_wanted_place() {
        let all = [rect(0.0, 0.0, 1920.0, 1080.0)];
        let mut at: (f64, f64) = (700.0, 300.0);
        for (dx, dy) in steps_to(&all, 1915.0, 540.0) {
            at = ((at.0 + dx).clamp(0.0, 1919.0), (at.1 + dy).clamp(0.0, 1079.0));
        }
        assert_eq!(at, (1915.0, 540.0));
    }

    #[test]
    fn gestures_press_the_shortcuts_that_gnome_has() {
        let saved = |_: &str, key: &str| -> Vec<String> {
            let all: &[&str] = match key {
                "switch-to-workspace-left" => &["<Super>Page_Up", "<Control><Alt>Left"],
                "switch-to-workspace-right" => &["<Super>Page_Down"],
                "toggle-application-view" => &["<Super>a"],
                "overlay-key" => &["Super"],
                _ => &[],
            };
            all.iter().map(|name| name.to_string()).collect()
        };
        assert_eq!(keys_of(Gesture::SpaceLeft, saved), Some(vec![29, 56, 105]));
        assert_eq!(keys_of(Gesture::SpaceRight, saved), Some(vec![125, 109]));
        assert_eq!(keys_of(Gesture::Overview, saved), Some(vec![125]));
        assert_eq!(keys_of(Gesture::Apps, saved), Some(vec![125, 30]));
        assert_eq!(keys_of(Gesture::ShowDesktop, saved), None);
        assert_eq!(keys_of(Gesture::Overview, |_: &str, _: &str| Vec::new()), None);
        assert_eq!(keys_of(Gesture::Back, saved), Some(vec![56, 105]));
    }

    #[test]
    fn a_wheel_keeps_the_rest_and_turns_the_sign() {
        let mut wheel = Wheel::default();
        assert_eq!(wheel.units(0, 120), (-1, 0));
        assert_eq!(wheel.units(0, -60), (0, 0));
        assert_eq!(wheel.units(120, -60), (1, 1));
        assert_eq!(wheel.pixels(0.0, 25.0), (-2, 0));
        assert_eq!(wheel.pixels(0.0, 5.0), (-1, 0));
    }
}
