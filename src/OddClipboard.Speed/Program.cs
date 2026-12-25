// Measures the main jobs with made-up copies in a folder of its own, and never touches a clipboard:
//   dotnet run -c Release --project src/OddClipboard.Speed -- [copies] [--before] [--json]
// With --fill <folder> it only makes a history there, for ODDCLIPBOARD_DATA.
// With --before it also measures what was done in C# before it moved to Rust.
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using OddClipboard;
using OddClipboard.Tests;

int copies = args.Select(word => int.TryParse(word, out int number) ? number : 0).FirstOrDefault(number => number > 0) is var asked and > 0 ? asked : 10_000;
if (Array.IndexOf(args, "--fill") is var fill and >= 0)
{
    using var filled = History.Open(args[fill + 1], OddClipboard.Platform.Systems.OpenKeyStore(args[fill + 1]));
    foreach (var text in MadeUp.Texts(copies))
        filled.Add(ClipContent.FromText(text), "Notes");
    return;
}

string folder = Path.Combine(Path.GetTempPath(), "oddclipboard-speed-" + Environment.ProcessId);
Directory.CreateDirectory(folder);
var results = new List<(string What, double[] Times, string Note)>();
try
{
    var key = new MemoryKeyStore();
    string home = Path.Combine(folder, "history");
    using (var history = History.Open(home, key))
        foreach (var text in MadeUp.Texts(copies))
            history.Add(ClipContent.FromText(text), "Notes");

    Measure("Open the history", 7, () => History.Open(home, key), history => history.Dispose());

    string[] queries = ["meeting thursday", "cofee", "adress berlin", "invoice 42", "zoe", "example", "xqzwvk", "gardn weekned"];
    List<SearchHit> found = [];
    Both("Search for the first time", 5, () =>
    {
        Searcher.Rest();
        var history = History.Open(home, key);
        _ = history.Entries;
        return history;
    }, history => history.Dispose(), history => found = SearcherBefore.Find(history.Entries, "meeting"), history => found = Searcher.Find(history.Entries, "meeting"), () => Finger(found));
    using (var history = History.Open(home, key))
    {
        var entries = history.Entries;
        Searcher.Find(entries, "warm");
        SearcherBefore.Find(entries, "warm");
        foreach (var query in queries)
            Both($"Search for \"{query}\"", 15, () => 0, _ => { }, _ => found = SearcherBefore.Find(entries, query), _ => found = Searcher.Find(entries, query), () => Finger(found));
        Both("Every letter of \"yesterday report\", each one", 5, () => 0, _ => { }, _ =>
        {
            for (int typed = 1; typed <= 16; typed++)
                SearcherBefore.Find(entries, "yesterday report"[..typed]);
        }, _ =>
        {
            for (int typed = 1; typed <= 16; typed++)
                Searcher.Find(entries, "yesterday report"[..typed]);
        }, divide: 16);
    }

    var picture = MadeUp.Screenshot(3840, 2160);
    byte[] bitmap = Dib.Write(picture), png = [];
    Both("4K picture: bitmap to PNG and thumbnail", 5, () => 0, _ => { }, _ =>
    {
        png = Png.Write(Dib.Read(bitmap)!);
        Png.Write(Png.Read(png)!.Shrink(640, 360));
    }, _ => png = PictureFiles.FromBitmap(bitmap)!.Value.Png, () => $"{png.Length / 1024.0 / 1024:0.0} MB");
    Both("4K picture: thumbnail of a PNG", 5, () => 0, _ => { }, _ => Png.Write(Png.Read(png)!.Shrink(640, 360)), _ => PictureFiles.Shrink(png));
    Both("4K picture: PNG to bitmap, for pasting", 5, () => 0, _ => { }, _ => Dib.Write(Png.Read(png)!), _ => PictureFiles.ToBitmap(png));
    using (var history = History.Open(Path.Combine(folder, "pictures"), key))
    {
        int number = 0;
        Both("4K picture: from the clipboard to the disk", 5, () =>
        {
            bitmap[^1000] = (byte)++number; // another picture each time
            return bitmap;
        }, _ => { }, bytes =>
        {
            var file = Png.Write(Dib.Read(bytes)!);
            history.Add(new ClipContent([new ClipFormat(ClipFormats.Png, file)]) { Small = Png.Write(Png.Read(file)!.Shrink(640, 360)) }, "Snipping");
        }, bytes =>
        {
            var (file, small) = PictureFiles.FromBitmap(bytes)!.Value;
            history.Add(new ClipContent([new ClipFormat(ClipFormats.Png, file)]) { Small = small }, "Snipping");
        });
        long id = history.Newest!.Id;
        Measure("4K picture: load it to paste", 5, () => 0, _ => { }, _ => history.Load(id));
    }

    if (args.Contains("--json"))
        Console.WriteLine(JsonSerializer.Serialize(results.Select(result => new { what = result.What, ms = Middle(result.Times), note = result.Note })));
    else
        foreach (var (what, times, note) in results)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what,-56} {Middle(times),9:0.00} ms   {times.Min(),8:0.00} to {times.Max():0.00}   {note}"));
}
finally
{
    try
    {
        Directory.Delete(folder, recursive: true);
    }
    catch (IOException) { } // after an error it is still open
}

static double Middle(double[] times) => times.Order().ElementAt(times.Length / 2);

static string Finger(List<SearchHit> hits) =>
    $"{hits.Count} found, {Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join(',', hits.Select(hit => $"{hit.Entry.Id}:{hit.Score}")))))[..8]}";

// The same work as it was in C#, and as it is in Rust now.
void Both<T>(string what, int times, Func<T> before, Action<T> after, Action<T> old, Action<T> work, Func<string>? note = null, int divide = 1)
{
    if (!args.Contains("--before"))
    {
        Measure(what, times, before, after, work, note, divide);
        return;
    }

    Measure(what + ", C#", times, before, after, old, note, divide);
    Measure(what + ", Rust", times, before, after, work, note, divide);
}

void Measure<T>(string what, int times, Func<T> before, Action<T> after, Action<T>? work = null, Func<string>? note = null, int divide = 1)
{
    var measured = new double[times];
    for (int i = -1; i < times; i++) // the first one does not count
    {
        T thing = default!;
        if (work is not null)
            thing = before();
        var watch = Stopwatch.StartNew();
        if (work is null)
            thing = before();
        else
            work(thing);
        if (i >= 0)
            measured[i] = watch.Elapsed.TotalMilliseconds / divide;
        after(thing);
    }

    results.Add((what, measured, note?.Invoke() ?? ""));
}
