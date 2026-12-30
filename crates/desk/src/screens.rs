#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(u8)]
pub enum Edge {
    Left = 0,
    Top = 1,
    Right = 2,
    Bottom = 3,
}

impl Edge {
    pub fn of(number: u8) -> Option<Edge> {
        [Edge::Left, Edge::Top, Edge::Right, Edge::Bottom].into_iter().find(|edge| *edge as u8 == number)
    }

    pub fn opposite(self) -> Edge {
        match self {
            Edge::Left => Edge::Right,
            Edge::Top => Edge::Bottom,
            Edge::Right => Edge::Left,
            Edge::Bottom => Edge::Top,
        }
    }
}

#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct Point {
    pub x: f64,
    pub y: f64,
}

#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Rect {
    pub x: f64,
    pub y: f64,
    pub width: f64,
    pub height: f64,
}

impl Rect {
    fn nearest(&self, point: Point) -> Point {
        Point { x: point.x.clamp(self.x, self.x + self.width - 1.0), y: point.y.clamp(self.y, self.y + self.height - 1.0) }
    }
}

#[derive(Debug, Clone, PartialEq)]
pub struct Screens {
    all: Vec<Rect>,
}

impl Screens {
    pub fn new(all: Vec<Rect>) -> Screens {
        let all: Vec<Rect> = all.into_iter().filter(|rect| rect.width >= 1.0 && rect.height >= 1.0).collect();
        Screens { all: if all.is_empty() { vec![Rect { x: 0.0, y: 0.0, width: 1.0, height: 1.0 }] } else { all } }
    }

    fn bounds(&self) -> (Point, Point) {
        let least = |side: fn(&Rect) -> f64| self.all.iter().map(side).fold(f64::INFINITY, f64::min);
        let most = |side: fn(&Rect) -> f64| self.all.iter().map(side).fold(f64::NEG_INFINITY, f64::max);
        (Point { x: least(|r| r.x), y: least(|r| r.y) }, Point { x: most(|r| r.x + r.width) - 1.0, y: most(|r| r.y + r.height) - 1.0 })
    }

    pub fn nearest(&self, point: Point) -> Point {
        let distance = |near: Point| (near.x - point.x).powi(2) + (near.y - point.y).powi(2);
        self.all.iter().map(|rect| rect.nearest(point)).min_by(|a, b| distance(*a).total_cmp(&distance(*b))).unwrap_or(point)
    }

    pub fn beyond(&self, edge: Edge, point: Point) -> f64 {
        let (low, high) = self.bounds();
        match edge {
            Edge::Left => low.x - point.x,
            Edge::Top => low.y - point.y,
            Edge::Right => point.x - high.x,
            Edge::Bottom => point.y - high.y,
        }
    }

    pub fn fraction(&self, edge: Edge, point: Point) -> f64 {
        let (low, high) = self.bounds();
        let part = match edge {
            Edge::Left | Edge::Right => (point.y - low.y) / (high.y - low.y).max(1.0),
            Edge::Top | Edge::Bottom => (point.x - low.x) / (high.x - low.x).max(1.0),
        };
        part.clamp(0.0, 1.0)
    }

    pub fn at(&self, edge: Edge, fraction: f64, inside: f64) -> Point {
        let (low, high) = self.bounds();
        let along = |from: f64, to: f64| from + (to - from) * fraction.clamp(0.0, 1.0);
        self.nearest(match edge {
            Edge::Left => Point { x: low.x + inside, y: along(low.y, high.y) },
            Edge::Right => Point { x: high.x - inside, y: along(low.y, high.y) },
            Edge::Top => Point { x: along(low.x, high.x), y: low.y + inside },
            Edge::Bottom => Point { x: along(low.x, high.x), y: high.y - inside },
        })
    }
}
