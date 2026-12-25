using System.Diagnostics;
using System.Runtime.InteropServices;
using OddClipboard.Tests;
using OddClipboard;
using OddClipboard.Platform;
using OddClipboard.SystemCheck;

if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
{
    Console.Error.WriteLine("This overwrites the clipboard and presses keys. It only runs on GitHub Actions.");
    return 2;
}

var folder = Directory.CreateTempSubdirectory("oddclipboard-check-").FullName;
var settings = new SettingsFile(Path.Combine(folder, "settings.json"));
Console.WriteLine("Opening the clipboard");
using var clipboard = Systems.OpenClipboard();
Console.WriteLine($"Clipboard: {clipboard.GetType().Name}. Problem: {clipboard.Problem ?? "none"}");
var keys = Systems.OpenKeyStore(folder);
using var history = History.Open(folder, keys);
Console.WriteLine($"History: {history.Start}, key: {history.KeyPlace} {(keys as OddClipboard.Platform.Linux.LinuxKeyStore)?.Problem}");
using var keeper = new Keeper(clipboard, history, settings);
Recorded? last = null;
int seen = 0;
keeper.Recorder.Done += (what, _) => { last = what; Interlocked.Increment(ref seen); };
keeper.Failed += ex => Console.WriteLine("  failed: " + ex);
keeper.Start();
Thread.Sleep(1000);

int failed = 0;
void Check(string name, Action test)
{
    var time = Stopwatch.StartNew();
    try
    {
        test();
        Console.WriteLine($"ok    {name} ({time.ElapsedMilliseconds} ms)");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FAIL  {name}: {ex.GetType().Name} {ex.Message}");
        Console.WriteLine($"::error::{name}: {ex.Message}");
    }
}

void Must(bool isTrue, string what)
{
    if (!isTrue)
        throw new InvalidOperationException(what);
}

void WaitFor(Func<bool> done, string what, int seconds = 10)
{
    var time = Stopwatch.StartNew();
    while (!done())
    {
        if (time.Elapsed.TotalSeconds > seconds)
            throw new TimeoutException($"{what}. Last: {last}, newest: {history.Newest?.Kind} {TextRules.OneLine(history.Newest?.Text ?? "", 60)}");
        Thread.Sleep(20);
    }
}

const string words = "Zoë bought 3 € of 茶 👋🏽 שלום\nsecond line";
Check("a key that is kept by the system is there again", () =>
{
    var store = Systems.OpenKeyStore(folder);
    Must(store.Load() is { Length: 32 }, "no key");
});
Check("text from another program", () =>
{
    Outside.CopyText(words);
    WaitFor(() => history.Newest?.Text == words, "it did not arrive");
});
Check("formatted text", () =>
{
    Outside.CopyHtml("<b>Bold</b> words", "Bold words");
    WaitFor(() => history.Newest?.Formats.Contains(ClipFormats.Html) == true, "no HTML");
    Must(history.Load(history.Newest!.Id)!.Html!.Contains("<b>Bold</b> words"), "other HTML: " + history.Load(history.Newest.Id)!.Html);
});
Check("a picture", () =>
{
    // 3 × 2 pixels, made by hand.
    var png = Png.Write(new Picture(3, 2, [0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255]));
    Outside.CopyPicture(png);
    WaitFor(() => history.Newest?.Kind == ClipKind.Image, "no picture");
    Must((history.Newest!.Width, history.Newest.Height) == (3, 2), $"{history.Newest.Width} × {history.Newest.Height}");
    var back = Png.Read(history.Load(history.Newest.Id)!.Get(ClipFormats.Png)!);
    Must(back is not null && back.Pixels.Take(4).SequenceEqual(new byte[] { 0, 0, 255, 255 }), "other colors");
});
string file = Path.Combine(folder, "Grüße 1 & 2.txt");
File.WriteAllText(file, "x");
Check("a file with an odd name", () =>
{
    Outside.CopyFile(file);
    WaitFor(() => history.Newest?.Kind == ClipKind.Files, "no file");
    string path = history.Load(history.Newest!.Id)!.Files.Single();
    // macOS writes /private/var for /var, and ü as a u and its dots.
    Must(Path.GetFileName(path).Normalize() == Path.GetFileName(file).Normalize() && File.Exists(path), path);
});
Check("a password is never kept", () =>
{
    int before = history.Entries.Count, all = seen;
    Outside.CopySecret("hunter2-secret");
    WaitFor(() => seen > all, "nothing was seen");
    Thread.Sleep(500);
    Must(last == Recorded.MarkedSecret, "it was " + last);
    Must(history.Entries.Count == before && !history.Entries.Any(entry => entry.Text.Contains("hunter2")), "it was kept");
});
Check("what we put there is read by another program, and not kept twice", () =>
{
    int before = history.Entries.Count;
    Must(clipboard.Write(ClipContent.FromText(words)), "not written");
    // GNOME passes on what programs of X copy, which takes a moment.
    string read = "";
    for (int attempt = 0; attempt < 5 && read != words; attempt++)
    {
        Thread.Sleep(attempt * 100);
        read = Outside.ReadText().Replace("\r\n", "\n");
    }

    Must(read == words, "other text: " + read);
    Thread.Sleep(800);
    Must(history.Entries.Count == before, "a loop");
});
Check("formatting is offered too", () =>
{
    clipboard.Write(new ClipContent([new ClipFormat(ClipFormats.Text, "Bold"u8.ToArray()), new ClipFormat(ClipFormats.Html, "<b>Bold</b>"u8.ToArray())]));
    Must(Outside.ReadFormats().Contains("html", StringComparison.OrdinalIgnoreCase), Outside.ReadFormats());
});
Check("a secret of ours is marked for other clipboard programs", () =>
{
    clipboard.Write(ClipContent.FromText("4111111111111111"), secret: true);
    string formats = Outside.ReadFormats();
    Must(formats.Contains("ExcludeClipboardContent") || formats.Contains("ConcealedType") || formats.Contains("passwordManagerHint"), formats);
});
Check("20 MB of text, in and out", () =>
{
    string large = string.Concat(Enumerable.Range(0, 1_600_000).Select(i => $"line {i % 100000:D6}\n"));
    Outside.CopyText(large);
    WaitFor(() => history.Newest?.Size > 19_000_000, "it did not arrive", 60);
    Must(history.Load(history.Newest!.Id)!.Text == large, "it is not the same");
    clipboard.Write(ClipContent.FromText(large + "end"));
    string read = Outside.ReadText().Replace("\r\n", "\n");
    Must(read == large + "end", $"{read.Length} characters came back");
});
Check("many copies in a row", () =>
{
    int all = seen;
    for (int i = 0; i < 5; i++)
        Outside.CopyText("quick " + i);
    WaitFor(() => history.Newest?.Text == "quick 4", "the last one is missing");
});
if (OperatingSystem.IsWindows())
    Check("another program holds the clipboard for a while", () =>
    {
        using var isOpen = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            for (int i = 0; i < 100 && !Win.OpenClipboard(0); i++)
                Thread.Sleep(10);
            isOpen.Set();
            Thread.Sleep(400);
            Win.CloseClipboard();
        });
        holder.Start();
        isOpen.Wait();
        Must(clipboard.Write(ClipContent.FromText("after the lock")), "it gave up");
        holder.Join();
        Must(Outside.ReadText() == "after the lock", "it is not there");
    });

