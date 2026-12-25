using System.IO;
using OddSnap.Services;

namespace OddClipboard.UI;

/// <summary>How a copy is described in a list.</summary>
internal static class EntryLook
{
    /// <summary>The characters of Segoe Fluent Icons. On Linux and macOS they come from Fonts/Icons.ttf of the toolkit.</summary>
    public static string GlyphOf(ClipEntry entry) => entry switch
    {
        { IsSensitive: true } => "\uE72E",
        { IsSnippet: true } => "\uE70B",
        { Kind: ClipKind.Link } => "\uE71B",
        { Kind: ClipKind.Image } => "\uE91B",
        { Kind: ClipKind.Files } => "\uE8B7",
        { Kind: ClipKind.Color } => "\uE790",
        _ => "\uE8D2"
    };

    /// <summary>The first line in the list.</summary>
    public static string TitleOf(ClipEntry entry)
    {
        if (entry.Title is { Length: > 0 } title)
            return title;
        if (entry.IsSensitive)
            return Hidden(entry.Text);
        return entry.Kind switch
        {
            ClipKind.Image => entry.PictureText is { Length: > 0 } text ? TextRules.OneLine(text, 120) : Parts.T("Picture"),
            ClipKind.Files => FilesTitle(entry.Text),
            ClipKind.Link when entry.PageTitle is { Length: > 0 } page => page,
            _ => entry.Line.Length > 0 ? entry.Line : Parts.T("Only spaces")
        };
    }

    /// <summary>Only the last letters, as on a receipt: enough to tell two cards apart. Nothing of a password.</summary>
    internal static string Hidden(string text)
    {
        var letters = text.Trim();
        return "••••••••" + (SecretFinder.Find(letters) is SecretKind.CardNumber or SecretKind.AccessKey ? letters[^4..] : "");
    }

    private static string FilesTitle(string text)
    {
        var paths = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (paths.Length == 0)
            return Parts.T("Files");
        // Paths of the other systems too, in a history that moved.
        var names = paths.Select(path => path.TrimEnd('/', '\\') is var trimmed && trimmed.LastIndexOfAny(['/', '\\']) is >= 0 and var at && at < trimmed.Length - 1 ? trimmed[(at + 1)..] : path);
        return string.Join(", ", names.Take(5));
    }

    /// <summary>The small line below it: when, from where, and what it is.</summary>
    public static string DetailsOf(ClipEntry entry, DateTime now)
    {
        var parts = new List<string>();
        if (!entry.IsSnippet)
        {
            parts.Add(Ago(entry.Copied, now));
            if (entry.SourceApp is { Length: > 0 } app)
                parts.Add(AppName(app));
            if (entry is { Kind: ClipKind.Link, PageTitle.Length: > 0 } or { Kind: ClipKind.Link, Title.Length: > 0 } && Uri.TryCreate(TextRules.WebAddress(entry.Text), UriKind.Absolute, out var address))
                parts.Add(address.IdnHost.StartsWith("www.", StringComparison.Ordinal) ? address.IdnHost[4..] : address.IdnHost);
            if (entry.Kind == ClipKind.Image && entry.Width > 0)
                parts.Add($"{entry.Width} × {entry.Height}");
            else if (entry.Kind == ClipKind.Files && entry.Text.AsSpan().Trim().Count('\n') is > 0 and var more)
                parts.Add(Parts.Count(more + 1, "1 file", "{0} files"));
            else if (entry.Kind == ClipKind.Text && entry.IsCut)
                parts.Add(OddSnap.Helpers.FileSizes.Format(entry.Size)); // only the start of it is known here
            else if (entry.Kind == ClipKind.Text && entry.Text.AsSpan().Trim().Count('\n') is > 0 and var lines)
                parts.Add(Parts.Count(lines + 1, "1 line", "{0} lines"));
            if (entry.IsSensitive)
                parts.Add(Parts.T("Gone soon"));
        }

        if (entry.Group is { Length: > 0 } group)
            parts.Add(group);
        if (entry.IsSnippet && entry.Key != 0)
            parts.Add(OddSnap.Helpers.HotkeyFormatter.Format(entry.KeyModifiers, entry.Key));
        // Last, because it is what may be cut off.
        if (entry.IsSnippet)
            parts.Add(TextRules.OneLine(entry.Text, 80));
        return string.Join("  ·  ", parts.Where(part => part.Length > 0));
    }

