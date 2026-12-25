using System.Buffers.Binary;

namespace OddClipboard.Tests;

public class PictureTests
{
    private static Picture Some(int width, int height, bool opaque = false)
    {
        var random = new Random(width * 31 + height);
        var pixels = new byte[width * height * 4];
        random.NextBytes(pixels);
        if (opaque)
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = 255;
        return new Picture(width, height, pixels);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    [InlineData(257, 100)]
    public void Png_comes_back_as_it_was(int width, int height)
    {
        var picture = Some(width, height);
        var file = Png.Write(picture);
        Assert.True(Png.TryReadSize(file, out int w, out int h));
        Assert.Equal((width, height), (w, h));
        Assert.Equal(picture.Pixels, Png.Read(file)!.Pixels);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(5, 7)]
    public void Windows_bitmaps_come_back_as_they_were(int width, int height)
    {
        var picture = Some(width, height);
        var back = Dib.Read(Dib.Write(picture))!;
        Assert.Equal((width, height), (back.Width, back.Height));
        for (int i = 0; i < picture.Pixels.Length; i += 4)
            if (picture.Pixels[i + 3] == 255)
                Assert.Equal(picture.Pixels[i..(i + 4)], back.Pixels[i..(i + 4)]);
            else
                Assert.InRange(back.Pixels[i + 3] - picture.Pixels[i + 3], -1, 1);
    }

    /// <summary>As old programs write it: 24 bits, from the bottom up, rows filled up to four bytes.</summary>
    [Fact]
    public void Reads_a_bitmap_of_24_bits()
    {
        var data = new byte[40 + 2 * 8];
        BinaryPrimitives.WriteInt32LittleEndian(data, 40);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), 2);
        data[12] = 1;
        data[14] = 24;
        byte[] below = [1, 2, 3, 4, 5, 6], above = [7, 8, 9, 10, 11, 12];
        below.CopyTo(data, 40);
        above.CopyTo(data, 48);
        Assert.Equal<byte>([7, 8, 9, 255, 10, 11, 12, 255, 1, 2, 3, 255, 4, 5, 6, 255], Dib.Read(data)!.Pixels);
    }

    /// <summary>Windows makes the newest kind of bitmap out of others by itself, with the masks after the header once more.</summary>
    [Fact]
    public void Reads_a_bitmap_with_its_masks_twice()
    {
        var picture = Some(5, 3);
        for (int i = 3; i < picture.Pixels.Length; i += 4)
            picture.Pixels[i] = 255;
        var once = Dib.Write(picture);
        byte[] twice = [.. once.AsSpan(0, 124), .. once.AsSpan(40, 12), .. once.AsSpan(124)];
        Assert.Equal(picture.Pixels, Dib.Read(once)!.Pixels);
        Assert.Equal(picture.Pixels, Dib.Read(twice)!.Pixels);
    }

    /// <summary>Many programs leave the fourth byte of 32 at zero and mean solid colors.</summary>
    [Fact]
    public void A_bitmap_without_any_opacity_is_solid()
    {
        var data = new byte[40 + 4];
        BinaryPrimitives.WriteInt32LittleEndian(data, 40);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), 1);
        data[12] = 1;
        data[14] = 32;
        (data[40], data[41], data[42]) = (10, 20, 30);
        Assert.Equal<byte>([10, 20, 30, 255], Dib.Read(data)!.Pixels);
    }

    [Fact]
    public void Broken_pictures_are_refused_and_nothing_worse()
    {
        var random = new Random(5);
        var png = Png.Write(Some(20, 20));
        var dib = Dib.Write(Some(20, 20));
        for (int i = 0; i < 3000; i++)
        {
            var a = png.ToArray();
            var b = dib.ToArray();
            for (int j = 0; j < 1 + i % 4; j++)
            {
                a[random.Next(a.Length)] = (byte)random.Next(256);
                b[random.Next(Math.Min(b.Length, 140))] = (byte)random.Next(256);
            }

            Png.Read(a);
            Dib.Read(b);
            Png.Read(a.AsSpan(0, random.Next(a.Length)));
            Dib.Read(b.AsSpan(0, random.Next(b.Length)));
        }

        Assert.Null(Png.Read([]));
        Assert.Null(Dib.Read([]));
    }

    [Fact]
    public void Shrinks_and_keeps_the_shape()
    {
        var small = Some(1000, 500, opaque: true).Shrink(100, 100);
        Assert.Equal((100, 50), (small.Width, small.Height));
        Assert.All(Enumerable.Range(0, 5000), i => Assert.Equal(255, small.Pixels[i * 4 + 3]));
        var same = Some(10, 10).Shrink(100, 100);
        Assert.Equal((10, 10), (same.Width, same.Height));
        Assert.Equal(1, Some(4000, 2).Shrink(100, 100).Height);
    }

    [Fact]
    public void A_small_file_of_a_huge_picture_does_not_become_a_bitmap()
    {
        var png = Png.Write(Some(20, 20));
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), 16384);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), 16384);
        Assert.True(PictureFiles.TryReadSize(png, out _, out _));
        Assert.Null(PictureFiles.ToBitmap(png));
    }
}
