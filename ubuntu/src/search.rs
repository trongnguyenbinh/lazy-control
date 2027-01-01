fn plain(text: &str) -> String {
    text.chars()
        .flat_map(char::to_lowercase)
        .filter(|letter| !matches!(letter, '\u{300}'..='\u{36f}'))
        .map(|letter| match letter {
            '\u{e0}'..='\u{e5}' | '\u{103}' | '\u{1ea1}'..='\u{1eb7}' => 'a',
            '\u{e7}' => 'c',
            '\u{111}' => 'd',
            '\u{e8}'..='\u{eb}' | '\u{1eb9}'..='\u{1ec7}' => 'e',
            '\u{ec}'..='\u{ef}' | '\u{129}' | '\u{1ec9}'..='\u{1ecb}' => 'i',
            '\u{f1}' => 'n',
            '\u{f2}'..='\u{f6}' | '\u{1a1}' | '\u{1ecd}'..='\u{1ee3}' => 'o',
            '\u{f9}'..='\u{fc}' | '\u{169}' | '\u{1b0}' | '\u{1ee5}'..='\u{1ef1}' => 'u',
            '\u{fd}' | '\u{ff}' | '\u{1ef3}'..='\u{1ef9}' => 'y',
            other => other,
        })
        .collect()
}

pub fn matches(text: &str, typed: &str) -> bool {
    let text = plain(text);
    plain(typed).split_whitespace().all(|word| text.contains(word))
}

pub fn step(at: usize, by: isize, count: usize) -> usize {
    (at as isize + by).rem_euclid(count.max(1) as isize) as usize
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn case_and_accents_do_not_matter() {
        for (text, typed) in [
            ("Thiết bị", "thiet bi"),
            ("Điều khiển", "dieu"),
            ("Dieu khien", "Điều"),
            ("Cài đặt", "CAI DAT"),
            ("Quyền", "quye\u{302}\u{300}n"),
            ("Trở về máy này", "tro ve may nay"),
            ("Ngắt kết nối", "NGAT noi"),
            ("Ngôn ngữ", "ngu"),
        ] {
            assert!(matches(text, typed), "{text} {typed}");
        }
        assert_eq!(
            plain("ạảãàáâậầấẩẫăắằặẳẵ ẹẻẽèéêệềếểễ ịỉĩìí ọỏõòóôộồốổỗơợờớởỡ ụủũùúưựừứửữ ỵỷỹỳý đ"),
            format!("{} {} iiiii {} {} yyyyy d", "a".repeat(17), "e".repeat(11), "o".repeat(17), "u".repeat(11))
        );
    }

    #[test]
    fn every_typed_word_has_to_match() {
        assert!(matches("Add a device", "dev add"));
        assert!(!matches("Add a device", "add phone"));
        assert!(matches("Home", "  "));
    }

    #[test]
    fn the_arrows_go_round() {
        assert_eq!([step(0, -1, 3), step(2, 1, 3), step(0, 1, 3), step(0, 1, 0)], [2, 0, 1, 0]);
    }
}
