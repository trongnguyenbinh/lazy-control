use std::collections::HashMap;
use std::sync::OnceLock;
use std::sync::atomic::{AtomicBool, Ordering::Relaxed};

const ENGLISH: &str = include_str!("../words/en.txt");
const VIETNAMESE: &str = include_str!("../words/vi.txt");

static IS_VIETNAMESE: AtomicBool = AtomicBool::new(false);
static TABLES: OnceLock<[HashMap<&'static str, &'static str>; 2]> = OnceLock::new();

fn table_of(text: &'static str) -> HashMap<&'static str, &'static str> {
    text.lines().filter_map(|line| line.split_once(" = ")).collect()
}

pub fn is_vietnamese(tag: &str) -> bool {
    tag.split(['-', '_', '.']).next().is_some_and(|language| language.eq_ignore_ascii_case("vi"))
}

#[uniffi::export]
pub fn set_language(tag: String) {
    IS_VIETNAMESE.store(is_vietnamese(&tag), Relaxed);
}

#[uniffi::export]
pub fn words(key: String, values: Vec<String>) -> String {
    let values: Vec<&str> = values.iter().map(String::as_str).collect();
    say(&key, &values)
}

pub fn say(key: &str, values: &[&str]) -> String {
    said(IS_VIETNAMESE.load(Relaxed), key, values)
}

pub fn t(key: &'static str) -> &'static str {
    table(IS_VIETNAMESE.load(Relaxed)).get(key).copied().unwrap_or(key)
}

fn table(is_vietnamese: bool) -> &'static HashMap<&'static str, &'static str> {
    &TABLES.get_or_init(|| [table_of(ENGLISH), table_of(VIETNAMESE)])[usize::from(is_vietnamese)]
}

pub fn decimal(number: f64) -> String {
    let text = format!("{number:.1}");
    if IS_VIETNAMESE.load(Relaxed) { text.replace('.', ",") } else { text }
}

fn said(is_vietnamese: bool, key: &str, values: &[&str]) -> String {
    match table(is_vietnamese).get(key) {
        Some(text) => filled(text, values),
        None => key.to_owned(),
    }
}

