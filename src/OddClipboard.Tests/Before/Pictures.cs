using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;

// How pictures were read, written and made small before that moved to Rust. The tests compare both, and the speed program
// measures both. The app does not have this.
namespace OddClipboard.Tests;

/// <summary>Pixels in memory: blue, green, red, alpha, from the top left, without gaps between the rows.</summary>
public sealed record Picture(int Width, int Height, byte[] Pixels)
{
    /// <summary>Larger than this is not a picture anyone copied, but a broken file that says so.</summary>
    internal const long MostPixels = 268_435_456;

    internal static bool IsPossible(long width, long height) => width > 0 && height > 0 && width <= 65535 && height <= 65535 && width * height <= MostPixels;

    /// <summary>A smaller copy that fits in this box, each pixel the average of the ones it stands for.</summary>
    public Picture Shrink(int maxWidth, int maxHeight)
    {
        double scale = Math.Min(1, Math.Min(maxWidth / (double)Width, maxHeight / (double)Height));
        if (scale >= 1)
            return this;
        int width = Math.Max(1, (int)Math.Round(Width * scale)), height = Math.Max(1, (int)Math.Round(Height * scale));
        var result = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int top = (int)((long)y * Height / height), bottom = Math.Max(top + 1, (int)((long)(y + 1) * Height / height));
            for (int x = 0; x < width; x++)
            {
                int left = (int)((long)x * Width / width), right = Math.Max(left + 1, (int)((long)(x + 1) * Width / width));
                long b = 0, g = 0, r = 0, a = 0;
                for (int fromY = top; fromY < bottom; fromY++)
                {
                    int at = (fromY * Width + left) * 4;
                    for (int fromX = left; fromX < right; fromX++, at += 4)
                    {
                        int alpha = Pixels[at + 3];
                        b += Pixels[at] * alpha;
                        g += Pixels[at + 1] * alpha;
                        r += Pixels[at + 2] * alpha;
                        a += alpha;
                    }
                }

                int to = (y * width + x) * 4;
                if (a > 0)
                {
                    result[to] = (byte)(b / a);
                    result[to + 1] = (byte)(g / a);
                    result[to + 2] = (byte)(r / a);
                }

                result[to + 3] = (byte)(a / ((bottom - top) * (right - left)));
            }
        }

        return new Picture(width, height, result);
    }
}

/// <summary>Reads and writes PNG, so that the engine needs no picture library.</summary>
public static class Png
{
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool TryReadSize(ReadOnlySpan<byte> file, out int width, out int height)
    {
        width = height = 0;
        if (file.Length < 33 || !file[..8].SequenceEqual(Signature) || !file.Slice(12, 4).SequenceEqual("IHDR"u8))
            return false;
        width = BinaryPrimitives.ReadInt32BigEndian(file[16..]);
        height = BinaryPrimitives.ReadInt32BigEndian(file[20..]);
        return Picture.IsPossible(width, height);
    }

    public static byte[] Write(Picture picture)
    {
        var (width, height, pixels) = picture;
        bool opaque = true;
        for (int i = 3; i < pixels.Length && opaque; i += 4)
            opaque = pixels[i] == 255;
        int size = opaque ? 3 : 4, stride = width * size;
        using var output = new MemoryStream();
        output.Write(Signature);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;
        header[9] = (byte)(opaque ? 2 : 6);
        header[10..].Clear();
        WriteChunk(output, "IHDR"u8, header);
        using (var packed = new MemoryStream())
        {
            using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true))
            {
                byte[] before = new byte[stride], row = new byte[stride], line = new byte[stride + 1];
                line[0] = 2; // the difference to the row above, which suits both screenshots and photos
                for (int y = 0; y < height; y++)
                {
                    int from = y * width * 4;
                    for (int to = 0; to < stride; to += size, from += 4)
                    {
                        row[to] = pixels[from + 2];
                        row[to + 1] = pixels[from + 1];
                        row[to + 2] = pixels[from];
                        if (!opaque)
                            row[to + 3] = pixels[from + 3];
                    }

                    for (int i = 0; i < stride; i++)
                        line[i + 1] = (byte)(row[i] - before[i]);
                    zip.Write(line);
                    (before, row) = (row, before);
                }
            }

