using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace OddClipboard.Services;

internal sealed partial class PictureReader
{
    /// <summary>With the languages the user has in Windows.</summary>
    internal static string? ReadText(byte[] png, int width, int height)
    {
        if (OcrEngine.TryCreateFromUserProfileLanguages() is not { } engine)
            return null;
        // Not a stream or a buffer of .NET: what makes those into ones of Windows is gone from the trimmed download.
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(png);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
        }
        stream.Seek(0);
        var decoder = BitmapDecoder.CreateAsync(stream).AsTask().GetAwaiter().GetResult();
        double scale = Math.Min(1, OcrEngine.MaxImageDimension / (double)Math.Max(width, height));
        // Small letters are read much better at twice the size.
        if (scale == 1 && Math.Max(width, height) * 2 <= Math.Min(OcrEngine.MaxImageDimension, 2400u))
            scale = 2;
        var size = new BitmapTransform { ScaledWidth = (uint)Math.Max(1, width * scale), ScaledHeight = (uint)Math.Max(1, height * scale), InterpolationMode = BitmapInterpolationMode.Fant };
        using var bitmap = decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, size, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage)
            .AsTask().GetAwaiter().GetResult();
        return string.Join('\n', engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult().Lines.Select(line => line.Text));
    }
}
