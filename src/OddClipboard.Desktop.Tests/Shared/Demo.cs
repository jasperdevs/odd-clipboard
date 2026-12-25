using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using OddClipboard.Platform;
using OddClipboard.Services;
using OddClipboard.UI;
using OddSnap.UI;

namespace OddClipboard.WindowTests;

/// <summary>A made-up history, and every window with it. The clipboard, the disk and the shortcuts of the computer are not used.</summary>
internal static class Demo
{
    public static readonly string[] Windows = ["Clipboard", "ClipboardSearch", "ClipboardMarked", "ClipboardNothing", "ClipboardEmpty", "ClipboardLarge", "ClipboardLargePicture", "ClipboardLargeColor", "ClipboardLargeLink", "ClipboardLargeCode", "ClipboardLargeFiles", "ClipboardLargeWords", "ClipboardLargeWide", "ClipboardLargeKind", "ClipboardLargeMenu", "ClipboardLargeTypo", "HistoryEnd", "GeneralShortcuts", "GeneralPasting", "ClipboardPinned", "Blanks", "Queue", "Edit", "Snippet", "Ask", "Message", "News", "Question",
        "Setup", "SetupTry", "Rule", "Password", "General", "GeneralAll", "History", "Privacy", "HistoryAll", "PrivacyAll", "Snippets", "About", "AboutAll", "SettingsNarrow"];

    /// <summary>What the app is called that shows folders.</summary>
    public static string FilesApp = "explorer.exe";

    /// <summary>For the settings of all of them, and gone afterwards.</summary>
    private static readonly string Folder = Directory.CreateTempSubdirectory("oddclipboard-demo-").FullName;
    private static int _count;

