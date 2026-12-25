// Measures the main jobs with made-up copies in a folder of its own, and never touches a clipboard:
//   dotnet run -c Release --project src/OddClipboard.Speed -- [copies] [--json]
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using OddClipboard;
using OddClipboard.Tests;

int copies = args.Select(word => int.TryParse(word, out int number) ? number : 0).FirstOrDefault(number => number > 0) is var asked and > 0 ? asked : 10_000;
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
    var fingerprint = "";
    Measure("Search for the first time", 5, () =>
    {
        var history = History.Open(home, key);
        _ = history.Entries;
        return history;
    }, history => history.Dispose(), history => fingerprint = Finger(Searcher.Find(history.Entries, "meeting")));
    using (var history = History.Open(home, key))
    {
        var entries = history.Entries;
        Searcher.Find(entries, "warm");
        foreach (var query in queries)
            Measure($"Search for \"{query}\"", 15, () => 0, _ => { }, _ => fingerprint = Finger(Searcher.Find(entries, query)), () => fingerprint);
        int typed = 0;
        Measure("Every letter of \"yesterday report\", each one", 5, () => 0, _ => { }, _ =>
        {
            for (typed = 1; typed <= 16; typed++)
                Searcher.Find(entries, "yesterday report"[..typed]);
        }, divide: 16);
    }

    var picture = MadeUp.Screenshot(3840, 2160);
    byte[] bitmap = Dib.Write(picture), png = [];
    Measure("4K picture: read the bitmap", 5, () => 0, _ => { }, _ => Dib.Read(bitmap));
    Measure("4K picture: write the PNG", 5, () => 0, _ => { }, _ => png = Png.Write(picture), () => $"{png.Length / 1024.0 / 1024:0.0} MB");
    Measure("4K picture: read the PNG", 5, () => 0, _ => { }, _ => Png.Read(png));
    Measure("4K picture: make it small", 5, () => 0, _ => { }, _ => picture.Shrink(640, 360));
    using (var history = History.Open(Path.Combine(folder, "pictures"), key))
    {
        int number = 0;
        Measure("4K picture: from the clipboard to the disk", 5, () =>
        {
            bitmap[^1000] = (byte)++number; // another picture each time
            return bitmap;
        }, _ => { }, bytes => history.Add(new ClipContent([new ClipFormat(ClipFormats.Png, Png.Write(Dib.Read(bytes)!))]), "Snipping"));
        long id = history.Newest!.Id;
        Measure("4K picture: load it to paste", 5, () => 0, _ => { }, _ => history.Load(id));
    }

    if (args.Contains("--json"))
        Console.WriteLine(JsonSerializer.Serialize(results.Select(result => new { what = result.What, ms = Middle(result.Times), note = result.Note })));
    else
        foreach (var (what, times, note) in results)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what,-48} {Middle(times),9:0.00} ms   {times.Min(),8:0.00} to {times.Max():0.00}   {note}"));
}
finally
{
    Directory.Delete(folder, recursive: true);
}

static double Middle(double[] times) => times.Order().ElementAt(times.Length / 2);

static string Finger(List<SearchHit> hits) =>
    $"{hits.Count} found, {Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join(',', hits.Select(hit => $"{hit.Entry.Id}:{hit.Score}")))))[..8]}";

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
