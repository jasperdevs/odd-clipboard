using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OddClipboard.Platform.Windows;

/// <summary>Translates between Windows' clipboard formats and ours. It touches no clipboard itself, so all of it can be tested.</summary>
internal static class WindowsFormats
{
    public const uint UnicodeText = 13, DeviceIndependentBitmap = 8, DeviceIndependentBitmap5 = 17, FileDrop = 15;
    public const string Html = "HTML Format", Rtf = "Rich Text Format", PngName = "PNG", Own = "OddClipboard", System = "win";
    public const string Exclude = "ExcludeClipboardContentFromMonitorProcessing", ViewerIgnore = "Clipboard Viewer Ignore",
        InHistory = "CanIncludeInClipboardHistory", InCloud = "CanUploadToCloudClipboard";

    /// <summary>
    /// Forms of single programs that carry more than text and pictures do, like the cells of Excel or what a web page
    /// keeps for itself. Others are left alone: reading one can make a program work for seconds.
    /// </summary>
    private static readonly HashSet<string> Kept = new(StringComparer.OrdinalIgnoreCase)
    {
        "Csv", "XML Spreadsheet", "Rich Text Format Without Objects", "Chromium Web Custom MIME Data Format", "Chromium internal source URL",
        "text/_moz_htmlcontext", "text/_moz_htmlinfo", "application/x-moz-nativehtml", "MSDEVColumnSelect", "MSDEVLineSelect", "VisualStudioEditorOperationsLineCutCopyClipboardTag"
    };

    /// <summary>What is on the clipboard: numbers and names of the forms, and a way to read one.</summary>
    public interface ISource
    {
        IReadOnlyList<(uint Id, string? Name)> Formats { get; }
        /// <summary>Null when it can't be read or is larger.</summary>
        byte[]? Get(uint id, long largest, out bool tooLarge);
    }

    public static bool IsSecret(ISource source)
    {
        foreach (var (id, name) in source.Formats)
        {
            if (name is Exclude or ViewerIgnore)
                return true;
            // Four bytes, 0 for no. Someone who writes it at all but unreadably means no, too.
            if (name is InHistory && !(source.Get(id, 1024, out _) is { Length: >= 4 } data && BinaryPrimitives.ReadInt32LittleEndian(data) != 0))
                return true;
        }

        return false;
    }

    public static ClipContent Read(ISource source, long largest, bool remote, out bool wasTooLarge)
    {
        (var content, wasTooLarge) = Take(source, largest, remote)();
        return content;
    }

    /// <summary>
    /// Takes everything out of the clipboard. What comes back makes the copy of it, which can take a second for a large
    /// picture, and should only be called when the clipboard is closed again: until then no other program can use it.
    /// </summary>
    public static Func<(ClipContent Content, bool WasTooLarge)> Take(ISource source, long largest, bool remote)
    {
        var formats = new List<ClipFormat>();
        long left = largest;
        bool tooLarge = false;
        var available = source.Formats;
        uint? Named(string name) => available.FirstOrDefault(format => string.Equals(format.Name, name, StringComparison.OrdinalIgnoreCase)) is { Id: not 0 } found ? found.Id : null;
        bool Has(uint id) => available.Any(format => format.Id == id);
        byte[]? Get(uint id, long most)
        {
            var data = source.Get(id, most, out bool over);
            tooLarge |= over;
            return data;
        }

        void Keep(string name, byte[]? data)
        {
            if (data is not { Length: > 0 })
                return;
            if (data.Length > left)
            {
                tooLarge = true;
                return;
            }

            left -= data.Length;
            formats.Add(new ClipFormat(name, data));
        }

        if (Has(FileDrop) && Get(FileDrop, 16 << 20) is { } drop && ReadFiles(drop) is { Count: > 0 } files)
            Keep(ClipFormats.Files, Encoding.UTF8.GetBytes(string.Join("\n", files.Select(FileLists.ToAddress))));

        bool hasText = false;
        if (Has(UnicodeText) && Get(UnicodeText, largest * 2) is { } text)
        {
            var plain = Encoding.UTF8.GetBytes(ReadText(text));
            hasText = plain.Length > 0;
            Keep(ClipFormats.Text, plain);
        }

        if (Named(Html) is { } htmlId && Get(htmlId, largest) is { } html && ReadHtml(html) is { } page)
        {
            Keep(ClipFormats.Html, Encoding.UTF8.GetBytes(page.Html));
            if (page.Source is { } address)
                Keep(ClipFormats.HtmlSource, Encoding.UTF8.GetBytes(address));
        }

        if (Named(Rtf) is { } rtfId && Get(rtfId, largest) is { } rtf)
            Keep(ClipFormats.Rtf, rtf.AsSpan().TrimEnd((byte)0).ToArray());

        int place = formats.Count;
        byte[]? bitmap = null;
        // Excel and Word offer a picture of what is text. Making it takes them long, and the text is what was meant.
        if (!hasText && formats.All(format => format.Name != ClipFormats.Files))
            Keep(ClipFormats.Png, ReadPicture());

        if (!remote)
            foreach (var (id, name) in available)
                if (name is not null && Kept.Contains(name) && Get(id, 4 << 20) is { } data)
                    Keep(ClipFormats.Native(System, name), data);

        return () =>
        {
            byte[]? small = null;
            if (bitmap is not null && PictureFiles.FromBitmap(bitmap) is { } picture)
            {
                Keep(ClipFormats.Png, picture.Png);
                small = picture.Small;
                if (formats[^1].Name == ClipFormats.Png)
                {
                    formats.Insert(place, formats[^1]);
                    formats.RemoveAt(formats.Count - 1);
                }
            }

            // Something of a program alone can't be shown or found.
            return (new ClipContent(formats.Any(format => !format.Name.StartsWith(ClipFormats.NativePrefix, StringComparison.Ordinal) && format.Name != ClipFormats.HtmlSource) ? formats : []) { Small = small }, tooLarge);
        };

        byte[]? ReadPicture()
        {
            if ((Named(PngName) ?? Named("image/png")) is { } png && Get(png, largest) is { } file && PictureFiles.TryReadSize(file, out _, out _))
                return file;
            foreach (uint id in (ReadOnlySpan<uint>)[DeviceIndependentBitmap5, DeviceIndependentBitmap])
                if (Has(id) && Get(id, 1L << 30) is { } data)
                {
                    bitmap = data;
                    break;
                }

            return null;
        }
    }

