using System.Text.Json;
using System.Text.Json.Serialization;

namespace OddClipboard;

public enum PopupPlace { Text, Mouse, Center }
public enum EnterDoes { Paste, PastePlain, Copy }

/// <summary>What the user chose. Everything has a default that suits most people.</summary>
public sealed class Settings
{
    // Opening
    /// <summary>As Windows counts keys and modifiers (1 Alt, 2 Ctrl, 4 Shift, 8 Windows). 0 is no shortcut.</summary>
    public uint OpenModifiers { get; set; }
    public uint OpenKey { get; set; }
    public uint PlainModifiers { get; set; }
    public uint PlainKey { get; set; }
    public PopupPlace Place { get; set; } = PopupPlace.Text;
    public bool StartWithSystem { get; set; } = true;
    public bool IsSetUp { get; set; }

    // Pasting
    public EnterDoes Enter { get; set; } = EnterDoes.Paste;
    /// <summary>1 to 9 paste the newest ones while the search box is empty, without Ctrl.</summary>
    public bool NumbersPaste { get; set; }
    /// <summary>What is pasted is the newest again.</summary>
    public bool MovePastedUp { get; set; } = true;
    public bool CleanLinksAlways { get; set; }

    // Keeping
    public int KeepItems { get; set; } = 1000;
    public int KeepDays { get; set; } = 90;
    public int KeepMegabytes { get; set; } = 512;
    /// <summary>A copy larger than this is not kept.</summary>
    public int LargestMegabytes { get; set; } = 64;
    public bool KeepPictures { get; set; } = true;
    public bool KeepFiles { get; set; } = true;
    public bool ReadPictures { get; set; } = true;

    // Privacy
    public bool IsPaused { get; set; }
    /// <summary>When a pause ends by itself.</summary>
    public DateTime? PausedUntil { get; set; }
    /// <summary>What looks like a key or a card number is not kept at all, instead of for a few minutes.</summary>
    public bool SkipSecrets { get; set; }
    public bool FindSecrets { get; set; } = true;
    public int SecretMinutes { get; set; } = 10;
    public bool ClearOnExit { get; set; }
    /// <summary>Programs whose copies are never kept, by the names of <see cref="ClipSnapshot.SourceApp"/>.</summary>
    public List<string> LeftOutApps { get; set; } = [];

    // The app
    public string Language { get; set; } = "auto";
    public double UiScale { get; set; } = 1;
    public bool LookForUpdates { get; set; } = true;
    /// <summary>What changed, once after an update.</summary>
    public bool ShowNews { get; set; } = true;
    public string? LastVersion { get; set; }
    /// <summary>Lets OddClipboard paste on Wayland without asking again. The desktop gives it.</summary>
    public string? PastePermission { get; set; }
    /// <summary>Why the clipboard can't be seen, when the user was told already.</summary>
    public string? ToldProblem { get; set; }

    [JsonIgnore] public HistoryLimits Limits => new(KeepItems, KeepDays, KeepMegabytes * 1024L * 1024);
    [JsonIgnore] public bool IsPausedNow => IsPaused && !(PausedUntil is { } until && until <= DateTime.UtcNow);

    /// <summary>Puts values from a file that was changed by hand back where they make sense.</summary>
    internal void Repair()
    {
        KeepItems = Math.Clamp(KeepItems, 0, 100_000);
        KeepDays = Math.Clamp(KeepDays, 0, 36_500);
        KeepMegabytes = Math.Clamp(KeepMegabytes, 0, 1_000_000);
        LargestMegabytes = Math.Clamp(LargestMegabytes, 1, 512);
        SecretMinutes = Math.Clamp(SecretMinutes, 1, 1440);
        UiScale = double.IsFinite(UiScale) ? Math.Clamp(UiScale, 0.8, 1.4) : 1;
        LeftOutApps ??= [];
        Language ??= "auto";
        if (!Enum.IsDefined(Place))
            Place = PopupPlace.Text;
        if (!Enum.IsDefined(Enter))
            Enter = EnterDoes.Paste;
    }
}

[JsonSerializable(typeof(Settings))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip)]
internal sealed partial class SettingsJson : JsonSerializerContext;

/// <summary>The settings in their file. It is only replaced once the new one is completely written.</summary>
public sealed class SettingsFile(string path)
{
    private readonly object _gate = new();

    public Settings Current { get; private set; } = new();
    public event Action? Changed;

    /// <summary>There is a file, but it could not be read. It must not be replaced with the defaults.</summary>
    private bool _isUnread;

    public void Load()
    {
        // Another program, like one that makes backups, may have it open for a moment.
        for (int attempt = 0; attempt < 10 && !TryLoad(); attempt++)
            Thread.Sleep(50);
        Current.Repair();
    }

    private bool TryLoad()
    {
        _isUnread = false;
        try
        {
            if (File.Exists(path))
                Current = JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.Settings) ?? new Settings();
        }
        catch (JsonException)
        {
            // Kept, in case someone wants to look what was in it.
            try { File.Copy(path, path + ".broken", overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _isUnread = true;
        }

        return !_isUnread;
    }

    /// <summary>Changes something and saves it. False when it could not be saved; it counts until the app closes then.</summary>
    public bool Change(Action<Settings> change)
    {
        bool saved = true;
        lock (_gate)
        {
            if (_isUnread)
                saved = TryLoad();
            change(Current);
            Current.Repair();
            try
            {
                if (!saved)
                    throw new IOException("The old settings can't be read.");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var temporary = path + ".new";
                using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write))
                {
                    JsonSerializer.Serialize(file, Current, SettingsJson.Default.Settings);
                    file.Flush(flushToDisk: true); // or the computer may lose power with an empty file under the right name
                }

                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                saved = false;
            }
        }

        Changed?.Invoke();
        return saved;
    }
}
