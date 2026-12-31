use gtk::glib;
use lazy_app::t;
use lazy_app::words::set_language;
use std::path::Path;

const FILE: &str = "language";

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Language {
    System,
    English,
    Vietnamese,
}

impl Language {
    pub const ALL: [Language; 3] = [Language::System, Language::English, Language::Vietnamese];

    pub fn title(self) -> &'static str {
        match self {
            Language::System => t("language.system"),
            Language::English => t("language.en"),
            Language::Vietnamese => t("language.vi"),
        }
    }

    fn tag(self) -> &'static str {
        match self {
            Language::System => "",
            Language::English => "en",
            Language::Vietnamese => "vi",
        }
    }

    pub fn saved(folder: &Path) -> Language {
        let tag = std::fs::read_to_string(folder.join(FILE)).unwrap_or_default();
        Language::ALL.into_iter().find(|language| language.tag() == tag.trim()).unwrap_or(Language::System)
    }

    pub fn save(self, folder: &Path) -> bool {
        std::fs::write(folder.join(FILE), self.tag()).is_ok()
    }

    pub fn apply(self) {
        let system = || glib::language_names().first().map(ToString::to_string).unwrap_or_default();
        set_language(if self == Language::System { system() } else { self.tag().into() });
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_choice_is_remembered_and_anything_else_follows_the_system() {
        let folder = std::env::temp_dir().join(format!("lazy-language-{}", std::process::id()));
        std::fs::create_dir_all(&folder).unwrap();
        assert_eq!(Language::saved(&folder), Language::System);
        for language in Language::ALL {
            assert!(language.save(&folder));
            assert_eq!(Language::saved(&folder), language);
        }
        std::fs::write(folder.join(FILE), "fr").unwrap();
        assert_eq!(Language::saved(&folder), Language::System);
        let _ = std::fs::remove_dir_all(folder);
    }
}
