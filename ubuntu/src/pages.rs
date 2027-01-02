use lazy_app::t;
use std::path::Path;

const FILE: &str = "folded";

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Page {
    Home,
    Devices,
    Add,
    Permissions,
    Journal,
    Settings,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Group {
    Devices,
    App,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Item {
    Page(Page),
    Group(Group),
}

pub const MENU: [Item; 7] = [
    Item::Page(Page::Home),
    Item::Group(Group::Devices),
    Item::Page(Page::Devices),
    Item::Page(Page::Add),
    Item::Page(Page::Permissions),
    Item::Group(Group::App),
    Item::Page(Page::Journal),
];
pub const FOOT: [Item; 1] = [Item::Page(Page::Settings)];

impl Page {
    pub const ALL: [Page; 6] = [Page::Home, Page::Devices, Page::Add, Page::Permissions, Page::Journal, Page::Settings];

    pub fn title(self) -> &'static str {
        match self {
            Page::Home => t("page.home"),
            Page::Devices => t("page.devices"),
            Page::Add => t("page.add"),
            Page::Permissions => t("page.permissions"),
            Page::Journal => t("page.journal"),
            Page::Settings => t("page.settings"),
        }
    }

    pub fn icon(self) -> &'static str {
        match self {
            Page::Home => "go-home-symbolic",
            Page::Devices => "computer-symbolic",
            Page::Add => "list-add-symbolic",
            Page::Permissions => "security-high-symbolic",
            Page::Journal => "document-open-recent-symbolic",
            Page::Settings => "emblem-system-symbolic",
        }
    }

    pub fn group(self) -> Option<Group> {
        match self {
            Page::Devices | Page::Add | Page::Permissions => Some(Group::Devices),
            Page::Journal => Some(Group::App),
            Page::Home | Page::Settings => None,
        }
    }
}

impl Group {
    const ALL: [Group; 2] = [Group::Devices, Group::App];

    pub fn title(self) -> &'static str {
        match self {
            Group::Devices => t("group.devices"),
            Group::App => t("group.app"),
        }
    }

    fn tag(self) -> &'static str {
        match self {
            Group::Devices => "devices",
            Group::App => "app",
        }
    }
}

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Folded(Vec<Group>);

impl Folded {
    pub fn saved(folder: &Path) -> Folded {
        let text = std::fs::read_to_string(folder.join(FILE)).unwrap_or_default();
        Folded(Group::ALL.into_iter().filter(|group| text.trim().split(',').any(|tag| tag == group.tag())).collect())
    }

    pub fn save(&self, folder: &Path) -> bool {
        let tags: Vec<_> = self.0.iter().map(|group| group.tag()).collect();
        std::fs::write(folder.join(FILE), tags.join(",")).is_ok()
    }

    pub fn has(&self, group: Group) -> bool {
        self.0.contains(&group)
    }

    pub fn turn(&mut self, group: Group) {
        if self.has(group) {
            self.0.retain(|folded| *folded != group);
        } else {
            self.0.push(group);
        }
    }

    pub fn reveal(&mut self, page: Page) -> bool {
        let is_hidden = !self.shows(Item::Page(page));
        self.0.retain(|folded| Some(*folded) != page.group());
        is_hidden
    }

    pub fn shows(&self, item: Item) -> bool {
        match item {
            Item::Page(page) => !page.group().is_some_and(|group| self.has(group)),
            Item::Group(_) => true,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_page_is_in_the_sidebar_once_and_below_its_group() {
        let mut group = None;
        let mut pages = Vec::new();
        for item in MENU.into_iter().chain(FOOT) {
            match item {
                Item::Group(next) => group = Some(next),
                Item::Page(page) => {
                    assert!(page.group().is_none() || page.group() == group, "{page:?}");
                    pages.push(page);
                }
            }
        }
        assert_eq!(pages, Page::ALL);
    }

    #[test]
    fn a_folded_group_hides_its_pages_until_one_is_opened() {
        let mut folded = Folded::default();
        folded.turn(Group::Devices);
        assert!(!folded.shows(Item::Page(Page::Permissions)) && folded.shows(Item::Group(Group::Devices)));
        assert!(folded.shows(Item::Page(Page::Journal)) && folded.shows(Item::Page(Page::Home)));
        assert!(!folded.reveal(Page::Home) && folded.has(Group::Devices));
        assert!(folded.reveal(Page::Permissions) && !folded.reveal(Page::Permissions));
        assert_eq!(folded, Folded::default());
    }

    #[test]
    fn folded_groups_are_remembered_and_unknown_ones_are_dropped() {
        let folder = std::env::temp_dir().join(format!("lazy-folded-{}", std::process::id()));
        std::fs::create_dir_all(&folder).unwrap();
        assert_eq!(Folded::saved(&folder), Folded::default());
        let mut folded = Folded::default();
        for group in Group::ALL {
            folded.turn(group);
            assert!(folded.save(&folder));
            assert_eq!(Folded::saved(&folder), folded);
        }
        std::fs::write(folder.join(FILE), "phone,app").unwrap();
        assert_eq!(Folded::saved(&folder), Folded(vec![Group::App]));
        let _ = std::fs::remove_dir_all(folder);
    }
}