    /// <summary>Everything to put on the clipboard for this, best form first. The names still have to be registered.</summary>
    public static List<(uint Id, string? Name, byte[] Data)> Write(ClipContent content, bool secret)
    {
        var formats = new List<(uint, string?, byte[])>();
        foreach (var format in content.Formats)
        {
            switch (format.Name)
            {
                case ClipFormats.Text:
                    formats.Add((UnicodeText, null, Encoding.Unicode.GetBytes(Encoding.UTF8.GetString(format.Data) + "\0")));
                    break;
                case ClipFormats.Html:
                    formats.Add((0, Html, WriteHtml(Encoding.UTF8.GetString(format.Data), content.Get(ClipFormats.HtmlSource) is { } address ? Encoding.UTF8.GetString(address) : null)));
                    break;
                case ClipFormats.Rtf:
                    formats.Add((0, Rtf, [.. format.Data, 0]));
                    break;
                case ClipFormats.Png:
                    formats.Add((0, PngName, format.Data));
                    if (PictureFiles.ToBitmap(format.Data) is { } picture)
                        formats.Add((DeviceIndependentBitmap5, null, picture));
                    break;
                case ClipFormats.Files:
                    formats.Add((FileDrop, null, WriteFiles(content.Files)));
                    // Always a copy. Cutting was over with the first paste, and doing it again would move files unasked.
                    formats.Add((0, "Preferred DropEffect", [1, 0, 0, 0]));
                    break;
                default:
                    if (format.Name.StartsWith(ClipFormats.Native(System, ""), StringComparison.Ordinal))
                        formats.Add((0, format.Name[ClipFormats.Native(System, "").Length..], format.Data));
                    break;
            }
        }

        formats.Add((0, Own, [1]));
        if (secret)
        {
            formats.Add((0, Exclude, [1, 0, 0, 0]));
            formats.Add((0, InHistory, [0, 0, 0, 0]));
            formats.Add((0, InCloud, [0, 0, 0, 0]));
        }

        return formats;
    }

    /// <summary>Up to the ending zero. The memory it is in is often larger.</summary>
    internal static string ReadText(byte[] data)
    {
        var letters = global::System.Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(data.AsSpan(0, data.Length / 2 * 2));
        int end = letters.IndexOf('\0');
        return new string(end < 0 ? letters : letters[..end]);
    }

