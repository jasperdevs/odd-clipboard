using System.Buffers.Binary;
using System.Globalization;

namespace OddClipboard.Tests;

/// <summary>What moved to Rust gives the same as the C# it replaced, which is kept in Before/ for this.</summary>
public class SameAsBeforeTests
{
    private static List<(long, int)> Plain(IEnumerable<SearchHit> hits) => [.. hits.Select(hit => (hit.Entry.Id, hit.Score))];

    private static List<ClipEntry> Entries(IEnumerable<string> texts) =>
        [.. texts.Select((text, i) => new ClipEntry { Id = i + 1, Text = text, Title = i % 40 == 0 ? "Straße " + i : null, SourceApp = i % 3 == 0 ? "Firefox" : null, Group = i % 7 == 0 ? "Work" : null, PictureText = i % 11 == 0 ? "Boarding pass" : null })];

    [Fact]
    public void Search_finds_the_same_in_the_same_order()
    {
        var entries = Entries(MadeUp.Texts(1500));
        var random = new Random(3);
        var queries = new List<string> { "", " ", "firefox", "work boarding", "strasse", "straße 40", "müller zoe", "\u0301", "😀", "ab\ud800cd" };
        while (queries.Count < 400)
        {
            var words = entries[random.Next(entries.Count)].Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var query = string.Join(' ', Enumerable.Range(0, random.Next(1, 4)).Select(_ => words[random.Next(words.Length)])).ToList();
            for (int typo = random.Next(4); typo > 0 && query.Count > 1; typo--)
            {
                int at = random.Next(query.Count - 1);
                switch (random.Next(4))
                {
                    case 0: query.RemoveAt(at); break;
                    case 1: query.Insert(at, (char)random.Next('a', 'z' + 1)); break;
                    case 2: query[at] = (char)random.Next('a', 'z' + 1); break;
                    default: (query[at], query[at + 1]) = (query[at + 1], query[at]); break;
                }
            }

            queries.Add(new string([.. query.Take(random.Next(2, 40))]));
        }

        foreach (var query in queries)
            Assert.Equal(Plain(SearcherBefore.Find(entries, query)), Plain(Searcher.Find(entries, query)));
    }

    [Fact]
    public void Every_letter_is_read_the_same()
    {
        var different = new List<string>();
        for (int i = 0; i < 0x10000; i++)
        {
            var letter = (char)i;
            // Unicode grows, and each side knows the letters of its time.
            if (char.IsSurrogate(letter) || CharUnicodeInfo.GetUnicodeCategory(letter) is UnicodeCategory.OtherNotAssigned or UnicodeCategory.PrivateUse)
                continue;
            var entry = Entries([$"abc{letter}def ghi"]);
            foreach (var query in (string[])[$"abc{TextRules.Fold(letter.ToString())}def", "def", "abcxdef"])
                if (!Plain(SearcherBefore.Find(entry, query)).SequenceEqual(Plain(Searcher.Find(entry, query))))
                    different.Add($"{i:X4}");
        }

        Assert.True(different.Count == 0, string.Join(' ', different.Distinct()));
    }

    [Fact]
    public void What_changed_or_went_away_is_no_longer_found()
    {
        using var history = History.InMemory();
        var entry = history.Add(ClipContent.FromText("a secret garden"))!;
        history.Add(ClipContent.FromText("something else"));
        Assert.Single(Searcher.Find(history.Entries, "garden"));
        var old = history.Entries;
        history.Delete([entry.Id]);
        Assert.Null(entry.Place);
        Assert.Empty(Searcher.Find(history.Entries, "garden"));
        history.Rest();
        Assert.All(old, one => Assert.Null(one.Place));
        Assert.Single(Searcher.Find(history.Entries, "someting"));
    }

    [Fact]
    public void Bitmaps_become_the_same_pictures()
    {
        var random = new Random(8);
        for (int i = 0; i < 4000; i++)
        {
            var bitmap = Bitmap(random);
            if (i % 2 == 1)
                for (int j = random.Next(4); j >= 0; j--)
                    bitmap[random.Next(Math.Min(bitmap.Length, 140))] = (byte)random.Next(256);
            if (i % 8 == 1)
                bitmap = bitmap[..random.Next(bitmap.Length)];
            var before = Dib.Read(bitmap);
            if (before is { Width: > 3000 } or { Height: > 3000 })
                continue;
            var now = PictureFiles.FromBitmap(bitmap);
            Assert.Equal(before is null, now is null);
            if (before is null)
                continue;
            var back = Png.Read(now!.Value.Png)!;
            Assert.Equal((before.Width, before.Height), (back.Width, back.Height));
            Assert.True(before.Pixels.AsSpan().SequenceEqual(back.Pixels), $"bitmap {i}");
        }
    }

    /// <summary>In every way that programs pack them.</summary>
    private static byte[] Bitmap(Random random)
    {
        int depth = new[] { 1, 4, 8, 16, 24, 32, 32 }[random.Next(7)], width = random.Next(1, 40), height = random.Next(1, 20);
        int header = new[] { 40, 40, 108, 124 }[random.Next(4)], packing = depth is 16 or 32 ? new[] { 0, 3, 3, 6 }[random.Next(4)] : 0;
        int palette = depth <= 8 ? 1 << depth : 0, masks = header == 40 ? packing switch { 3 => 12, 6 => 16, _ => 0 } : random.Next(2) == 0 && packing != 0 ? 12 : 0;
        int pixels = (width * depth + 31) / 32 * 4 * height;
        var data = new byte[header + masks + palette * 4 + pixels];
        random.NextBytes(data.AsSpan(header + masks));
        void Set(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), value);
        Set(0, header);
        Set(4, width);
        Set(8, random.Next(3) == 0 ? -height : height);
        Set(12, depth << 16 | 1);
        Set(16, packing);
        var wanted = depth == 16 ? (0xF800, 0x07E0, 0x001F, 0) : random.Next(2) == 0 ? (0xFF0000, 0xFF00, 0xFF, unchecked((int)0xFF000000)) : (0x3FF00000, 0xFFC00, 0x3FF, unchecked((int)0xC0000000));
        foreach (int at in masks > 0 ? new[] { 40, header } : [40])
            if (packing != 0 && at + 16 <= data.Length && (header > 40 || masks > 0))
            {
                Set(at, wanted.Item1);
                Set(at + 4, wanted.Item2);
                Set(at + 8, wanted.Item3);
                if (at == 40 && (header > 40 || packing == 6))
                    Set(at + 12, wanted.Item4);
            }

