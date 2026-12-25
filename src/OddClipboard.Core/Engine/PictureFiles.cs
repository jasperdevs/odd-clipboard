using System.Buffers.Binary;
using Odd.Core;

namespace OddClipboard;

/// <summary>Reads, writes and shrinks pictures. The work is done in Rust, in core/engine/src/picture.rs.</summary>
public static class PictureFiles
{
    /// <summary>The largest a thumbnail in the list can be.</summary>
    private const int SmallWidth = 640, SmallHeight = 360;

    /// <summary>Larger than this is not a picture anyone copied, but a broken file that says so.</summary>
    private const long MostPixels = 268_435_456;

    /// <summary>Above this a small file could take a gigabyte when it is pasted. Eight large screens beside each other are less.</summary>
    private const long MostPixelsOfBitmap = 67_108_864;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool TryReadSize(ReadOnlySpan<byte> png, out int width, out int height)
    {
        width = height = 0;
        if (png.Length < 33 || !png[..8].SequenceEqual(Signature) || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
            return false;
        width = BinaryPrimitives.ReadInt32BigEndian(png[16..]);
        height = BinaryPrimitives.ReadInt32BigEndian(png[20..]);
        return width is > 0 and <= 65535 && height is > 0 and <= 65535 && (long)width * height <= MostPixels;
    }

    /// <summary>The picture Windows gives, a BMP file without its first 14 bytes, as a PNG and a small one of it. Null when it is broken.</summary>
    public static (byte[] Png, byte[] Small)? FromBitmap(byte[] bitmap)
    {
        var (png, small) = Run("bitmap_to_png", new Ask().Bytes(bitmap).Number(SmallWidth).Number(SmallHeight), (ref Answer answer) => (answer.Bytes().ToArray(), answer.Bytes().ToArray()));
        return png is { Length: > 0 } ? (png, small) : null;
    }

    /// <summary>The same for other programs on Windows. Null when the PNG can't be read, or is so large that the PNG alone has to do.</summary>
    public static byte[]? ToBitmap(byte[] png) =>
        !TryReadSize(png, out int width, out int height) || (long)width * height > MostPixelsOfBitmap ? null : Run("picture_to_bitmap", new Ask().Bytes(png), (ref Answer answer) => answer.Bytes().ToArray()) is { Length: > 0 } bitmap ? bitmap : null;

    /// <summary>A small PNG for the list. Null when the PNG can't be read.</summary>
    public static byte[]? Shrink(byte[] png) =>
        Run("picture_shrink", new Ask().Bytes(png).Number(SmallWidth).Number(SmallHeight), (ref Answer answer) => answer.Bytes().ToArray()) is { Length: > 0 } small ? small : null;

    private static T? Run<T>(string function, Ask ask, Read<T> read)
    {
        try
        {
            return Engine.Run(function, ask, read);
        }
        catch (EngineException)
        {
            return default; // one picture that can't be read must not cost the copy
        }
    }
}
