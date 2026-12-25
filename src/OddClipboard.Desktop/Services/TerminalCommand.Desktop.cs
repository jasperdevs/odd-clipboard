using System.IO;

namespace OddClipboard.Services;

/// <summary>
/// A link in ~/.local/bin, where many systems look for commands. For those that don't, one line in the shell's own file,
/// but only after somebody said yes to that.
/// </summary>
internal static partial class TerminalCommand
{
    private const string Note = "# Added by OddClipboard, so that the terminal finds oddclipboard";
    private const string Line = "export PATH=\"$HOME/.local/bin:$PATH\"";
    private const string FishLine = "fish_add_path --path $HOME/.local/bin";

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string? FileToChange => StartEntry.Program is { Length: > 0 } program && StartEntry.IsDevelopmentCopy(program) ? null
        : FindFileToChange(Home, Environment.GetEnvironmentVariable("PATH") ?? "", Environment.GetEnvironmentVariable("SHELL") ?? "", OperatingSystem.IsMacOS());

    /// <summary>The shell's file that needs a line, or null when the terminal finds the command already.</summary>
    internal static string? FindFileToChange(string home, string path, string shell, bool isMac)
    {
        if (path.Split(':').Contains(Path.Combine(home, ".local", "bin")))
            return null;
        // The terminal of a Mac starts every shell as if somebody signed in. Others don't.
        string file = Path.GetFileName(shell) switch
        {
            "fish" => Path.Combine(home, ".config", "fish", "conf.d", "oddclipboard.fish"),
            "bash" => Path.Combine(home, isMac ? ".bash_profile" : ".bashrc"),
            _ => Path.Combine(home, isMac ? ".zprofile" : ".zshrc")
        };
        return File.Exists(file) && File.ReadAllText(file).Contains(".local/bin", StringComparison.Ordinal) ? null : file;
    }

    private static void Set(string program, bool on, bool mayChangeFile)
    {
        SetLink(program, on, Home);
        if (on && mayChangeFile && FileToChange is { } file)
            Add(file);
    }

    internal static void SetLink(string program, bool on, string home)
    {
        var link = new FileInfo(Path.Combine(home, ".local", "bin", "oddclipboard"));
        bool isLink = link.LinkTarget is not null;
        if (!on)
        {
            if (isLink)
                link.Delete();
            foreach (var file in (string[])[".zprofile", ".bash_profile", ".bashrc", ".zshrc"])
                Remove(Path.Combine(home, file));
            string fish = Path.Combine(home, ".config", "fish", "conf.d", "oddclipboard.fish");
            if (File.Exists(fish))
                File.Delete(fish);
            return;
        }

        if (!isLink && link.Exists)
            throw new IOException($"{link.FullName} is something else already.");
        if (link.LinkTarget == program)
            return;
        link.Directory!.Create();
        link.Delete();
        File.CreateSymbolicLink(link.FullName, program);
    }

    internal static void Add(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string text = File.Exists(file) ? File.ReadAllText(file) : "";
        File.AppendAllText(file, (text.Length == 0 || text.EndsWith('\n') ? "" : "\n") + Note + "\n" + (file.EndsWith(".fish", StringComparison.Ordinal) ? FishLine : Line) + "\n");
    }

    private static void Remove(string file)
    {
        if (File.Exists(file) && File.ReadAllText(file) is var text && text.Contains(Note, StringComparison.Ordinal))
            File.WriteAllText(file, text.Replace(Note + "\n" + Line + "\n", ""));
    }
}
