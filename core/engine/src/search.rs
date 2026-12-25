//! Finds copies by what was typed. Every typed word has to be there, in any order. A word may have a typo: one from
//! four letters, two from eight, also while its end is still missing. Numbers have to be right. That is OddSnap's rule.

use crate::fold::{fold, in_word, is_digit};
use memchr::memmem::Finder;
use odd_border::{Answer, Ask, Call, Result, Shelf};
use std::collections::{HashMap, HashSet};
use std::hash::{BuildHasherDefault, Hasher};
use std::sync::{PoisonError, RwLock};

/// More words than this in one copy are not compared letter by letter. They are still found when typed right.
const MOST_WORDS: usize = 400;

/// What search needs of one copy, worked out once.
struct Copy {
    /// Its title, its text, and then the words in its picture, its app, and its group. A line end after each keeps them
    /// apart, because nobody can type one.
    all: Box<str>,
    text: u32,
    extra: u32,
    words: Box<[Word]>,
}

/// A place in `all`, with which letters are there as bits. Most words are ruled out by those.
struct Word {
    letters: u64,
    start: u32,
    /// In bytes, and in letters.
    length: u8,
    count: u8,
}

impl Copy {
    fn new(title: &str, text: &str, extra: &str) -> Self {
        let mut all = fold(title) + "\n";
        let text_start = all.len();
        all += &fold(text);
        all.push('\n');
        let extra_start = all.len();
        all += &fold(extra);
        let mut words = Vec::new();
        let mut seen =
            HashSet::with_capacity_and_hasher(all.len().min(3000) / 6, BuildHasherDefault::<Quick>::default());
        for word in all.split(|letter| !in_word(letter)) {
            let count = if word.is_ascii() { word.len() } else { word.chars().count() };
            if !(3..=40).contains(&count) || !seen.insert(word) {
                continue;
            }
            // 40 letters have at most 120 bytes, and C# gives at most a few million letters.
            let start = word.as_ptr() as usize - all.as_ptr() as usize;
            words.push(Word {
                letters: letters(word),
                start: start as u32,
                length: word.len() as u8,
                count: count as u8,
            });
            if words.len() == MOST_WORDS {
                break;
            }
        }
        let words = words.into();
        Self { all: all.into(), text: text_start as u32, extra: extra_start as u32, words }
    }

    fn word(&self, word: &Word) -> &str {
        let start = word.start as usize;
        &self.all[start..start + usize::from(word.length)]
    }
}

/// Only for words of one copy, so it has to be quick, and nobody gains from words that make it slow: there are at most
/// a few hundred.
#[derive(Default)]
struct Quick(u64);

impl Hasher for Quick {
    fn write(&mut self, bytes: &[u8]) {
        for piece in bytes.chunks(8) {
            let mut eight = [0; 8];
            eight[..piece.len()].copy_from_slice(piece);
            self.0 = (self.0.rotate_left(5) ^ u64::from_le_bytes(eight)).wrapping_mul(0x517C_C1B7_2722_0A95);
        }
    }
    fn finish(&self) -> u64 {
        self.0
    }
}

/// One word that was typed.
struct Typed<'a> {
    finder: Finder<'a>,
    /// As UTF-16, like the texts were compared before.
    units: Vec<u16>,
    letters: u64,
    allowed: usize,
}

impl<'a> Typed<'a> {
    fn new(word: &'a str) -> Self {
        let units: Vec<u16> = word.encode_utf16().collect();
        Self { finder: Finder::new(word), letters: letters(word), allowed: allowed_typos(word, units.len()), units }
    }

