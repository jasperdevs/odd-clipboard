//! The way Windows passes pictures around: a BMP file without its first 14 bytes.

use crate::picture::{Rows, is_possible};
use std::sync::OnceLock;

pub struct Bitmap<'a> {
    width: usize,
    height: usize,
    depth: usize,
    /// One after the other, at least `stride` each.
    rows: &'a [u8],
    stride: usize,
    from_bottom: bool,
    palette: &'a [u8],
    /// Blue, green, red, alpha. Without them the bytes are in that order already.
    masks: Option<[Mask; 4]>,
    /// The fourth byte is officially unused, and most programs leave it at zero. That does not mean see-through.
    has_alpha: bool,
    opaque: OnceLock<bool>,
}

#[derive(Clone, Copy)]
struct Mask {
    bits: u32,
    shift: u32,
    most: u64,
}

impl Mask {
    fn new(bits: u32) -> Self {
        let shift = if bits == 0 { 0 } else { bits.trailing_zeros() };
        Self { bits, shift, most: u64::from(bits >> shift).max(1) }
    }
    fn of(self, value: u32) -> u8 {
        (u64::from((value & self.bits) >> self.shift) * 255 / self.most) as u8
    }
}

fn number(data: &[u8], at: usize) -> u32 {
    data.get(at..at + 4).map_or(0, |bytes| u32::from_le_bytes(bytes.try_into().expect("four bytes")))
}

/// None when it is broken, or packed in a way nobody uses anymore.
pub fn read(data: &[u8]) -> Option<Bitmap<'_>> {
    if data.len() < 40 {
        return None;
    }
    let length = data.len() as i64;
    let header = i64::from(number(data, 0) as i32);
    let (width, height) = (i64::from(number(data, 4) as i32), i64::from(number(data, 8) as i32));
    let (depth, packing, colors) = (number(data, 12) >> 16, number(data, 16), i64::from(number(data, 32)));
    let from_bottom = height > 0;
    let height = height.abs();
    if !(40..=length).contains(&header)
        || !is_possible(width, height)
        || !matches!(packing, 0 | 3 | 6)
        || !matches!(depth, 1 | 4 | 8 | 16 | 24 | 32)
    {
        return None;
    }

    let stride = (width * i64::from(depth) + 31) / 32 * 4;
    let mut at = header;
    let mut masks = [0; 4];
    if packing != 0 && matches!(depth, 16 | 32) {
        // Newer headers have the masks inside. The oldest one is followed by them.
        if length < 40 + 12 {
            return None;
        }
        masks = [number(data, 48), number(data, 44), number(data, 40), 0];
        if (header >= 56 || packing == 6) && length >= 56 {
            masks[3] = number(data, 52);
        }
        if header == 40 {
            at += if packing == 6 { 16 } else { 12 };
        // Windows makes the newest kind from others by itself, and then puts the masks after the header once more.
        } else if at + 12 + stride * height <= length && data[header as usize..][..12] == data[40..52] {
            at += 12;
        }
    } else if depth == 16 {
        masks = [0x001F, 0x03E0, 0x7C00, 0];
    }

    let mut palette: &[u8] = &[];
    if depth <= 8 {
        let count = if colors == 0 { 1 << depth } else { colors.min(256) };
        palette = data.get(at as usize..(at + count * 4) as usize)?;
        at += count * 4;
    } else {
        at += colors.min(256) * 4;
    }
    if at + stride * height > length {
        // Some programs count the masks twice or not at all.
        at = length - stride * height;
        if at < header {
            return None;
        }
    }

    let rows = &data[at as usize..][..(stride * height) as usize];
    let plain = depth == 32 && (packing == 0 || masks[..3] == [0xFF, 0xFF00, 0xFF_0000]);
    let mut bitmap = Bitmap {
        width: width as usize,
        height: height as usize,
        depth: depth as usize,
        rows,
        stride: stride as usize,
        from_bottom,
        palette,
        masks: (matches!(depth, 16 | 32) && !plain).then(|| masks.map(Mask::new)),
        has_alpha: false,
        opaque: OnceLock::new(),
    };
    bitmap.has_alpha = match bitmap.masks {
        Some([.., alpha]) if depth == 32 => {
            alpha.bits != 0 && rows.chunks_exact(4).any(|pixel| alpha.of(number(pixel, 0)) != 0)
        }
        Some([.., alpha]) => alpha.bits != 0,
        None => depth == 32 && rows.chunks_exact(4).any(|pixel| pixel[3] != 0),
    };
    Some(bitmap)
}