        if (depth == 32 && random.Next(3) == 0)
            for (int i = data.Length - pixels + 3; i < data.Length; i += 4)
                data[i] = 0;
        return data;
    }

    [Fact]
    public void Pictures_become_the_same_bitmaps_and_thumbnails()
    {
        var random = new Random(9);
        foreach (var (width, height) in ((int, int)[])[(1, 1), (33, 17), (700, 20), (641, 361), (1300, 900), (3000, 2)])
            foreach (bool opaque in (bool[])[true, false])
            {
                var pixels = new byte[width * height * 4];
                random.NextBytes(pixels);
                if (opaque)
                    for (int i = 3; i < pixels.Length; i += 4)
                        pixels[i] = 255;
                var picture = new Picture(width, height, pixels);
                var file = Png.Write(picture);
                Assert.Equal(Dib.Write(picture), PictureFiles.ToBitmap(file));
                var small = Png.Read(PictureFiles.Shrink(file)!)!;
                var before = picture.Shrink(640, 360);
                Assert.Equal((before.Width, before.Height), (small.Width, small.Height));
                Assert.True(before.Pixels.AsSpan().SequenceEqual(small.Pixels), $"{width} x {height}");
                Assert.True(small.Pixels.AsSpan().SequenceEqual(Png.Read(PictureFiles.FromBitmap(Dib.Write(picture))!.Value.Small)!.Pixels) || (!opaque && width * height == 1));
            }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_kind_of_PNG_is_read_the_same(int type, int depth, bool interlaced, bool clear)
    {
        var file = MadeUpPng.Make(type, depth, interlaced, clear, 37, 23);
        var before = Png.Read(file)!;
        Assert.Equal(Dib.Write(before), PictureFiles.ToBitmap(file));
    }

    public static IEnumerable<object[]> Kinds()
    {
        foreach (var (type, depths) in ((int, int[])[])[(0, [1, 2, 4, 8, 16]), (2, [8, 16]), (3, [1, 2, 4, 8]), (4, [8, 16]), (6, [8, 16])])
            foreach (int depth in depths)
                foreach (bool interlaced in (bool[])[false, true])
                    foreach (bool clear in type is 4 or 6 ? (bool[])[false] : [false, true])
                        yield return [type, depth, interlaced, clear];
    }

    [Fact]
    public void Half_a_picture_is_better_than_none()
    {
        var file = Png.Write(MadeUp.Screenshot(300, 200));
        var half = file[..(file.Length / 2)];
        Assert.Equal(Dib.Write(Png.Read(half)!).Length, PictureFiles.ToBitmap(half)!.Length);
        Assert.Null(PictureFiles.ToBitmap([]));
        Assert.Null(PictureFiles.Shrink([1, 2, 3]));
        Assert.Null(PictureFiles.FromBitmap([]));
    }
}

/// <summary>PNG files of the kinds the app itself never writes.</summary>
internal static class MadeUpPng
{
    public static byte[] Make(int type, int depth, bool interlaced, bool clear, int width, int height)
    {
        var random = new Random(type * 100 + depth);
        int channels = type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };
        using var raw = new MemoryStream();
        foreach (var (x, y, dx, dy) in interlaced ? ((int, int, int, int)[])[(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)] : [(0, 0, 1, 1)])
            for (int row = y; row < height; row += dy)
            {
                raw.WriteByte((byte)random.Next(5)); // every filter: whatever comes out is a picture too
                var line = new byte[((width - x + dx - 1) / dx * channels * depth + 7) / 8];
                random.NextBytes(line);
                if (type == 3 && depth == 8)
                    raw.Position--;
                if (type == 3 && depth == 8)
                {
                    raw.WriteByte(0);
                    for (int i = 0; i < line.Length; i++)
                        line[i] = (byte)(line[i] % 200);
                }

                raw.Write(line);
            }

        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9], header[12]) = ((byte)depth, (byte)type, (byte)(interlaced ? 1 : 0));
        Chunk("IHDR", header);
        if (type == 3)
        {
            var palette = new byte[Math.Min(1 << depth, 200) * 3];
            random.NextBytes(palette);
            Chunk("PLTE", palette);
        }

        if (clear)
            Chunk("tRNS", type switch { 0 => [0, (byte)random.Next(1 << Math.Min(depth, 8))], 2 => [0, 1, 0, 2, 0, 3], _ => [0, 100] });
        using var packed = new MemoryStream();
        using (var zip = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            zip.Write(raw.ToArray());
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
        return file.ToArray();

        void Chunk(string name, byte[] data)
        {
            var number = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            file.Write(number);
            var body = System.Text.Encoding.ASCII.GetBytes(name).Concat(data).ToArray();
            file.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(number, System.IO.Hashing.Crc32.HashToUInt32(body));
            file.Write(number);
        }
    }
}
