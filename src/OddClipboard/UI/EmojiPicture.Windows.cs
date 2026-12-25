using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddClipboard.Services;
using Image = System.Windows.Controls.Image;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>
/// An emoji in color. WPF draws them in black and white, so Direct2D draws them into a small picture, as in OddSnap. It is
/// called without a library, which would be larger than the rest of the app that uses it.
/// </summary>
internal static unsafe partial class EmojiPicture
{
    private static readonly SearchValues Signs = new("⌚⌛⏩⏪⏫⏬⏰⏳◽◾☔☕♈♉♊♋♌♍♎♏♐♑♒♓♿⚓⚡⚪⚫⚽⚾⛄⛅⛎⛔⛪⛲⛳⛵⛺⛽✅✊✋✨❌❎❓❔❕❗➕➖➗➰➿⬛⬜⭐⭕");
    private const int Most = 200;

    private sealed class SearchValues(string letters)
    {
        private readonly HashSet<char> _letters = [.. letters];
        public bool Contains(char letter) => _letters.Contains(letter);
    }

    /// <summary>Whether a letter, with all that belongs to it, is an emoji in color.</summary>
    internal static bool IsEmoji(string letter) => letter.Contains('\uFE0F') || letter.Length == 1 && Signs.Contains(letter[0])
        || char.IsHighSurrogate(letter[0]) && letter.Length > 1 && char.ConvertToUtf32(letter[0], letter[1]) is (>= 0x1F300 and <= 0x1FAFF) or 0x1F004 or 0x1F0CF or (>= 0x1F18E and <= 0x1F19A) or (>= 0x1F201 and <= 0x1F251);

    /// <summary>Adds a text, bold or not, to a block.</summary>
    public static void Add(TextBlock block, string text, FontWeight? weight = null)
    {
        void Words(string some)
        {
            if (some.Length > 0)
                block.Inlines.Add(weight is { } heavy ? new Run(some) { FontWeight = heavy } : new Run(some));
        }

        if (!text.AsSpan().ContainsAnyInRange('\u2300', '\uFE0F'))
        {
            Words(text);
            return;
        }

        int start = 0, count = 0;
        var letters = StringInfo.GetTextElementEnumerator(text);
        while (count < Most && letters.MoveNext())
        {
            string letter = letters.GetTextElement();
            if (letter[0] < '\u2300' && !letter.Contains('\uFE0F') || !IsEmoji(letter) || Of(letter) is not { } picture)
                continue;
            Words(text[start..letters.ElementIndex]);
            start = letters.ElementIndex + letter.Length;
            count++;
            // As wide as the letter would be, and on the same line as the others.
            var image = new Image { Source = picture, Width = block.FontSize * 1.4, Height = block.FontSize * 1.4, Margin = new Thickness(-1, -3, -1, -3), FlowDirection = System.Windows.FlowDirection.LeftToRight };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            block.Inlines.Add(new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center });
        }

        Words(text[start..]);
    }

    private static readonly ConcurrentDictionary<string, BitmapSource?> Drawn = new();

    /// <summary>Null when it could not be drawn, and then it stays a letter.</summary>
    private static ImageSource? Of(string emoji)
    {
        if (Drawn.Count > 300)
            Drawn.Clear();
        return Drawn.GetOrAdd(emoji, static emoji =>
        {
            try
            {
                return Draw(emoji);
            }
            catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException or ArgumentException)
            {
                Log.Warning("emoji", ex.Message);
                return null;
            }
        });
    }

    private const int Size = 56, Letter = 40;

    private static BitmapSource Draw(string emoji)
    {
        nint images = 0, picture = 0, drawing = 0, writing = 0, target = 0, format = 0, brush = 0;
        try
        {
            Check(CoCreateInstance(new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a"), 0, 1, new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), out images));
            var pixels = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc910"); // 32 bits, with the transparency in the colors
            Check(((delegate* unmanaged<nint, uint, uint, Guid*, int, nint*, int>)Method(images, 17))(images, Size, Size, &pixels, 2, &picture));
            Check(D2D1CreateFactory(0, new Guid("06152247-6f50-465a-9245-118bfd3b6007"), 0, out drawing));
            Check(DWriteCreateFactory(0, new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), out writing));
            var how = new TargetProperties { Type = 1, Format = 87, Alpha = 1, DpiX = 96, DpiY = 96 }; // drawn by the processor, without waking the graphics card
            Check(((delegate* unmanaged<nint, nint, TargetProperties*, nint*, int>)Method(drawing, 13))(drawing, picture, &how, &target));
            fixed (char* font = "Segoe UI Emoji", language = "en-us", text = emoji)
            {
                Check(((delegate* unmanaged<nint, char*, nint, int, int, int, float, char*, nint*, int>)Method(writing, 15))(writing, font, 0, 400, 0, 5, Letter, language, &format));
                ((delegate* unmanaged<nint, int, int>)Method(format, 3))(format, 2); // in the middle, both ways
                ((delegate* unmanaged<nint, int, int>)Method(format, 4))(format, 2);
                ((delegate* unmanaged<nint, int, int>)Method(format, 5))(format, 1); // on one line
                var black = stackalloc float[4] { 0, 0, 0, 1 };
                Check(((delegate* unmanaged<nint, float*, void*, nint*, int>)Method(target, 8))(target, black, null, &brush));
                ((delegate* unmanaged<nint, void>)Method(target, 48))(target);
                var nothing = stackalloc float[4];
                ((delegate* unmanaged<nint, float*, void>)Method(target, 47))(target, nothing);
                var area = stackalloc float[4] { 0, 0, Size, Size };
                ((delegate* unmanaged<nint, char*, uint, nint, float*, nint, int, int, void>)Method(target, 27))(target, text, (uint)emoji.Length, format, area, brush, 4, 0);
                Check(((delegate* unmanaged<nint, ulong*, ulong*, int>)Method(target, 49))(target, null, null));
            }

            var data = new byte[Size * Size * 4];
            fixed (byte* to = data)
                Check(((delegate* unmanaged<nint, int*, uint, uint, byte*, int>)Method(picture, 7))(picture, null, Size * 4, (uint)data.Length, to));
            var done = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, data, Size * 4);
            done.Freeze();
            return done;
        }
        finally
        {
            foreach (nint part in (ReadOnlySpan<nint>)[brush, format, target, writing, drawing, picture, images])
                if (part != 0)
                    Marshal.Release(part);
        }
    }

    private static void* Method(nint part, int number) => (*(void***)part)[number];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetProperties
    {
        public int Type, Format, Alpha;
        public float DpiX, DpiY;
        public int Usage, Least;
    }

    [LibraryImport("ole32")] private static partial int CoCreateInstance(in Guid what, nint outer, uint where, in Guid how, out nint made);
    [LibraryImport("d2d1")] private static partial int D2D1CreateFactory(int threads, in Guid how, nint options, out nint made);
    [LibraryImport("dwrite")] private static partial int DWriteCreateFactory(int kind, in Guid how, out nint made);
}