            WriteChunk(output, "IDAT"u8, packed.GetBuffer().AsSpan(0, (int)packed.Length));
        }

        WriteChunk(output, "IEND"u8, default);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> name, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        output.Write(name);
        output.Write(data);
        var check = new Crc32();
        check.Append(name);
        check.Append(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, check.GetCurrentHashAsUInt32());
        output.Write(number);
    }

    /// <summary>Null when it is not a PNG that can be read.</summary>
    public static Picture? Read(ReadOnlySpan<byte> file)
    {
        if (!TryReadSize(file, out int width, out int height))
            return null;
        int depth = file[24], type = file[25];
        bool interlaced = file[28] == 1;
        int channels = type switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        if (channels == 0 || depth is not (1 or 2 or 4 or 8 or 16) || (channels > 1 && depth < 8))
            return null;
        byte[] palette = [], clear = [];
        using var packed = new MemoryStream();
        for (int at = 8; at + 12 <= file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            if (length < 0 || length > file.Length - at - 12)
                break;
            var name = file.Slice(at + 4, 4);
            var data = file.Slice(at + 8, length);
            if (name.SequenceEqual("PLTE"u8))
                palette = data.ToArray();
            else if (name.SequenceEqual("tRNS"u8))
                clear = data.ToArray();
            else if (name.SequenceEqual("IDAT"u8))
                packed.Write(data);
            else if (name.SequenceEqual("IEND"u8))
                break;
            at += length + 12;
        }

        packed.Position = 0;
        var pixels = new byte[(long)width * height * 4];
        try
        {
            using var zip = new ZLibStream(packed, CompressionMode.Decompress);
            if (!interlaced)
                ReadPass(zip, pixels, width, width, height, 0, 0, 1, 1);
            else
                foreach (var (x, y, dx, dy) in (ReadOnlySpan<(int, int, int, int)>)[(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)])
                    ReadPass(zip, pixels, width, (width - x + dx - 1) / dx, (height - y + dy - 1) / dy, x, y, dx, dy);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            // What was there is shown, as browsers do with half a picture.
        }

        return new Picture(width, height, pixels);

        void ReadPass(Stream source, byte[] target, int fullWidth, int columns, int rows, int startX, int startY, int stepX, int stepY)
        {
            if (columns <= 0 || rows <= 0)
                return;
            int bits = channels * depth, unit = Math.Max(1, bits / 8), stride = (int)(((long)columns * bits + 7) / 8);
            byte[] before = new byte[stride], row = new byte[stride];
            for (int y = 0; y < rows; y++)
            {
                int filter = source.ReadByte();
                if (filter < 0)
                    throw new EndOfStreamException();
                source.ReadExactly(row);
                for (int i = 0; i < stride; i++)
                {
                    int left = i >= unit ? row[i - unit] : 0, up = before[i], corner = i >= unit ? before[i - unit] : 0;
                    row[i] += filter switch
                    {
                        1 => (byte)left,
                        2 => (byte)up,
                        3 => (byte)((left + up) / 2),
                        4 => (byte)Paeth(left, up, corner),
                        _ => 0
                    };
                }

                for (int x = 0; x < columns; x++)
                {
                    int to = ((startY + y * stepY) * fullWidth + startX + x * stepX) * 4;
                    int Sample(int channel) => depth switch
                    {
                        8 => row[x * channels + channel],
                        16 => row[(x * channels + channel) * 2],
                        _ => row[x * depth / 8] >> (8 - depth - x * depth % 8) & ((1 << depth) - 1)
                    };
                    byte r, g, b, a = 255;
                    if (type == 3)
                    {
                        int index = Sample(0);
                        if (index * 3 + 2 >= palette.Length)
                            continue;
                        (r, g, b) = (palette[index * 3], palette[index * 3 + 1], palette[index * 3 + 2]);
                        if (index < clear.Length)
                            a = clear[index];
                    }
                    else if (channels <= 2)
                    {
                        int gray = Sample(0);
                        r = g = b = (byte)(depth < 8 ? gray * 255 / ((1 << depth) - 1) : gray);
                        if (channels == 2)
                            a = (byte)Sample(1);
                        else if (clear.Length >= 2 && Raw(0) == BinaryPrimitives.ReadUInt16BigEndian(clear))
                            a = 0;
                    }
                    else
                    {
                        (r, g, b) = ((byte)Sample(0), (byte)Sample(1), (byte)Sample(2));
                        if (channels == 4)
                            a = (byte)Sample(3);
                        else if (clear.Length >= 6 && Raw(0) == BinaryPrimitives.ReadUInt16BigEndian(clear) && Raw(1) == BinaryPrimitives.ReadUInt16BigEndian(clear.AsSpan(2)) && Raw(2) == BinaryPrimitives.ReadUInt16BigEndian(clear.AsSpan(4)))
                            a = 0;
                    }

                    (target[to], target[to + 1], target[to + 2], target[to + 3]) = (b, g, r, a);
                    // The color that is see-through is given in the full depth.
                    int Raw(int channel) => depth == 16 ? BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan((x * channels + channel) * 2)) : Sample(channel);
                }

                (before, row) = (row, before);
            }
        }
    }

    private static int Paeth(int left, int up, int corner)
    {
        int guess = left + up - corner, a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - corner);
        return a <= b && a <= c ? left : b <= c ? up : corner;
    }
}

