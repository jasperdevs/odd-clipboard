//! The heavy work of OddClipboard. `Searcher` and `Pictures` in C# call it.
#![forbid(unsafe_code)]

mod dib;
mod fold;
mod picture;
mod png;
mod search;

use odd_border::engine;
use picture::{bitmap_to_png, picture_shrink, picture_to_bitmap};
use search::{search_close, search_find, search_forget, search_open};

engine! { search_open, search_find, search_forget, search_close, bitmap_to_png, picture_shrink, picture_to_bitmap }