    fn score(&self, copy: &Copy) -> i64 {
        if let Some(at) = self.finder.find(copy.all.as_bytes()) {
            let starts = copy.all[..at].chars().next_back().is_none_or(|letter| !in_word(letter));
            return match (at as u32, starts) {
                (at, true) if at < copy.text => 92,
                (at, false) if at < copy.text => 86,
                (at, _) if at == copy.text => 90,
                (at, true) if at < copy.extra => 84,
                (at, false) if at < copy.extra => 76,
                _ => 60,
            };
        }
        if self.allowed == 0 {
            return 0;
        }
        let mut best = self.allowed + 1;
        for word in &copy.words {
            // A letter of the typed word that the other one lacks is a typo already. Each step takes one away.
            let mut missing = self.letters & !word.letters;
            for _ in 0..self.allowed {
                missing &= missing.wrapping_sub(1);
            }
            if missing != 0 || usize::from(word.count) + self.allowed < self.units.len() {
                continue;
            }
            best = best.min(self.distance(copy.word(word)));
            if best <= 1 {
                break;
            }
        }
        match best {
            1 => 40,
            _ if best > self.allowed => 0,
            _ => 30,
        }
    }

    /// Letters added, left out, replaced, or swapped with their neighbor, until the start of the word where it fits
    /// best. Stops counting past what is allowed.
    fn distance(&self, word: &str) -> usize {
        // Words have at most 40 letters.
        let mut other = [0u16; 40];
        let mut count = 0;
        for unit in word.encode_utf16().take(self.units.len() + self.allowed) {
            other[count] = unit;
            count += 1;
        }
        let other = &other[..count];
        let (mut before, mut last, mut now) = ([0usize; 41], [0usize; 41], [0usize; 41]);
        for (j, value) in last.iter_mut().enumerate() {
            *value = j;
        }
        for (i, &letter) in self.units.iter().enumerate() {
            now[0] = i + 1;
            let mut best = i + 1;
            for (j, &against) in other.iter().enumerate() {
                let mut value = (now[j] + 1).min(last[j + 1] + 1).min(last[j] + usize::from(letter != against));
                if i > 0 && j > 0 && letter == other[j - 1] && self.units[i - 1] == against {
                    value = value.min(before[j - 1] + 1);
                }
                now[j + 1] = value;
                best = best.min(value);
            }
            if best > self.allowed {
                return self.allowed + 1;
            }
            (before, last, now) = (last, now, before);
        }
        last[..=count].iter().copied().min().unwrap_or(self.allowed + 1)
    }
}

fn allowed_typos(word: &str, length: usize) -> usize {
    match length {
        _ if word.chars().any(is_digit) => 0,
        0..4 => 0,
        4..8 => 1,
        _ => 2,
    }
}

fn letters(word: &str) -> u64 {
    word.encode_utf16().fold(0, |bits, unit| {
        bits | 1
            << match unit {
                0x61..=0x7A => unit - 0x61,
                0x30..=0x39 => 26 + unit - 0x30,
                _ => 36 + unit % 28,
            }
    })
}

/// Everything that is searched, by a number that C# gave it.
struct Index(RwLock<HashMap<i64, Copy, BuildHasherDefault<Quick>>>);
static INDEXES: Shelf<Index> = Shelf::new();

pub fn search_open(_: &mut Ask, _: &Call) -> Result<Answer> {
    Ok(Answer::new().number(INDEXES.put(Index(RwLock::default()))))
}

pub fn search_close(ask: &mut Ask, _: &Call) -> Result<Answer> {
    INDEXES.remove(ask.number()?);
    Ok(Answer::new())
}

/// Copies that were deleted or changed.
pub fn search_forget(ask: &mut Ask, _: &Call) -> Result<Answer> {
    let index = INDEXES.get(ask.number()?)?;
    let gone = ask.list(Ask::number)?;
    let mut copies = index.0.write().unwrap_or_else(PoisonError::into_inner);
    for number in gone {
        copies.remove(&number);
    }
    Ok(Answer::new())
}