/// <summary>The way Windows passes pictures around: a BMP file without its first 14 bytes.</summary>
public static class Dib
{
    /// <summary>Null when it is broken, or packed in a way nobody uses anymore.</summary>
    public static Picture? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 40)
            return null;
        int header = BinaryPrimitives.ReadInt32LittleEndian(data);
        int width = BinaryPrimitives.ReadInt32LittleEndian(data[4..]), height = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        int depth = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]), packing = BinaryPrimitives.ReadInt32LittleEndian(data[16..]);
        long colors = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);
        bool fromBottom = height > 0;
        height = height == int.MinValue ? 0 : Math.Abs(height);
        if (header < 40 || header > data.Length || !Picture.IsPossible(width, height) || packing is not (0 or 3 or 6) || depth is not (1 or 4 or 8 or 16 or 24 or 32))
            return null;

        uint red = 0, green = 0, blue = 0, alpha = 0;
        long at = header;
        if (packing != 0 && depth is 16 or 32 && packing != 0)
        {
            // Newer headers have the masks inside. The oldest one is followed by them.
            if (data.Length < 40 + 12)
                return null;
            red = BinaryPrimitives.ReadUInt32LittleEndian(data[40..]);
            green = BinaryPrimitives.ReadUInt32LittleEndian(data[44..]);
            blue = BinaryPrimitives.ReadUInt32LittleEndian(data[48..]);
            if ((header >= 56 || packing == 6) && data.Length >= 56)
                alpha = BinaryPrimitives.ReadUInt32LittleEndian(data[52..]);
            if (header == 40)
                at += packing == 6 ? 16 : 12;
            // Windows makes the newest kind from others by itself, and then puts the masks after the header once more.
            else if (at + 12 + (((long)width * depth + 31) / 32 * 4) * height <= data.Length && data.Slice(header, 12).SequenceEqual(data.Slice(40, 12)))
                at += 12;
        }
        else if (depth == 16)
            (red, green, blue) = (0x7C00, 0x03E0, 0x001F);

        ReadOnlySpan<byte> palette = default;
        if (depth <= 8)
        {
            long count = colors == 0 ? 1L << depth : Math.Min(colors, 256);
            if (at + count * 4 > data.Length)
                return null;
            palette = data.Slice((int)at, (int)count * 4);
            at += count * 4;
        }
        else
            at += Math.Min(colors, 256) * 4;

        long stride = ((long)width * depth + 31) / 32 * 4;
        if (at + stride * height > data.Length)
        {
            // Some programs count the masks twice or not at all.
            at = data.Length - stride * height;
            if (at < header)
                return null;
        }

        var pixels = new byte[(long)width * height * 4];
        bool plain = depth == 32 && (packing == 0 || (red, green, blue) == (0xFF0000u, 0xFF00u, 0xFFu)), anyAlpha = false;
        for (int y = 0; y < height; y++)
        {
            var row = data.Slice((int)(at + stride * (fromBottom ? height - 1 - y : y)), (int)stride);
            var target = pixels.AsSpan(y * width * 4, width * 4);
            if (plain)
            {
                row[..target.Length].CopyTo(target);
                for (int i = 3; i < target.Length && !anyAlpha; i += 4)
                    anyAlpha = target[i] != 0;
                continue;
            }

            for (int x = 0, to = 0; x < width; x++, to += 4)
            {
                if (depth <= 8)
                {
                    int index = (row[x * depth / 8] >> (8 - depth - x * depth % 8) & ((1 << depth) - 1)) * 4;
                    if (index + 3 < palette.Length)
                        palette.Slice(index, 3).CopyTo(target[to..]);
                    target[to + 3] = 255;
                }
                else if (depth == 24)
                {
                    row.Slice(x * 3, 3).CopyTo(target[to..]);
                    target[to + 3] = 255;
                }
                else
                {
                    uint value = depth == 16 ? BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]) : BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]);
                    target[to] = Part(value, blue);
                    target[to + 1] = Part(value, green);
                    target[to + 2] = Part(value, red);
                    target[to + 3] = alpha == 0 ? (byte)255 : Part(value, alpha);
                    anyAlpha |= target[to + 3] != 0;
                }
            }
        }

        // The fourth byte is officially unused, and most programs leave it at zero. That does not mean see-through.
        if (depth == 32 && !anyAlpha)
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = 255;
        return new Picture(width, height, pixels);
    }

    private static byte Part(uint value, uint mask)
    {
        if (mask == 0)
            return 0;
        int shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
        ulong most = mask >> shift;
        return (byte)(((value & mask) >> shift) * 255ul / most);
    }

    /// <summary>With the newest header, which says where the see-through part is. Windows makes the older ones of it.</summary>
    public static byte[] Write(Picture picture)
    {
        var (width, height, pixels) = picture;
        const int header = 124;
        var data = new byte[header + pixels.Length];
        var head = data.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(head, header);
        BinaryPrimitives.WriteInt32LittleEndian(head[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(head[8..], height);
        BinaryPrimitives.WriteInt16LittleEndian(head[12..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(head[14..], 32);
        BinaryPrimitives.WriteInt32LittleEndian(head[16..], 3);
        BinaryPrimitives.WriteInt32LittleEndian(head[20..], pixels.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(head[40..], 0x00FF0000);
        BinaryPrimitives.WriteUInt32LittleEndian(head[44..], 0x0000FF00);
        BinaryPrimitives.WriteUInt32LittleEndian(head[48..], 0x000000FF);
        BinaryPrimitives.WriteUInt32LittleEndian(head[52..], 0xFF000000);
        BinaryPrimitives.WriteUInt32LittleEndian(head[56..], 0x73524742); // sRGB
        BinaryPrimitives.WriteInt32LittleEndian(head[108..], 4);
        int stride = width * 4;
        for (int y = 0; y < height; y++)
            pixels.AsSpan(y * stride, stride).CopyTo(data.AsSpan(header + (height - 1 - y) * stride));
        return data;
    }
}
