using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace OddClipboard.Services;

internal sealed partial class PictureReader
{
    /// <summary>With the languages the user has in Windows.</summary>
    internal static string? ReadText(byte[] png, int width, int height)
    {
        if (OcrEngine.TryCreateFromUserProfileLanguages() is not { } engine)
            return null;
        using var stream = new MemoryStream(png, writable: false);
        var decoder = BitmapDecoder.CreateAsync(stream.AsRandomAccessStream()).AsTask().GetAwaiter().GetResult();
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