impl Rows for Bitmap<'_> {
    fn size(&self) -> (usize, usize) {
        (self.width, self.height)
    }

    fn is_opaque(&self) -> bool {
        *self.opaque.get_or_init(|| match self.masks {
            // Colors that are not in the palette are see-through nowhere, they are black.
            _ if !self.has_alpha => true,
            Some([.., alpha]) => (0..self.height).all(|y| {
                let row = &self.rows[y * self.stride..][..self.width * self.depth / 8];
                if self.depth == 16 {
                    row.chunks_exact(2)
                        .all(|pixel| alpha.of(u32::from(u16::from_le_bytes([pixel[0], pixel[1]]))) == 255)
                } else {
                    row.chunks_exact(4).all(|pixel| alpha.of(number(pixel, 0)) == 255)
                }
            }),
            None => self.rows.chunks_exact(4).all(|pixel| pixel[3] == 255),
        })
    }

    fn row(&self, y: usize, to: &mut [u8]) {
        let y = if self.from_bottom { self.height - 1 - y } else { y };
        let row = &self.rows[y * self.stride..][..self.stride];
        let to = to.chunks_exact_mut(4);
        match (self.depth, self.masks) {
            (32, None) => {
                for (to, from) in to.zip(row.chunks_exact(4)) {
                    to.copy_from_slice(from);
                    to[3] = if self.has_alpha { from[3] } else { 255 };
                }
            }
            (24, _) => {
                for (to, from) in to.zip(row.chunks_exact(3)) {
                    to[..3].copy_from_slice(from);
                    to[3] = 255;
                }
            }
            (depth, Some([blue, green, red, alpha])) => {
                for (to, from) in to.zip(row.chunks_exact(depth / 8)) {
                    let value = from.iter().rev().fold(0, |value, &byte| value << 8 | u32::from(byte));
                    let alpha = if self.has_alpha { alpha.of(value) } else { 255 };
                    to.copy_from_slice(&[blue.of(value), green.of(value), red.of(value), alpha]);
                }
            }
            (depth, None) => {
                for (x, to) in to.enumerate() {
                    let index = usize::from(row[x * depth / 8] >> (8 - depth - x * depth % 8)) & ((1 << depth) - 1);
                    to.copy_from_slice(&[0, 0, 0, 255]);
                    if let Some(color) = self.palette.get(index * 4..index * 4 + 3) {
                        to[..3].copy_from_slice(color);
                    }
                }
            }
        }
    }
}

/// With the newest header, which says where the see-through part is. Windows makes the older ones of it. The rows follow
/// from the last to the first, and are see-through until they are written.
/// None when there isn't enough memory.
pub fn empty((width, height): (usize, usize)) -> Option<Vec<u8>> {
    const HEADER: usize = 124;
    let size = width * height * 4;
    let mut data = Vec::new();
    data.try_reserve_exact(HEADER + size).ok()?;
    data.resize(HEADER + size, 0);
    let mut set = |at: usize, value: u32| data[at..at + 4].copy_from_slice(&value.to_le_bytes());
    set(0, HEADER as u32);
    set(4, width as u32);
    set(8, height as u32);
    set(12, 32 << 16 | 1);
    set(16, 3);
    set(20, size as u32);
    for (at, mask) in [(40, 0x00FF_0000), (44, 0x0000_FF00), (48, 0x0000_00FF), (52, 0xFF00_0000)] {
        set(at, mask);
    }
    set(56, 0x7352_4742); // sRGB
    set(108, 4);
    Some(data)
}
