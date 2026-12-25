using System.Text;

namespace OddClipboard.Platform.Linux;

/// <summary>Translates between what X and Wayland call the forms of a copy, and ours. It touches no clipboard itself.</summary>
internal static class LinuxFormats
{
    public const string Own = "application/x-oddclipboard", Hint = "x-kde-passwordManagerHint", System = "linux";
    private const string GnomeFiles = "x-special/gnome-copied-files", KdeCut = "application/x-kde-cutselection";
    private static readonly string[] TextNames = ["text/plain;charset=utf-8", "UTF8_STRING", "text/plain;charset=UTF-8", "text/plain", "TEXT", "STRING"];
    private static readonly string[] RtfNames = ["text/rtf", "application/rtf", "text/richtext"];
    private static readonly HashSet<string> Kept = ["chromium/x-web-custom-data", "chromium/x-internal-source-rfh-token", "text/_moz_htmlcontext", "text/_moz_htmlinfo", "application/x-openoffice-embed-source-xml;windows_formatname=\"Star Embed Source (XML)\"", "text/csv"];

    /// <summary>Firefox marks what comes from a password field, too. Only this one word means secret.</summary>
    public static bool IsSecret(IReadOnlyList<string> names, Func<string, byte[]?> get) =>
        names.Contains(Hint) && get(Hint) is var hint && (hint is null || Encoding.UTF8.GetString(hint).Trim('\0', ' ', '\n').Equals("secret", StringComparison.OrdinalIgnoreCase));

    /// <param name="get">Null when it can't be read or is too large.</param>
    public static ClipContent Read(IReadOnlyList<string> names, Func<string, byte[]?> get, long largest)
    {
        var formats = new List<ClipFormat>();
        long left = largest;
        void Keep(string name, byte[]? data)
        {
            if (data is not { Length: > 0 } || data.Length > left)
                return;
            left -= data.Length;
            formats.Add(new ClipFormat(name, data));
        }

        bool hasFiles = false;
        string? list = names.Contains(ClipFormats.Files) ? ClipFormats.Files : names.Contains(GnomeFiles) ? GnomeFiles : null;
        if (list is not null && get(list) is { } addresses)
        {
            // GNOME's own form starts with "copy" or "cut".
            var paths = FileLists.Parse(Encoding.UTF8.GetString(addresses));
            // A link from a browser comes in this form, too, and is no file.
            hasFiles = paths.Count > 0;
            if (hasFiles)
                Keep(ClipFormats.Files, Encoding.UTF8.GetBytes(string.Join("\n", paths.Select(FileLists.ToAddress))));
        }

        bool hasText = false;
        if (TextNames.FirstOrDefault(names.Contains) is { } text && get(text) is { } letters)
        {
            var plain = letters.AsSpan().TrimEnd((byte)0).ToArray();
            // The oldest form is not Unicode.
            if (text is "STRING")
                plain = Encoding.UTF8.GetBytes(Encoding.Latin1.GetString(plain));
            hasText = plain.Length > 0;
            Keep(ClipFormats.Text, plain);
        }

        if (names.Contains(ClipFormats.Html) && get(ClipFormats.Html) is { } html)
            Keep(ClipFormats.Html, ReadHtml(html));
        if (RtfNames.FirstOrDefault(names.Contains) is { } rtf)
            Keep(ClipFormats.Rtf, get(rtf));
        if (!hasText && !hasFiles && names.Contains(ClipFormats.Png) && get(ClipFormats.Png) is { } png && PictureFiles.TryReadSize(png, out _, out _))
            Keep(ClipFormats.Png, png);
        foreach (var name in names.Distinct())
            if (Kept.Contains(name) && formats.Count > 0)
                Keep(ClipFormats.Native(System, name), get(name));
        return new ClipContent(formats);
    }

    /// <summary>Firefox writes it in UTF-16.</summary>
    private static byte[] ReadHtml(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            data = Encoding.UTF8.GetBytes(Encoding.Unicode.GetString(data, 2, (data.Length - 2) / 2 * 2));
        else if (data.Length >= 4 && data[1] == 0 && data[3] == 0)
            data = Encoding.UTF8.GetBytes(Encoding.Unicode.GetString(data, 0, data.Length / 2 * 2));
        return data.AsSpan().TrimEnd((byte)0).ToArray();
    }

    /// <summary>Everything to offer for this, by name, best first.</summary>
    public static List<(string Name, byte[] Data)> Write(ClipContent content, bool secret)
    {
        var formats = new List<(string, byte[])>();
        foreach (var format in content.Formats)
        {
            switch (format.Name)
            {
                case ClipFormats.Text:
                    AddText(format.Data);
                    break;
                case ClipFormats.Html:
                case ClipFormats.Png:
                    formats.Add((format.Name, format.Data));
                    break;
                case ClipFormats.Rtf:
                    formats.AddRange([("text/rtf", format.Data), ("application/rtf", format.Data)]);
                    break;
                case ClipFormats.Files:
                    var addresses = content.Files.Select(FileLists.ToAddress).ToList();
                    formats.Add((ClipFormats.Files, Encoding.UTF8.GetBytes(string.Concat(addresses.Select(address => address + "\r\n")))));
                    // Always a copy. Cutting was over with the first paste, and doing it again would move files unasked.
                    formats.Add((GnomeFiles, Encoding.UTF8.GetBytes("copy\n" + string.Join('\n', addresses))));
                    formats.Add((KdeCut, "0"u8.ToArray()));
                    if (!content.Has(ClipFormats.Text))
                        AddText(Encoding.UTF8.GetBytes(string.Join('\n', content.Files)));
                    break;
                default:
                    if (format.Name.StartsWith(ClipFormats.Native(System, ""), StringComparison.Ordinal))
                        formats.Add((format.Name[ClipFormats.Native(System, "").Length..], format.Data));
                    break;
            }
        }

        formats.Add((Own, "1"u8.ToArray()));
        if (secret)
            formats.Add((Hint, "secret"u8.ToArray()));
        return formats;

        void AddText(byte[] text) => formats.AddRange([("text/plain;charset=utf-8", text), ("UTF8_STRING", text), ("text/plain", text), ("STRING", Encoding.Latin1.GetBytes(Encoding.UTF8.GetString(text)))]);
    }
}
