//! Reads and writes PNG.

use crate::picture::{Picture, Rows, is_possible};
use flate2::{Compress, Compression, FlushCompress, Status};
use png::{BitDepth, ColorType, DecodeOptions, Decoder, Limits, Transformations};
use simd_adler32::Adler32;
use std::io::Cursor;

/// A PNG whose rows can be read.
pub struct Reader<'a> {
    reader: png::Reader<Cursor<&'a [u8]>>,
    pub size: (usize, usize),
    color: ColorType,
}

impl<'a> Reader<'a> {
    /// None when it is not a PNG that can be read.
    pub fn new(file: &'a [u8]) -> Option<Self> {
        let mut options = DecodeOptions::default();
        options.set_ignore_checksums(true);
        options.set_ignore_text_chunk(true);
        options.set_ignore_iccp_chunk(true);
        let mut decoder = Decoder::new_with_options(Cursor::new(file), options);
        decoder.set_limits(Limits { bytes: 2 << 30 });
        decoder.set_transformations(Transformations::EXPAND | Transformations::STRIP_16);
        let (width, height) = decoder.read_header_info().ok()?.size();
        if !is_possible(width.into(), height.into()) {
            return None;
        }
        let reader = decoder.read_info().ok()?;
        let (color, depth) = reader.output_color_type();
        // EXPAND makes colors of a palette, so these are what is left.
        let known =
            matches!(color, ColorType::Rgb | ColorType::Rgba | ColorType::Grayscale | ColorType::GrayscaleAlpha);
        (known && depth == BitDepth::Eight).then_some(Self { reader, size: (width as usize, height as usize), color })
    }

    /// Gives every row from the top: blue, green, red, alpha. Half a file gives half a picture, as in browsers, and the
    /// rest is see-through.
    pub fn each_row(mut self, mut take: impl FnMut(usize, &[u8])) {
        let (width, height) = self.size;
        let stride = width * self.color.samples();
        let mut row = vec![0; width * 4];
        let whole = self.reader.info().interlaced.then(|| {
            let mut lines = vec![0; stride * height];
            let _ = self.reader.next_frame(&mut lines); // what is there
            lines
        });
        let mut line = vec![0; stride];
        let mut is_there = true;
        for y in 0..height {
            if let Some(lines) = &whole {
                convert(self.color, &lines[y * stride..][..stride], &mut row);
            } else if is_there && matches!(self.reader.read_row(&mut line), Ok(Some(_))) {
                convert(self.color, &line, &mut row);
            } else if is_there {
                is_there = false;
                row.fill(0);
            }
            take(y, &row);
        }
    }

    pub fn picture(self) -> Picture {
        let (width, height) = self.size;
        let mut pixels = Vec::with_capacity(width * height * 4);
        self.each_row(|_, row| pixels.extend_from_slice(row));
        Picture { width, height, pixels }
    }
}

fn convert(color: ColorType, line: &[u8], row: &mut [u8]) {
    let pairs = row.chunks_exact_mut(4);
    match color {
        ColorType::Rgb => pairs.zip(line.chunks_exact(3)).for_each(|(to, from)| {
            (to[0], to[1], to[2], to[3]) = (from[2], from[1], from[0], 255);
        }),
        ColorType::Rgba => pairs.zip(line.chunks_exact(4)).for_each(|(to, from)| {
            (to[0], to[1], to[2], to[3]) = (from[2], from[1], from[0], from[3]);
        }),
        ColorType::GrayscaleAlpha => pairs.zip(line.chunks_exact(2)).for_each(|(to, from)| {
            (to[0], to[1], to[2], to[3]) = (from[0], from[0], from[0], from[1]);
        }),
        _ => pairs.zip(line).for_each(|(to, &gray)| to.copy_from_slice(&[gray, gray, gray, 255])),
    }
}

/// The rows in several parts at once, each packed by a thread of its own. They fit together because each part ends at
/// a whole byte. A part doesn't know the ones before it, which costs next to nothing with parts this large.
pub fn write(picture: &dyn Rows, threads: usize) -> Vec<u8> {
    let (width, height) = picture.size();
    let channels = if picture.is_opaque() { 3 } else { 4 };
    let stride = width * channels + 1;
    let parts = threads.min(height * stride / (256 * 1024)).max(1);
    let part = height.div_ceil(parts);
    let packed: Vec<(Vec<u8>, u32, usize)> = std::thread::scope(|scope| {
        let others: Vec<_> = (part..height)
            .step_by(part)
            .map(|top| scope.spawn(move || pack(picture, channels, top, (top + part).min(height))))
            .collect();
        let first = pack(picture, channels, 0, part.min(height));
        std::iter::once(first).chain(others.into_iter().map(odd_border::join)).collect()
    });

    let mut file = Vec::with_capacity(packed.iter().map(|(bytes, ..)| bytes.len()).sum::<usize>() + 100);
    file.extend([0x89, b'P', b'N', b'G', 0x0D, 0x0A, 0x1A, 0x0A]);
    let mut header = [0; 13];
    header[..4].copy_from_slice(&(width as u32).to_be_bytes());
    header[4..8].copy_from_slice(&(height as u32).to_be_bytes());
    (header[8], header[9]) = (8, if channels == 3 { 2 } else { 6 });
    chunk(&mut file, b"IHDR", &[&header]);
    let mut check = 1;
    for (_, sum, length) in &packed {
        check = combine(check, *sum, *length);
    }
    let end = check.to_be_bytes();
    let mut pieces: Vec<&[u8]> = vec![&[0x78, 0x01]];
    pieces.extend(packed.iter().map(|(bytes, ..)| &bytes[..]));
    pieces.push(&end);
    chunk(&mut file, b"IDAT", &pieces);
    chunk(&mut file, b"IEND", &[]);
    file
}