    /// <summary>
    /// The page inside, without the header that says at which byte each part is. The comments that mark what was really
    /// selected stay in, because the header is made from them again.
    /// </summary>
    internal static (string Html, string? Source)? ReadHtml(byte[] data)
    {
        int end = data.AsSpan().IndexOf((byte)0);
        var bytes = end < 0 ? data.AsSpan() : data.AsSpan(0, end);
        var head = Encoding.UTF8.GetString(bytes[..Math.Min(bytes.Length, 4096)]);
        int Offset(string name)
        {
            int at = head.IndexOf(name + ":", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                return -1;
            at += name.Length + 1;
            int stop = at;
            while (stop < head.Length && (char.IsDigit(head[stop]) || head[stop] is '-' or ' '))
                stop++;
            return int.TryParse(head.AsSpan(at, stop - at), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : -1;
        }

        string? source = null;
        int address = head.IndexOf("SourceURL:", StringComparison.OrdinalIgnoreCase), firstTag = head.IndexOf('<');
        if (address >= 0 && (firstTag < 0 || address < firstTag))
        {
            source = head[(address + 10)..];
            source = source[..Math.Max(0, source.AsSpan().IndexOfAny('\r', '\n'))].Trim();
        }

        int startHtml = Offset("StartHTML"), endHtml = Offset("EndHTML"), start = Offset("StartFragment"), stopAt = Offset("EndFragment");
        // Some programs count wrong, by letters instead of bytes for example.
        endHtml = Math.Min(endHtml, bytes.Length);
        stopAt = Math.Min(stopAt, bytes.Length);
        string html;
        if (startHtml >= 0 && endHtml > startHtml)
            html = Encoding.UTF8.GetString(bytes[startHtml..endHtml]);
        else if (start >= 0 && stopAt > start)
            return ("<html><body>\r\n<!--StartFragment-->" + Encoding.UTF8.GetString(bytes[start..stopAt]) + "<!--EndFragment-->\r\n</body></html>", source);
        else
            return null;
        if (!html.Contains("<!--StartFragment", StringComparison.OrdinalIgnoreCase) && start >= startHtml && stopAt > start && stopAt <= endHtml)
            html = Encoding.UTF8.GetString(bytes[startHtml..start]) + "<!--StartFragment-->" + Encoding.UTF8.GetString(bytes[start..stopAt]) + "<!--EndFragment-->" + Encoding.UTF8.GetString(bytes[stopAt..endHtml]);
        return (html, string.IsNullOrEmpty(source) ? null : source);
    }

    internal static byte[] WriteHtml(string html, string? source)
    {
        const string startMark = "<!--StartFragment-->", endMark = "<!--EndFragment-->";
        if (!html.Contains(startMark, StringComparison.Ordinal) || !html.Contains(endMark, StringComparison.Ordinal))
        {
            // From another system. What is in the body is what was selected.
            int body = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase), open = body < 0 ? -1 : html.IndexOf('>', body), close = html.LastIndexOf("</body", StringComparison.OrdinalIgnoreCase);
            html = open >= 0 && close > open
                ? html[..(open + 1)] + startMark + html[(open + 1)..close] + endMark + html[close..]
                : "<html><body>\r\n" + startMark + html + endMark + "\r\n</body></html>";
        }

        string Header(int startHtml, int endHtml, int start, int end) =>
            $"Version:0.9\r\nStartHTML:{startHtml:D10}\r\nEndHTML:{endHtml:D10}\r\nStartFragment:{start:D10}\r\nEndFragment:{end:D10}\r\n{(source is null ? "" : "SourceURL:" + source.ReplaceLineEndings("") + "\r\n")}";
        int offset = Encoding.UTF8.GetByteCount(Header(0, 0, 0, 0));
        int first = html.IndexOf(startMark, StringComparison.Ordinal) + startMark.Length, last = html.LastIndexOf(endMark, StringComparison.Ordinal);
        int startAt = offset + Encoding.UTF8.GetByteCount(html.AsSpan(0, first)), endAt = offset + Encoding.UTF8.GetByteCount(html.AsSpan(0, Math.Max(first, last)));
        return Encoding.UTF8.GetBytes(Header(offset, offset + Encoding.UTF8.GetByteCount(html), startAt, endAt) + html + "\0");
    }

    internal static List<string> ReadFiles(byte[] data)
    {
        var files = new List<string>();
        if (data.Length < 20)
            return files;
        int start = BinaryPrimitives.ReadInt32LittleEndian(data);
        bool wide = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(16)) != 0;
        if (start < 20 || start > data.Length)
            return files;
        var list = wide ? Encoding.Unicode.GetString(data, start, (data.Length - start) / 2 * 2) : Encoding.Latin1.GetString(data, start, data.Length - start);
        foreach (var path in list.Split('\0'))
        {
            if (path.Length == 0)
                break;
            files.Add(path);
        }

        return files;
    }

    internal static byte[] WriteFiles(IReadOnlyList<string> paths)
    {
        var list = Encoding.Unicode.GetBytes(string.Join('\0', paths) + "\0\0");
        var data = new byte[20 + list.Length];
        data[0] = 20;
        data[16] = 1;
        list.CopyTo(data, 20);
        return data;
    }
}
