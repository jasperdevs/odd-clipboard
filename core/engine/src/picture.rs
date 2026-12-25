//! Pictures on their way from the clipboard to the disk and back.

use crate::{dib, png};
use odd_border::{Answer, Ask, Call, Result};

/// Larger than this is not a picture anyone copied, but a broken file that says so.
const MOST_PIXELS: u64 = 268_435_456;

pub fn is_possible(width: i64, height: i64) -> bool {
    (1..=65535).contains(&width) && (1..=65535).contains(&height) && (width * height) as u64 <= MOST_PIXELS
}

/// Something that has rows of pixels: blue, green, red, alpha, from the top.
pub trait Rows: Sync {
    fn size(&self) -> (usize, usize);
    /// Whether nothing is see-through.
    fn is_opaque(&self) -> bool;
    fn row(&self, y: usize, to: &mut [u8]);
}

/// Pixels in memory.
pub struct Picture {
    pub width: usize,
    pub height: usize,
    pub pixels: Vec<u8>,
}

impl Rows for Picture {
    fn size(&self) -> (usize, usize) {
        (self.width, self.height)
    }
    fn is_opaque(&self) -> bool {
        self.pixels.chunks_exact(4).all(|pixel| pixel[3] == 255)
    }
    fn row(&self, y: usize, to: &mut [u8]) {
        let length = self.width * 4;
        to.copy_from_slice(&self.pixels[y * length..][..length]);
    }
}

/// Makes a smaller one that fits in a box, each pixel the average of the ones it stands for. It takes the rows one after
/// the other, so the large one is never in memory for this.
pub struct Shrink {
    height: usize,
    from_height: usize,
    /// Which columns become one.
    columns: Vec<(usize, usize)>,
    totals: Vec<[u64; 4]>,
    /// The row that is being made, and how many rows it has so far.
    y: usize,
    rows: usize,
    pixels: Vec<u8>,
}

impl Shrink {
    /// None when it fits already.
    pub fn new((from_width, from_height): (usize, usize), most_width: usize, most_height: usize) -> Option<Self> {
        let scale = (most_width as f64 / from_width as f64).min(most_height as f64 / from_height as f64);
        if scale >= 1.0 {
            return None;
        }
        let size = |length: usize| ((length as f64 * scale).round_ties_even() as usize).max(1);
        let (width, height) = (size(from_width), size(from_height));
        let columns = (0..width).map(|x| (x * from_width / width, (x + 1) * from_width / width)).collect();
        let (totals, pixels) = (vec![[0; 4]; width], Vec::with_capacity(width * height * 4));
        Some(Self { height, from_height, columns, totals, y: 0, rows: 0, pixels })
    }

    pub fn row(&mut self, row: &[u8]) {
        for (total, &(left, right)) in self.totals.iter_mut().zip(&self.columns) {
            // A row has at most 65535 pixels of 255 * 255, which is less than 2^32.
            let mut sum = [0u32; 4];
            for pixel in row[left * 4..right * 4].chunks_exact(4) {
                let alpha = u32::from(pixel[3]);
                sum[0] += u32::from(pixel[0]) * alpha;
                sum[1] += u32::from(pixel[1]) * alpha;
                sum[2] += u32::from(pixel[2]) * alpha;
                sum[3] += alpha;
            }
            for (total, sum) in total.iter_mut().zip(sum) {
                *total += u64::from(sum);
            }
        }
        self.rows += 1;
        let (top, bottom) = (self.y * self.from_height / self.height, (self.y + 1) * self.from_height / self.height);
        if self.rows == bottom - top {
            self.finish_row();
        }
    }

    fn finish_row(&mut self) {
        for (total, (left, right)) in self.totals.iter_mut().zip(&self.columns) {
            let color = |color: usize| total[color].checked_div(total[3]).unwrap_or(0) as u8;
            let alpha = (total[3] / (self.rows * (right - left)) as u64) as u8;
            self.pixels.extend([color(0), color(1), color(2), alpha]);
            *total = [0; 4];
        }
        (self.y, self.rows) = (self.y + 1, 0);
    }

    pub fn end(self) -> Picture {
        Picture { width: self.columns.len(), height: self.height, pixels: self.pixels }
    }
}

/// The bitmap that Windows gives, as a PNG with its thumbnail. Both are empty when it can't be read.
pub fn bitmap_to_png(ask: &mut Ask, call: &Call) -> Result<Answer> {
    let bitmap = ask.bytes()?;
    let (most_width, most_height) = (ask.number()? as usize, ask.number()? as usize);
    call.check()?;
    let Some(picture) = dib::read(bitmap) else { return Ok(Answer::new().bytes(&[]).bytes(&[])) };
    let threads = std::thread::available_parallelism().map_or(1, usize::from).clamp(1, 4);
    let (file, small) = std::thread::scope(|scope| {
        let small = scope.spawn(|| {
            let mut small = Shrink::new(picture.size(), most_width, most_height)?;
            let mut row = vec![0; picture.size().0 * 4];
            for y in 0..picture.size().1 {
                picture.row(y, &mut row);
                small.row(&row);
            }
            Some(png::write(&small.end(), 1))
        });
        (png::write(&picture, threads), odd_border::join(small))
    });
    Ok(Answer::new().bytes(&file).bytes(small.as_ref().unwrap_or(&file)))
}