/// Takes the copies that are new to it, and searches these. Gives the places in that list, best first, with a score.
/// Among equally good ones the first stays first.
pub fn search_find(ask: &mut Ask, call: &Call) -> Result<Answer> {
    let index = INDEXES.get(ask.number()?)?;
    let query = fold(ask.text()?);
    let new = ask.list(|ask| Ok((ask.number()?, ask.text()?, ask.text()?, ask.text()?)))?;
    let wanted = ask.list(Ask::number)?;
    if !new.is_empty() {
        let made = make(&new, call)?;
        index.0.write().unwrap_or_else(PoisonError::into_inner).extend(made);
    }

    let words: Vec<&str> = query.split_whitespace().collect();
    if words.is_empty() {
        return Ok(Answer::new().count(0));
    }
    let phrase = words.join(" ");
    let phrase = Finder::new(&phrase);
    let words: Vec<Typed> = words.iter().map(|word| Typed::new(word)).collect();
    let copies = index.0.read().unwrap_or_else(PoisonError::into_inner);
    let mut found = Vec::new();
    for (place, number) in wanted.iter().enumerate() {
        if place % 1024 == 0 {
            call.check()?;
        }
        let Some(copy) = copies.get(number) else { continue };
        let score = score(copy, &phrase, &words);
        if score > 0 {
            found.push((place as i64, score));
        }
    }
    found.sort_by_key(|&(_, score)| -score); // a stable one
    Ok(Answer::new().list(found.iter(), |to, (place, score)| to.number(*place).number(*score)))
}

fn score(copy: &Copy, phrase: &Finder, words: &[Typed]) -> i64 {
    if words.len() > 1
        && let Some(at) = phrase.find(copy.all.as_bytes())
        && at < copy.extra as usize
    {
        return if at < copy.text as usize { 100 } else { 95 };
    }
    let mut score = 100;
    for word in words {
        score = score.min(word.score(copy));
        if score == 0 {
            break;
        }
    }
    score
}

type New<'a> = (i64, &'a str, &'a str, &'a str);

/// With several threads when it is a lot, which it is once, when the window is used for the first time.
fn make(new: &[New], call: &Call) -> Result<Vec<(i64, Copy)>> {
    let one = |&(number, title, text, extra): &New| (number, Copy::new(title, text, extra));
    call.check()?;
    if new.len() < 500 {
        return Ok(new.iter().map(one).collect());
    }
    let threads = std::thread::available_parallelism().map_or(1, usize::from).clamp(1, 4);
    let made = std::thread::scope(|scope| {
        let parts: Vec<_> = new
            .chunks(new.len().div_ceil(threads))
            .map(|part| scope.spawn(move || part.iter().map(one).collect::<Vec<_>>()))
            .collect();
        parts.into_iter().flat_map(odd_border::join).collect()
    });
    call.check()?;
    Ok(made)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn found(query: &str, text: &str) -> i64 {
        let query = fold(query);
        let words: Vec<&str> = query.split_whitespace().collect();
        let phrase = words.join(" ");
        score(
            &Copy::new("", text, "Notes"),
            &Finder::new(&phrase),
            &words.iter().map(|w| Typed::new(w)).collect::<Vec<_>>(),
        )
    }

    #[test]
    fn forgives_typos_but_not_in_numbers() {
        assert_eq!(found("berlin meeting", "The Berlin meeting"), 95);
        assert_eq!(found("cofee", "Coffee at nine"), 40);
        assert_eq!(found("resumé", "My RÉSUMÉ"), 84);
        assert_eq!(found("notes", "Something"), 60);
        assert_eq!(found("gardn weekned", "weekend in the garden"), 40);
        assert_eq!(found("invoice 43", "invoice 42"), 0);
        assert_eq!(found("1234x", "1235x"), 0);
        assert_eq!(found("cat", "cut"), 0);
    }

    #[test]
    fn words_are_found_in_every_part() {
        let copy = Copy::new("Größe", "über den Fluss", "Straße");
        let words: Vec<_> = copy.words.iter().map(|word| copy.word(word)).collect();
        assert_eq!(words, ["große", "uber", "den", "fluss", "straße"]);
    }

    #[test]
    fn strange_text_is_searched_too() {
        let long = "x".repeat(300);
        for query in ["", " ", "😀😀😀😀😀", "ǆǆǆǆǆ", "\u{301}\u{301}", "a\u{0}b", &long] {
            found(query, "😀 Ǆ a\u{0}b \u{301}");
        }
    }
}
