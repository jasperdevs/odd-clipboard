namespace OddClipboard;

/// <summary>Adds the copies of a file to the history: of one that was saved here, or of Ditto or Maccy.</summary>
public static class HistoryFile
{
    /// <param name="Count">How many copies were in it.</param>
    /// <param name="New">How many of them were not here yet.</param>
    /// <param name="Secrets">How many stayed out, because they look like a password or a card number.</param>
    /// <param name="IsWhole">False when the end of the file is missing.</param>
    /// <param name="IsRoomier">The limits of the history are higher now.</param>
    public sealed record Added(int Count, int New, int Secrets, bool IsWhole, bool IsRoomier);

    /// <param name="password">For a file of OddClipboard. The others have none.</param>
    public static Added Add(History history, SettingsFile settings, string path, string? password)
    {
        // Whoever brings a history of years wants to keep it. Nothing may go before the limits are high enough.
        using var hold = history.Hold();
        int before = history.Entries.Count, secrets = 0, count;
        bool isWhole = true;
        if (OtherHistories.IsOne(path))
            count = OtherHistories.Import(history, path, out secrets);
        else
        {
            using var file = File.OpenRead(path);
            (count, isWhole) = HistoryBackup.Import(history, file, password ?? "");
        }

        return new Added(count, Math.Max(0, history.Entries.Count - before), secrets, isWhole, MakeRoom(history, settings));
    }

    /// <summary>Raises the limits that would delete something now. Never lowers one.</summary>
    private static bool MakeRoom(History history, SettingsFile settings)
    {
        var copies = history.Entries.Where(entry => !History.IsKept(entry)).ToList();
        if (copies.Count == 0)
            return false;
        var now = settings.Current;
        double megabytes = copies.Sum(entry => (double)entry.Size) / (1024 * 1024), days = (DateTime.UtcNow - copies.Min(entry => entry.Copied)).TotalDays;
        // Some more than needed, so that the next copies don't push out the first ones.
        int items = Next(now.KeepItems, copies.Count, 5000, 20_000), space = Next(now.KeepMegabytes, megabytes, 2048, 10_240);
        // A copy only gets older, so any other limit would delete it a little later.
        int age = now.KeepDays > 0 && days > now.KeepDays * 0.75 ? 0 : now.KeepDays;
        if ((items, age, space) == (now.KeepItems, now.KeepDays, now.KeepMegabytes))
            return false;
        return settings.Change(all => (all.KeepItems, all.KeepDays, all.KeepMegabytes) = (items, age, space));

        static int Next(int limit, double needed, params int[] steps) => limit == 0 || needed <= limit * 0.9 ? limit : steps.FirstOrDefault(step => step > limit && step >= needed * 1.25);
    }
}