/// A small PNG of a PNG. Empty when it can't be read.
pub fn picture_shrink(ask: &mut Ask, call: &Call) -> Result<Answer> {
    let file = ask.bytes()?;
    let (most_width, most_height) = (ask.number()? as usize, ask.number()? as usize);
    call.check()?;
    let small = png::Reader::new(file).map(|reader| match Shrink::new(reader.size, most_width, most_height) {
        Some(mut small) => {
            reader.each_row(|_, row| small.row(row));
            png::write(&small.end(), 1)
        }
        None => png::write(&reader.picture(), 1),
    });
    Ok(Answer::new().bytes(&small.unwrap_or_default()))
}

/// A PNG as the bitmap that Windows gives to other programs. Empty when it can't be read.
pub fn picture_to_bitmap(ask: &mut Ask, call: &Call) -> Result<Answer> {
    let file = ask.bytes()?;
    call.check()?;
    let bitmap = png::Reader::new(file).and_then(|reader| {
        let mut bitmap = dib::empty(reader.size)?;
        let length = reader.size.0 * 4;
        reader.each_row(|y, row| {
            let end = bitmap.len() - y * length;
            bitmap[end - length..end].copy_from_slice(row);
        });
        Some(bitmap)
    });
    Ok(Answer::new().bytes(&bitmap.unwrap_or_default()))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn shrink(picture: &dyn Rows, most_width: usize, most_height: usize) -> Option<Picture> {
        let (width, height) = picture.size();
        let mut small = Shrink::new((width, height), most_width, most_height)?;
        let mut row = vec![0; width * 4];
        for y in 0..height {
            picture.row(y, &mut row);
            small.row(&row);
        }
        Some(small.end())
    }

    fn to_bitmap(picture: &Picture) -> Vec<u8> {
        let mut bitmap = dib::empty((picture.width, picture.height)).unwrap();
        let start = bitmap.len() - picture.pixels.len();
        for (row, to) in
            picture.pixels.chunks(picture.width * 4).rev().zip(bitmap[start..].chunks_mut(picture.width * 4))
        {
            to.copy_from_slice(row);
        }
        bitmap
    }

    fn sample(width: usize, height: usize, alpha: bool) -> Picture {
        let pixels = (0..width * height)
            .flat_map(|i| [i as u8, (i / width) as u8, (i * 7 % 251) as u8, if alpha { (i % 256) as u8 } else { 255 }])
            .collect();
        Picture { width, height, pixels }
    }

    #[test]
    fn a_picture_comes_back_as_it_was() {
        for (width, height) in [(1, 1), (3, 700), (1300, 900)] {
            for alpha in [false, true] {
                let picture = sample(width, height, alpha);
                for threads in [1, 4] {
                    let back = png::Reader::new(&png::write(&picture, threads)).unwrap().picture();
                    assert_eq!((back.width, back.height), (width, height));
                    assert!(back.pixels == picture.pixels, "{width} x {height}, {threads} threads");
                }
                let bitmap = to_bitmap(&picture);
                let back = dib::read(&bitmap).unwrap();
                let mut row = vec![0; width * 4];
                for y in 0..height {
                    back.row(y, &mut row);
                    // One without any alpha means that nobody thought of it.
                    if alpha && (width, height) != (1, 1) {
                        assert!(row == picture.pixels[y * width * 4..][..width * 4]);
                    }
                }
            }
        }
    }

    #[test]
    fn small_ones_are_averages() {
        let mut picture = sample(4, 2, false);
        picture.pixels = [[0, 0, 0, 255], [100, 50, 10, 255], [9, 9, 9, 0], [8, 8, 8, 0]].concat().repeat(2);
        let small = shrink(&picture, 2, 2).unwrap();
        assert_eq!((small.width, small.height, small.pixels), (2, 1, vec![50, 25, 5, 255, 0, 0, 0, 0]));
        assert!(shrink(&picture, 4, 2).is_none());
    }

    #[test]
    fn broken_files_are_no_pictures() {
        let bitmap = to_bitmap(&sample(5, 5, true));
        let file = png::write(&sample(50, 50, true), 1);
        for length in 0..bitmap.len() {
            if let Some(half) = dib::read(&bitmap[..length]) {
                shrink(&half, 2, 2);
            }
        }
        for length in 0..file.len() {
            png::Reader::new(&file[..length]).map(png::Reader::picture);
        }
        for i in 0..file.len() {
            let mut wrong = file.clone();
            wrong[i] ^= 0x55;
            png::Reader::new(&wrong).map(png::Reader::picture);
        }
        for i in 0..124 {
            for bits in [0x55, 0xFF, 0x80] {
                let mut wrong = bitmap.clone();
                wrong[i] ^= bits;
                if let Some(picture) = dib::read(&wrong) {
                    shrink(&picture, 2, 2);
                }
            }
        }
    }
}
