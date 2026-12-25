using System.Globalization;

namespace OddClipboard.Commands;

/// <summary>One setting with its name on the command line, what it means, and what can be written for it.</summary>
public sealed record SettingName(string Name, string About, string Values, Func<Settings, string> Get, Func<Settings, string, bool> Set, string Property)
{
    /// <summary>As it goes into JSON: a number, true or false, or a text.</summary>
    public bool IsText { get; init; }

    public static IReadOnlyList<SettingName> All { get; } =
    [
        OnOff("start-with-system", "Start when you sign in", nameof(Settings.StartWithSystem), all => all.StartWithSystem, (all, on) => all.StartWithSystem = on),
        OnOff("terminal", "Use in the terminal", nameof(Settings.CommandInTerminal), all => all.CommandInTerminal, (all, on) => all.CommandInTerminal = on),
        Text("language", "The language, or auto for that of the system", "auto, en", nameof(Settings.Language), all => all.Language, (all, text) =>
        {
            all.Language = text;
            return text == "auto" || text.Length is >= 2 and <= 10 && text.All(letter => char.IsAsciiLetter(letter) || letter == '-');
        }),
        new("size", "Size of the text and everything else, in percent", "80 to 140", all => (all.UiScale * 100).ToString("0", CultureInfo.InvariantCulture), (all, text) =>
        {
            if (!ReadNumber(text.TrimEnd('%'), 80, 140, out int percent))
                return false;
            all.UiScale = percent / 100.0;
            return true;
        }, nameof(Settings.UiScale)),
        OnOff("animations", "Movement and fades", nameof(Settings.Animations), all => all.Animations, (all, on) => all.Animations = on),
        Shortcut("open-shortcut", "Opens the clipboard", nameof(Settings.OpenKey), all => (all.OpenModifiers, all.OpenKey), (all, keys) => (all.OpenModifiers, all.OpenKey) = keys),
        Shortcut("plain-shortcut", "Pastes your last copy as plain text", nameof(Settings.PlainKey), all => (all.PlainModifiers, all.PlainKey), (all, keys) => (all.PlainModifiers, all.PlainKey) = keys),
        Shortcut("previous-shortcut", "Pastes the copy before the last, and an older one each time", nameof(Settings.PreviousKey), all => (all.PreviousModifiers, all.PreviousKey), (all, keys) => (all.PreviousModifiers, all.PreviousKey) = keys),
        Choice("opens-at", "Where the window opens", nameof(Settings.Place), all => all.Place, (all, value) => all.Place = value, ("text", PopupPlace.Text), ("pointer", PopupPlace.Mouse), ("center", PopupPlace.Center)),
        Choice("enter", "What Enter does with the copy you choose", nameof(Settings.Enter), all => all.Enter, (all, value) => all.Enter = value, ("paste", EnterDoes.Paste), ("paste-plain", EnterDoes.PastePlain), ("copy", EnterDoes.Copy)),
        OnOff("numbers-paste", "1 to 9 paste the newest copies while the search box is empty", nameof(Settings.NumbersPaste), all => all.NumbersPaste, (all, on) => all.NumbersPaste = on),
        OnOff("move-pasted-up", "Move what you paste to the top", nameof(Settings.MovePastedUp), all => all.MovePastedUp, (all, on) => all.MovePastedUp = on),
        OnOff("clean-links", "Clean links when you copy them", nameof(Settings.CleanLinksAlways), all => all.CleanLinksAlways, (all, on) => all.CleanLinksAlways = on),
        Choice("join-with", "What is between copies that are pasted together", nameof(Settings.JoinWith), all => all.JoinWith, (all, value) => all.JoinWith = value, [.. JoinNames.Select(one => (one.Key, one.Value))]),
        OnOff("pinned-first", "Show pinned copies above the others", nameof(Settings.PinnedFirst), all => all.PinnedFirst, (all, on) => all.PinnedFirst = on),
        OnOff("preview", "Preview: show the chosen copy large beside the list", nameof(Settings.ShowPreview), all => all.ShowPreview, (all, on) => all.ShowPreview = on),
        WindowSide("window-width", "Width of the window, 0 for the usual one", nameof(Settings.WindowWidth), all => all.WindowWidth, (all, value) => all.WindowWidth = value),
        WindowSide("window-height", "Height of the window, 0 for the usual one", nameof(Settings.WindowHeight), all => all.WindowHeight, (all, value) => all.WindowHeight = value),
        Choice("sync-what", "What the shared folder gets from this computer", nameof(Settings.SyncWhat), all => all.SyncWhat, (all, value) => all.SyncWhat = value, ("everything", SyncWhat.Everything), ("pinned", SyncWhat.Kept)),
        Number("keep-items", "Number of copies, 0 for no limit", nameof(Settings.KeepItems), 0, 100_000, all => all.KeepItems, (all, value) => all.KeepItems = value),
        Number("keep-days", "Days until a copy is deleted, 0 for no limit", nameof(Settings.KeepDays), 0, 36_500, all => all.KeepDays, (all, value) => all.KeepDays = value),
        Number("keep-megabytes", "Space on the disk in MB, 0 for no limit", nameof(Settings.KeepMegabytes), 0, 1_000_000, all => all.KeepMegabytes, (all, value) => all.KeepMegabytes = value),
        Number("largest-megabytes", "Largest copy in MB", nameof(Settings.LargestMegabytes), 1, 512, all => all.LargestMegabytes, (all, value) => all.LargestMegabytes = value),
        OnOff("keep-pictures", "Keep pictures", nameof(Settings.KeepPictures), all => all.KeepPictures, (all, on) => all.KeepPictures = on),
        OnOff("read-pictures", "Find words in pictures", nameof(Settings.ReadPictures), all => all.ReadPictures, (all, on) => all.ReadPictures = on),
        OnOff("keep-files", "Keep files", nameof(Settings.KeepFiles), all => all.KeepFiles, (all, on) => all.KeepFiles = on),
        OnOff("find-secrets", "Look for passwords, keys, and card numbers, and hide them", nameof(Settings.FindSecrets), all => all.FindSecrets, (all, on) => all.FindSecrets = on),
        OnOff("skip-secrets", "Don't keep passwords, keys, and card numbers at all", nameof(Settings.SkipSecrets), all => all.SkipSecrets, (all, on) => all.SkipSecrets = on),
        Number("secret-minutes", "Minutes until passwords, keys, and card numbers are forgotten", nameof(Settings.SecretMinutes), 1, 1440, all => all.SecretMinutes, (all, value) => all.SecretMinutes = value),
        OnOff("clear-on-exit", "Delete the history when OddClipboard closes", nameof(Settings.ClearOnExit), all => all.ClearOnExit, (all, on) => all.ClearOnExit = on),
        OnOff("look-for-updates", "Look for updates once a day", nameof(Settings.LookForUpdates), all => all.LookForUpdates, (all, on) => all.LookForUpdates = on),
        OnOff("show-news", "Show what's new after an update", nameof(Settings.ShowNews), all => all.ShowNews, (all, on) => all.ShowNews = on),
    ];