fn filled(text: &str, values: &[&str]) -> String {
    let mut all = String::new();
    let mut rest = text;
    while let Some((before, after)) = rest.split_once('{') {
        let Some((place, left)) = after.split_once('}') else { break };
        all.push_str(before);
        let mut parts = place.split('|');
        let value = parts.next().and_then(|number| number.parse::<usize>().ok()).and_then(|number| values.get(number)).copied().unwrap_or_default();
        all.push_str(match (parts.next(), parts.next()) {
            (Some(one), Some(many)) => {
                if value == "1" {
                    one
                } else {
                    many
                }
            }
            _ => value,
        });
        rest = left;
    }
    all + rest
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::collections::BTreeSet;
    use std::path::{Path, PathBuf};

    const PROMPTS: [&str; 2] =
        [include_str!("../../../apple/Strings/en.lproj/InfoPlist.strings"), include_str!("../../../apple/Strings/vi.lproj/InfoPlist.strings")];
    const SOURCES: [&str; 7] = ["apple", "crates/app/src", "crates/desk/src", "crates/link/src", "ios/Sources", "macos/Sources", "ubuntu/src"];

    fn keys(text: &'static str) -> Vec<&'static str> {
        text.lines().map(|line| line.split_once(" = ").unwrap_or_else(|| panic!("{line}")).0).collect()
    }

    fn places(text: &str) -> BTreeSet<&str> {
        text.split('{').skip(1).map(|part| part.split(['|', '}']).next().unwrap()).collect()
    }

    fn files(folder: &Path, found: &mut Vec<PathBuf>) {
        for entry in std::fs::read_dir(folder).unwrap() {
            let path = entry.unwrap().path();
            if path.is_dir() {
                files(&path, found);
            } else if path.extension().is_some_and(|kind| kind == "swift" || kind == "rs") {
                found.push(path);
            }
        }
    }

    fn sources() -> Vec<(PathBuf, String)> {
        let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../..");
        let mut found = Vec::new();
        for folder in SOURCES {
            files(&root.join(folder), &mut found);
        }
        assert!(found.len() > 40, "{}", found.len());
        found.into_iter().map(|path| (path.clone(), std::fs::read_to_string(path).unwrap().split("#[cfg(test)]").next().unwrap().to_owned())).collect()
    }

    fn is_vietnamese_letter(letter: char) -> bool {
        letter.is_alphabetic() && matches!(letter, '\u{c0}'..='\u{1b0}' | '\u{1ea0}'..='\u{1ef9}')
    }

    #[test]
    fn both_languages_have_the_same_keys_and_places() {
        assert_eq!(keys(ENGLISH), keys(VIETNAMESE));
        assert_eq!(keys(ENGLISH).iter().collect::<BTreeSet<_>>().len(), keys(ENGLISH).len());
        let (english, vietnamese) = (table_of(ENGLISH), table_of(VIETNAMESE));
        for (key, text) in &english {
            assert_eq!(places(text), places(vietnamese[key]), "{key}");
            assert!(!text.trim().is_empty() && !vietnamese[key].trim().is_empty(), "{key}");
            assert!(!text.contains("**") && !vietnamese[key].contains("**"), "{key}");
            assert!(*key == "language.vi" || !text.chars().any(is_vietnamese_letter), "{key}");
        }
    }

    #[test]
    fn the_network_prompt_of_apple_is_in_both_languages() {
        let keys = PROMPTS.map(|text| text.lines().filter_map(|line| line.split_once(" = ")).map(|(key, _)| key).collect::<Vec<_>>());
        assert_eq!(keys[0], ["\"NSLocalNetworkUsageDescription\""]);
        assert_eq!(keys[0], keys[1]);
        assert!(!PROMPTS[0].chars().any(is_vietnamese_letter) && PROMPTS[1].chars().any(is_vietnamese_letter));
    }

    #[test]
    fn every_key_is_used_and_every_used_key_is_known() {
        let known: BTreeSet<&str> = keys(ENGLISH).into_iter().collect();
        let mut used = BTreeSet::new();
        for (path, text) in sources() {
            for literal in text.split('"') {
                if known.contains(literal) {
                    used.insert(literal.to_owned());
                }
            }
            for start in [" t(\"", "(t(\"", "&t(\"", "[t(\"", "!t(\"", "say(\"", "words(key: \""] {
                for call in text.split(start).skip(1) {
                    let key = call.split('"').next().unwrap();
                    assert!(known.contains(key), "{key} in {}", path.display());
                }
            }
        }
        let unused: Vec<_> = known.iter().filter(|key| !used.contains(**key)).collect();
        assert!(unused.is_empty(), "{unused:?}");
    }

    #[test]
    fn no_vietnamese_is_written_in_the_code_of_the_apps() {
        for (path, text) in sources() {
            for (number, line) in text.lines().enumerate() {
                assert!(!line.chars().any(is_vietnamese_letter), "{}:{}: {line}", path.display(), number + 1);
            }
        }
    }

    #[test]
    fn values_are_put_in_once_and_one_is_not_many() {
        assert_eq!(said(false, "control.there", &["{1} 100%"]), "Controlling {1} 100%");
        assert_eq!(said(true, "control.there", &["Mac"]), "Đang điều khiển Mac");
        assert!(said(false, "pair.secondsLeft", &["1"]).starts_with("1 second left."));
        assert!(said(false, "pair.secondsLeft", &["48"]).starts_with("48 seconds left."));
        assert_eq!(said(false, "no.such.key", &[]), "no.such.key");
    }

    #[test]
    fn only_vietnamese_systems_get_vietnamese() {
        for (tag, is_wanted) in
            [("vi", true), ("vi-VN", true), ("vi_VN.UTF-8", true), ("VI", true), ("en-VN", false), ("vie", false), ("fr", false), ("C", false), ("", false)]
        {
            assert_eq!(is_vietnamese(tag), is_wanted, "{tag}");
        }
    }
}