var paster = Systems.OpenPaster(clipboard, settings);
if (!paster.CanPaste)
{
    // On GNOME, scripts/check/keyboard.py answers in place of the user.
    Console.WriteLine("Asking the desktop for permission to press keys");
    paster.AskForPermission();
    for (int i = 0; i < 50 && !paster.CanPaste; i++)
        Thread.Sleep(200);
}

Console.WriteLine($"Can paste: {paster.CanPaste} {(paster as OddClipboard.Platform.Linux.LinuxPaster)?.Problem}");
// On Wayland, windows of X are another world than its own.
foreach (var kind in Outside.IsWayland ? (string[])["tk", "gtk"] : ["tk"])
{
    string pasted = Path.Combine(folder, $"pasted-{kind}.txt");
    Check($"pasting into another program ({kind})", () =>
    {
        if (!paster.CanPaste)
        {
            Console.WriteLine("::warning::Pasting could not be tried: the system has not allowed it here.");
            return;
        }

        // The runner's Python has no windows on macOS.
        var program = OperatingSystem.IsMacOS()
            ? new ProcessStartInfo("swift", ["scripts/check/target.swift", pasted])
            : new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3", ["scripts/check/target.py", pasted, kind]);
        (program.UseShellExecute, program.CreateNoWindow) = (false, true);
        using var window = Process.Start(program)!;
        try
        {
            WaitFor(() => File.Exists(pasted), "the window did not open", 60);
            Thread.Sleep(1500);
            var target = paster.FindTarget();
            // A runner has questions of the system open now and then. The window takes the front back from them.
            for (int i = 0; i < 40 && OperatingSystem.IsMacOS() && target.App?.StartsWith("com.apple.", StringComparison.Ordinal) != false; i++)
            {
                using (var ask = Process.Start("killall", "UserNotificationCenter"))
                    ask.WaitForExit();
                Mac.HearNews();
                target = paster.FindTarget();
            }

            Console.WriteLine($"  target: window {target.Window}, app {target.App ?? "unknown"}, caret {target.Caret?.ToString() ?? "unknown"}");
            history.Add(ClipContent.FromText("pasted: " + words));
            var pasting = new Pasting(clipboard, paster, history, settings);
            Must(pasting.Paste([history.Newest!.Id], EnterDoes.Paste, target) == PasteResult.Pasted, "not pasted");
            WaitFor(() => File.ReadAllText(pasted).Replace("\r\n", "\n").Contains("second line"), "nothing arrived in the window");
            Console.WriteLine("  arrived: " + File.ReadAllText(pasted).ReplaceLineEndings(" / "));
        }
        finally
        {
            if (!window.HasExited)
                window.Kill();
        }
    });
}

if (OperatingSystem.IsMacOS())
    Console.WriteLine($"Memory of the check: {Environment.WorkingSet / 1_000_000} MB");
Console.WriteLine(failed == 0 ? "Everything works." : $"{failed} failed.");
return failed == 0 ? 0 : 1;

internal static class Mac
{
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] private static extern int CFRunLoopRunInMode(nint mode, double seconds, byte once);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] private static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);

    /// <summary>Which program is in front is told to the main thread, and only while it listens. The app always does.</summary>
    public static void HearNews() => CFRunLoopRunInMode(CFStringCreateWithCString(0, "kCFRunLoopDefaultMode", 0x08000100), 0.5, 0);
}

internal static class Win
{
    [DllImport("user32", SetLastError = true)] public static extern bool OpenClipboard(nint window);
    [DllImport("user32")] public static extern bool CloseClipboard();
}
