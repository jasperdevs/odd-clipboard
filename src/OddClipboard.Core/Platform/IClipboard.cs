namespace OddClipboard.Platform;

/// <summary>The clipboard of a system: tells about every copy, and takes what should be pasted.</summary>
public interface IClipboard : IDisposable
{
    /// <summary>Raised for each copy, on a thread of the clipboard. Also for our own and for secret ones, but those are empty.</summary>
    event Action<ClipSnapshot>? Copied;

    /// <summary>Asked before anything is read. What it says no to stays unread.</summary>
    Func<string?, bool> Wants { get; set; }

    /// <summary>One copy larger than this is not read, in bytes.</summary>
    long Largest { get; set; }

    /// <summary>Begins to listen.</summary>
    void Start();

    /// <summary>Null when it works, or why copies in other programs can't be seen here, for the user.</summary>
    string? Problem { get; }

    /// <summary>Puts something on the clipboard. With <paramref name="secret"/> other clipboard programs are asked not to keep it.</summary>
    bool Write(ClipContent content, bool secret = false);

    /// <summary>The text that is there now, or null, and whether a password manager marked it as secret.</summary>
    ClipText ReadText();

    /// <summary>Whether it says which program copied something. Wayland does not.</summary>
    bool KnowsPrograms => true;
}

public readonly record struct ClipText(string? Text, bool IsSecret = false);

/// <summary>
/// Nobody's clipboard, for tests and for trying the app where the real one is off limits. Copies are made by calling
/// <see cref="Copy"/>.
/// </summary>
public sealed class StandInClipboard : IClipboard
{
    public event Action<ClipSnapshot>? Copied;
    public Func<string?, bool> Wants { get; set; } = _ => true;
    public long Largest { get; set; } = long.MaxValue;
    public string? Problem { get; set; }
    public ClipContent? Content { get; private set; }
    public bool WasSecret { get; private set; }
    public int Writes { get; private set; }

    public void Start() { }

    public void Copy(ClipSnapshot snapshot)
    {
        Content = snapshot.Content;
        WasSecret = snapshot.IsSecret;
        Copied?.Invoke(snapshot);
    }

    public bool Write(ClipContent content, bool secret = false)
    {
        Content = content;
        WasSecret = secret;
        Writes++;
        Copied?.Invoke(new ClipSnapshot(new ClipContent([])) { IsOwn = true });
        return true;
    }

    public ClipText ReadText() => new(Content?.Text, WasSecret);
    public void Dispose() { }
}

/// <summary>What became of pasting.</summary>
public enum PasteResult
{
    Pasted,

    /// <summary>The system does not let us press keys there. It is on the clipboard, and the user has to paste.</summary>
    OnlyCopied,
    Failed
}

/// <summary>The program that was in front before our window opened, and gets what is pasted.</summary>
/// <param name="Window">What the system calls the window. 0 where it does not say.</param>
/// <param name="App">The same name as <see cref="ClipSnapshot.SourceApp"/>.</param>
/// <param name="Caret">Where the text cursor is, in pixels of the screen, when the program tells.</param>
public sealed record PasteTarget(nint Window, string? App, (int X, int Y, int Width, int Height)? Caret);

/// <summary>Presses the keys that paste, in another program.</summary>
public interface IPaster
{
    PasteTarget FindTarget();

    /// <summary>Whether it can, or the user first has to allow it.</summary>
    bool CanPaste { get; }

    /// <summary>Shows the question of the system, where there is one.</summary>
    void AskForPermission();

    /// <summary>Brings the program back to the front and pastes there. The content is on the clipboard already.</summary>
    PasteResult Paste(PasteTarget target);

    /// <summary>Whether Ctrl, Alt, Shift, or the like is down now. Null where a program can't know that.</summary>
    bool? IsAnyModifierDown => null;

    /// <summary>Whether <see cref="Type"/> works here.</summary>
    bool CanType => false;

    /// <summary>Types a text letter by letter, for places that refuse to be pasted into. The clipboard is left alone.</summary>
    PasteResult Type(string text, PasteTarget target) => PasteResult.OnlyCopied;
}