    static Demo() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        try { Directory.Delete(Folder, true); }
        catch (IOException) { }
    };

    public static Running Start(bool empty = false, Action<Settings>? change = null)
    {
        var settings = new SettingsFile(Path.Combine(Directory.CreateDirectory(Path.Combine(Folder, $"{++_count}")).FullName, "settings.json"));
        settings.Change(all =>
        {
            (all.OpenModifiers, all.OpenKey) = OddSnap.Helpers.HotkeyFormatter.IsMacStyle ? (Shortcuts.Control | Shortcuts.Shift, Shortcuts.V) : Shortcuts.Usual;
            all.IsSetUp = true;
            all.LeftOutApps.AddRange([OddSnap.Helpers.HotkeyFormatter.IsMacStyle ? "com.example.bank" : "bank.exe"]);
            change?.Invoke(all);
        });
        var history = OddClipboard.History.InMemory();
        if (!empty)
            Fill(history);
        var clipboard = new StandInClipboard();
        return Running.WithoutSystem(settings, history, clipboard, new StandInPaster());
    }

    private static void Fill(OddClipboard.History history)
    {
        var now = DateTime.UtcNow;
        void Add(ClipContent content, string app, TimeSpan ago, bool pin = false, string? group = null, bool secret = false, string? words = null)
        {
            var entry = history.Add(content, app, secret)!;
            if (words is not null)
                history.SetPictureText(entry.Id, words);
            if (pin)
                history.SetPinned(entry.Id, true);
            if (group is not null)
                history.SetGroup(entry.Id, group);
            typeof(ClipEntry).GetProperty(nameof(ClipEntry.Copied))!.SetValue(history.Find(entry.Id), now - ago);
        }

        ClipContent Rich(string text, string html) => new([new ClipFormat(ClipFormats.Text, Encoding.UTF8.GetBytes(text)), new ClipFormat(ClipFormats.Html, Encoding.UTF8.GetBytes(html))]);
        history.AddSnippet("Address", "Lindenstraße 12\n10969 Berlin", "Personal");
        history.AddSnippet("Thanks for the report", "Thank you for the report. I can see it here too, and will write again once it is fixed.\n\n{date}", "Support");
        history.AddSnippet("Reply", "Dear {ask:Name},\n\nthank you for your message. I will be back on {ask:Day=Monday}.", "Support", (3, 'R'));
        history.AddSnippet("", "git log --oneline --graph --all", null);
        Add(ClipContent.FromText("SELECT name, city FROM customers WHERE city = 'Utrecht' ORDER BY name;"), "datagrip64.exe", TimeSpan.FromDays(9));
        Add(ClipContent.FromFiles([Path.Combine(Path.GetTempPath(), "Quarterly report.pdf")]), FilesApp, TimeSpan.FromDays(3));
        Add(new ClipContent([new ClipFormat(ClipFormats.Png, Receipt())]), "OddSnap.exe", TimeSpan.FromDays(1), words: "Corner Cafe 2 Coffee 7.00 1 Croissant 2.80 Total 9.80 Thank you");
        Add(ClipContent.FromText("4111 1111 1111 1111"), "firefox.exe", TimeSpan.FromHours(7), secret: true);
        Add(ClipContent.FromText("こんにちは。明日の会議は十時からです。"), "Teams.exe", TimeSpan.FromHours(5));
        Add(ClipContent.FromText("#0A7D45"), "Figma.exe", TimeSpan.FromHours(2), group: "Design");
        Add(ClipContent.FromFiles(new[] { "Beach.jpg", "Harbour.jpg", "Market.jpg" }.Select(name => Path.Combine(Path.GetTempPath(), name))), FilesApp, TimeSpan.FromMinutes(48));
        Add(Rich("Meeting on Thursday at 10:00, room 4. Please bring the numbers for the last quarter, and the plan for the next one.", "<b>Meeting on Thursday</b> at 10:00, room 4."), "OUTLOOK.EXE", TimeSpan.FromMinutes(26), pin: true);
        Add(new ClipContent([new ClipFormat(ClipFormats.Png, Landscape())]), "chrome.exe", TimeSpan.FromMinutes(12));
        Add(new ClipContent([new ClipFormat(ClipFormats.Text, "https://en.wikipedia.org/wiki/Clipboard_(computing)"u8.ToArray()),
            new ClipFormat(ClipFormats.Html, "<a href=\"https://en.wikipedia.org/wiki/Clipboard_(computing)\">Clipboard (computing) - Wikipedia</a>"u8.ToArray())]), "chrome.exe", TimeSpan.FromMinutes(4));
        Add(ClipContent.FromText("def greet(name):\n    print(f\"Hello, {name}!\")"), "Code.exe", TimeSpan.FromMinutes(1));
        Add(ClipContent.FromText("See you at half past seven!"), "WhatsApp.exe", TimeSpan.FromSeconds(8));
    }

    public static Window Open(string name, Running running)
    {
        Window window;
        switch (name)
        {
            case var _ when name is "Clipboard" or "ClipboardSearch" or "ClipboardMarked" or "ClipboardNothing" or "ClipboardEmpty" or "ClipboardPinned" || name.StartsWith("ClipboardLarge", StringComparison.Ordinal):
                if (name.StartsWith("ClipboardLarge", StringComparison.Ordinal))
                    running.Settings.Change(all => all.ShowPreview = true);
                if (name == "ClipboardPinned")
                    running.Settings.Change(all => all.PinnedFirst = true);
                var picker = new PickerWindow(running) { StaysOpen = true };
                picker.Open(new PasteTarget(0, "Notes", (500, 200, 2, 20)));
                if (name is "ClipboardSearch" or "ClipboardLargeWords")
                    picker.TypeForPicture("cofee");
                else if (name == "ClipboardLargeTypo")
                    picker.TypeForPicture("meating");
                else if (name == "ClipboardNothing")
                    picker.TypeForPicture("zebra crossing");
                else if (name == "ClipboardMarked")
                    picker.MarkForPicture(3);
                else if (name == "ClipboardLargeWide")
                {
                    (picker.Width, picker.Height) = (800, OddSnap.Helpers.HotkeyFormatter.IsMacStyle ? 566 : 634);
                    picker.SelectForPicture(ClipKind.Image, "");
                }
                else if (name == "ClipboardLargeKind")
                    picker.FilterForPicture(PickerFilter.Pictures);
                else if (name == "ClipboardLargeMenu")
                {
                    picker.SelectForPicture(ClipKind.Text, "Meeting");
                    picker.MenuForPicture("Change and paste");
                }
                else if (name["Clipboard".Length..] is "LargePicture" or "LargeColor" or "LargeLink" or "LargeCode" or "LargeFiles")
                    picker.SelectForPicture(name["ClipboardLarge".Length..] switch { "Picture" => ClipKind.Image, "Color" => ClipKind.Color, "Link" => ClipKind.Link, "Files" => ClipKind.Files, _ => ClipKind.Text }, name.EndsWith("Code", StringComparison.Ordinal) ? "def " : "");
                return picker;
            case "Edit":
                var entry = running.History.Copies.First(one => one.Text.StartsWith("def", StringComparison.Ordinal));
                window = new EditWindow(running, entry, running.History.Load(entry.Id)!.Text!, new PasteTarget(0, "Notes", null));
                break;
            case "Snippet":
                var snippet = running.History.Entries.First(one => one.Title == "Thanks for the report");
                window = new EditWindow(running, snippet, running.History.Load(snippet.Id)!.Text!, null, isSnippet: true);
                break;
            case "Rule":
                window = new RuleWindow(running, new CopyRule { Find = @"order (\d+)", IsPattern = true, Does = RuleDoes.Replace, With = "https://shop.example/$1" });
                break;
            case "Password":
                window = new PasswordWindow("Share with your other computers", "Choose a password. Your other computers need the same one.", "Share", twice: true);
                break;
            case "Blanks":
                window = new BlanksWindow("Reply", [new Blank("Name", "Sam"), new Blank("Day", "Monday")], _ => { });
                break;
            case "Queue":
                window = new MessageWindow("2 copies left", OddSnap.Helpers.HotkeyFormatter.Shown("Ctrl+V") + " pastes this next:\n10969 Berlin", "Stop", () => { }, stays: true);
                break;
            case "Ask":
                window = new AskWindow("New group", "Its name", "Summer trip");
                break;
            case "Message":
                window = new MessageWindow("OddClipboard is running", "Press the shortcut to see what you copied.", "Settings", () => { });
                break;
            case "News":
                window = new OddClipboard.UI.WhatsNewWindow([new ReleaseNote("New", IsHeading: true), new ReleaseNote("finds pictures by the words in them.", "Search"), new ReleaseNote("Fixed", IsHeading: true), new ReleaseNote("Long texts open faster.")], () => { });
                break;
            case "Question":
                window = (Window)Activator.CreateInstance(typeof(ThemedConfirmDialog), BindingFlags.Instance | BindingFlags.NonPublic, null, ["Delete the history?", "Everything you copied is deleted for good. What you pinned and your snippets stay.", "Delete", "Cancel", true], null)!;
                break;
            case "Setup" or "SetupTry":
                var setup = new SetupWindow(running);
                setup.Show(name == "SetupTry" ? 1 : 0);
                window = setup;
                break;
            default:
                var settings = new SettingsWindow(running);
                settings.OpenPage(name.Replace("All", "").Replace("End", "").Replace("Shortcuts", "").Replace("Pasting", "").ToLowerInvariant());
                if (name == "SettingsNarrow")
                    settings.Width = 560;
                if (name.EndsWith("All", StringComparison.Ordinal))
                    settings.Loaded += (_, _) => settings.Height = 1056; // everything that is on it
                if (name is "HistoryEnd" or "GeneralShortcuts" or "GeneralPasting")
                    settings.Loaded += (_, _) => settings.ScrollForPicture(name switch { "HistoryEnd" => "Your own rules", "GeneralPasting" => "Pasting", _ => "Clipboard window" });
                window = settings;
                break;
        }

        if (!window.IsVisible)
            window.Show();
        return window;
    }

    // Pictures

    private static byte[] Draw(int width, int height, Action<Graphics> draw)
    {
        using var picture = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(picture))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            draw(graphics);
        }

        using var stream = new MemoryStream();
        picture.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static byte[] Landscape() => Draw(960, 540, graphics =>
    {
        graphics.Clear(Color.FromArgb(0xFF, 0xD9, 0xA0));
        void Fill(int color, params PointF[] shape)
        {
            using var brush = new SolidBrush(Color.FromArgb(unchecked((int)0xFF000000 | color)));
            graphics.FillPolygon(brush, shape);
        }

        using (var sun = new SolidBrush(Color.FromArgb(0xFF, 0xF4, 0xD6)))
            graphics.FillEllipse(sun, 620, 90, 130, 130);
        Fill(0xE0986E, new(0, 340), new(210, 170), new(400, 330), new(590, 210), new(800, 350), new(960, 270), new(960, 540), new(0, 540));
        Fill(0x8C5A5E, new(0, 420), new(180, 300), new(420, 430), new(690, 320), new(960, 440), new(960, 540), new(0, 540));
        Fill(0x3E3A54, new(0, 500), new(300, 410), new(560, 490), new(820, 420), new(960, 470), new(960, 540), new(0, 540));
    });

    private static byte[] Receipt() => Draw(640, 480, graphics =>
    {
        graphics.Clear(Color.FromArgb(0xE9, 0xE6, 0xDF));
        using var paper = new SolidBrush(Color.White);
        using var ink = new SolidBrush(Color.FromArgb(0x22, 0x22, 0x22));
        graphics.FillRectangle(paper, 150, 24, 340, 432);
        using var large = new Font("Arial", 26, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
        using var normal = new Font("Arial", 20, System.Drawing.FontStyle.Regular, GraphicsUnit.Pixel);
        float y = 60;
        foreach (var (left, right, font) in ((string, string, Font)[])[("Corner Cafe", "", large), ("2 Coffee", "7.00", normal), ("1 Croissant", "2.80", normal), ("Total", "9.80", large), ("Thank you!", "", normal)])
        {
            graphics.DrawString(left, font, ink, 180, y);
            if (right.Length > 0)
                graphics.DrawString(right, font, ink, 390, y);
            y += 64;
        }
    });
}