fn chunk(file: &mut Vec<u8>, name: &[u8; 4], pieces: &[&[u8]]) {
    let length: usize = pieces.iter().map(|piece| piece.len()).sum();
    file.extend(u32::try_from(length).expect("a picture has at most a gigabyte").to_be_bytes());
    let mut check = crc32fast::Hasher::new();
    for piece in std::iter::once(&&name[..]).chain(pieces) {
        check.update(piece);
        file.extend_from_slice(piece);
    }
    file.extend(check.finalize().to_be_bytes());
}

/// These rows as deflate, with the checksum and the length of what is inside.
fn pack(picture: &dyn Rows, channels: usize, top: usize, bottom: usize) -> (Vec<u8>, u32, usize) {
    let (width, height) = picture.size();
    let mut pixels = vec![0; width * 4];
    let mut before = vec![0; width * channels];
    let mut row = before.clone();
    let mut load = |y: usize, to: &mut [u8]| {
        picture.row(y, &mut pixels);
        for (to, from) in to.chunks_exact_mut(channels).zip(pixels.chunks_exact(4)) {
            (to[0], to[1], to[2]) = (from[2], from[1], from[0]);
            if channels == 4 {
                to[3] = from[3];
            }
        }
    };
    if top > 0 {
        load(top - 1, &mut before);
    }
    let mut line = vec![0; width * channels + 1];
    line[0] = 2; // the difference to the row above, which suits both screenshots and photos
    let mut pack = Compress::new(Compression::new(1), false);
    let mut packed = Vec::with_capacity((bottom - top) * line.len() / 4 + 1024);
    let mut sum = Adler32::new();
    for y in top..bottom {
        load(y, &mut row);
        for ((to, now), before) in line[1..].iter_mut().zip(&row).zip(&before) {
            *to = now.wrapping_sub(*before);
        }
        std::mem::swap(&mut row, &mut before);
        sum.write(&line);
        feed(&mut pack, &line, &mut packed, FlushCompress::None);
    }
    feed(&mut pack, &[], &mut packed, if bottom == height { FlushCompress::Finish } else { FlushCompress::Sync });
    (packed, sum.finish(), (bottom - top) * line.len())
}

fn feed(pack: &mut Compress, mut from: &[u8], to: &mut Vec<u8>, flush: FlushCompress) {
    loop {
        if to.capacity() - to.len() < 1024 {
            to.reserve((to.len() / 2).max(64 * 1024));
        }
        let (before, room) = (pack.total_in(), to.capacity() - to.len());
        let filled = to.len();
        let status = pack.compress_vec(from, to, flush).expect("packing has no wrong input");
        from = &from[(pack.total_in() - before) as usize..];
        // When there was room left, all of it is out.
        if from.is_empty() && (status == Status::StreamEnd || to.len() - filled < room) {
            return;
        }
    }
}

const ADLER: u32 = 65521;

/// The checksum of two parts one after the other, from the ones of both and the length of the second.
fn combine(first: u32, second: u32, length: usize) -> u32 {
    let (a1, b1, a2, b2) = (first & 0xFFFF, first >> 16, second & 0xFFFF, second >> 16);
    let length = (length % ADLER as usize) as u32;
    let a = (a1 + a2 + ADLER - 1) % ADLER;
    let b = (u64::from(b1) + u64::from(b2) + u64::from(length) * u64::from(a1 + ADLER - 1)) % u64::from(ADLER);
    (b as u32) << 16 | a
}

#[cfg(test)]
mod tests {
    use super::*;
    use simd_adler32::adler32;

    #[test]
    fn checksums_fit_together() {
        let bytes: Vec<u8> = (0..20_000).map(|i| (i * 31 % 256) as u8).collect();
        for cut in [0, 1, 9_999, 20_000] {
            let (first, second) = bytes.split_at(cut);
            let both = combine(adler32(&first), adler32(&second), second.len());
            assert_eq!(both, adler32(&bytes.as_slice()));
        }
    }
}
