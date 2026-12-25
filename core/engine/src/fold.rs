//! Text as it is compared: lowercase and without accents, so that "resume" finds "Résumé".

use unicode_normalization::UnicodeNormalization;
use unicode_properties::{GeneralCategory, GeneralCategoryGroup, UnicodeGeneralCategory};

pub fn fold(text: &str) -> String {
    if text.is_ascii() {
        return text.to_ascii_lowercase();
    }
    let mut folded = String::with_capacity(text.len());
    for letter in text.nfd() {
        if letter.is_ascii() {
            folded.push(letter.to_ascii_lowercase());
        } else if letter > '\u{FFFF}' {
            folded.push(letter); // old scripts and emoji, which are typed as they are
        } else if letter.general_category() != GeneralCategory::NonspacingMark {
            // The only letter that would become two was taken apart above.
            folded.extend(letter.to_lowercase().next());
        }
    }
    folded
}

pub fn is_digit(letter: char) -> bool {
    letter.is_ascii_digit()
        || (!letter.is_ascii() && letter <= '\u{FFFF}' && letter.general_category() == GeneralCategory::DecimalNumber)
}

/// Letters and digits make words. Everything else is between them.
pub fn in_word(letter: char) -> bool {
    if letter.is_ascii() {
        return letter.is_ascii_alphanumeric();
    }
    letter <= '\u{FFFF}' && (letter.general_category_group() == GeneralCategoryGroup::Letter || is_digit(letter))
}