    /// <summary>What can be between several copies, by its name.</summary>
    internal static IReadOnlyDictionary<string, JoinWith> JoinNames => new Dictionary<string, JoinWith>
    {
        ["line"] = JoinWith.Line, ["empty-line"] = JoinWith.EmptyLine, ["space"] = JoinWith.Space, ["comma"] = JoinWith.Comma, ["tab"] = JoinWith.Tab, ["nothing"] = JoinWith.Nothing
    };

    private static SettingName WindowSide(string name, string about, string property, Func<Settings, double> get, Action<Settings, double> set) =>
        new(name, about, "0, or 200 to 4000", all => get(all).ToString("0", CultureInfo.InvariantCulture), (all, text) =>
        {
            if (!ReadNumber(text, 0, 4000, out int number) || number is > 0 and < 200)
                return false;
            set(all, number);
            return true;
        }, property);

    private static bool ReadNumber(string text, int least, int most, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number >= least && number <= most;

    private static SettingName OnOff(string name, string about, string property, Func<Settings, bool> get, Action<Settings, bool> set) =>
        new(name, about, "on, off", all => get(all) ? "on" : "off", (all, text) =>
        {
            bool? on = text.ToLowerInvariant() switch { "on" or "true" or "yes" or "1" => true, "off" or "false" or "no" or "0" => false, _ => null };
            if (on is { } value)
                set(all, value);
            return on is not null;
        }, property);

    private static SettingName Number(string name, string about, string property, int least, int most, Func<Settings, int> get, Action<Settings, int> set) =>
        new(name, about, $"{least} to {most}", all => get(all).ToString(CultureInfo.InvariantCulture), (all, text) =>
        {
            if (!ReadNumber(text, least, most, out int number))
                return false;
            set(all, number);
            return true;
        }, property);

    private static SettingName Text(string name, string about, string values, string property, Func<Settings, string> get, Func<Settings, string, bool> set) =>
        new(name, about, values, get, set, property) { IsText = true };

    private static SettingName Shortcut(string name, string about, string property, Func<Settings, (uint, uint)> get, Action<Settings, (uint, uint)> set) =>
        new(name, about, "like Ctrl+Shift+V, or none", all => KeyNames.Format(get(all).Item1, get(all).Item2), (all, text) =>
        {
            if (KeyNames.Parse(text) is not { } keys)
                return false;
            if (KeyNames.ProblemOf(all, property, keys.Modifiers, keys.Key) is { } problem)
                throw new CommandProblem(Said(problem, keys), ExitCode.NotUnderstood);
            set(all, keys);
            return true;
        }, property) { IsText = true };

    internal static string Said(KeyProblem problem, (uint Modifiers, uint Key) keys) => problem is KeyProblem.InEveryApp
        ? $"{KeyNames.Format(keys.Modifiers, keys.Key)} already does something in every app. Choose another one."
        : $"OddClipboard already uses {KeyNames.Format(keys.Modifiers, keys.Key)}. Choose another one.";

    private static SettingName Choice<T>(string name, string about, string property, Func<Settings, T> get, Action<Settings, T> set, params (string Name, T Value)[] choices) where T : struct, Enum =>
        new(name, about, string.Join(", ", choices.Select(one => one.Name)), all => choices.First(one => one.Value.Equals(get(all))).Name, (all, text) =>
        {
            int at = Array.FindIndex(choices, one => one.Name.Equals(text, StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
                set(all, choices[at].Value);
            return at >= 0;
        }, property) { IsText = true };
}