    internal static string Ago(DateTime copied, DateTime now)
    {
        var passed = now.ToUniversalTime() - copied.ToUniversalTime();
        var local = copied.ToLocalTime();
        if (passed < TimeSpan.FromMinutes(1))
            return Parts.T("Just now");
        if (passed < TimeSpan.FromHours(1))
            return Parts.Count((int)passed.TotalMinutes, "1 minute ago", "{0} minutes ago");
        if (local.Date == now.ToLocalTime().Date)
            return local.ToString("t", LocalizationService.CurrentCulture);
        if (local.Date == now.ToLocalTime().Date.AddDays(-1))
            return Parts.T("Yesterday") + " " + local.ToString("t", LocalizationService.CurrentCulture);
        return local.ToString(local.Year == now.ToLocalTime().Year ? "M" : "d", LocalizationService.CurrentCulture);
    }

    /// <summary>"firefox.exe" and "org.mozilla.firefox" are names for computers.</summary>
    private static readonly Dictionary<string, string> KnownAs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["oddclipboard"] = "OddClipboard", ["oddsnap"] = "OddSnap", ["msedge"] = "Edge", ["winword"] = "Word", ["powerpnt"] = "PowerPoint", ["olk"] = "Outlook", ["onenote"] = "OneNote",
        ["ms-teams"] = "Teams", ["code"] = "VS Code", ["devenv"] = "Visual Studio", ["windowsterminal"] = "Terminal", ["cmd"] = "Command Prompt", ["pwsh"] = "PowerShell", ["powershell"] = "PowerShell",
        ["explorer"] = "File Explorer", ["snippingtool"] = "Snipping Tool", ["mspaint"] = "Paint", ["acrord32"] = "Acrobat Reader", ["soffice.bin"] = "LibreOffice", ["sublime_text"] = "Sublime Text",
        ["datagrip64"] = "DataGrip", ["idea64"] = "IntelliJ IDEA", ["pycharm64"] = "PyCharm", ["webstorm64"] = "WebStorm", ["rider64"] = "Rider", ["whatsapp.root"] = "WhatsApp", ["libreoffice-writer"] = "LibreOffice Writer",
        ["gnome-terminal-server"] = "Terminal", ["org.gnome.nautilus"] = "Files", ["vlc"] = "VLC", ["gimp"] = "GIMP"
    };

    internal static string AppName(string app)
    {
        var name = app.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? app[..^4] : app;
        if (name.Count(letter => letter == '.') >= 2 && !name.Contains(' '))
            name = name[(name.LastIndexOf('.') + 1)..];
        name = Path.GetFileName(name) is { Length: > 0 } last ? last : name;
        if (KnownAs.GetValueOrDefault(name) is { } known)
            return known;
        if (name.Length > 4 && name.All(char.IsUpper)) // OUTLOOK.EXE
            name = name[0] + name[1..].ToLowerInvariant();
        return name.Length > 0 && char.IsLower(name[0]) ? char.ToUpper(name[0], LocalizationService.CurrentCulture) + name[1..] : name;
    }

    /// <summary>What a screen reader says.</summary>
    public static string SpokenOf(ClipEntry entry, DateTime now)
    {
        string kind = Parts.T(entry switch
        {
            { IsSensitive: true } => "Hidden",
            { IsSnippet: true } => "Snippet",
            { Kind: ClipKind.Link } => "Link",
            { Kind: ClipKind.Image } => "Picture",
            { Kind: ClipKind.Files } => "Files",
            { Kind: ClipKind.Color } => "Color",
            _ => "Text"
        });
        return $"{kind}: {TitleOf(entry)}, {DetailsOf(entry, now)}{(entry.IsPinned ? ", " + Parts.T("Pinned") : "")}";
    }
}
