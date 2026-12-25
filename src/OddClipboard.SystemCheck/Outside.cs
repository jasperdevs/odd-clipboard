using System.Diagnostics;
using System.Text;

namespace OddClipboard.SystemCheck;

/// <summary>Another program that uses the clipboard: the tools that come with each system.</summary>
internal static class Outside
{
    public static bool IsWayland { get; } = OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    public static string Run(string program, string[] arguments, byte[]? input = null, bool waits = true)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = waits, StandardOutputEncoding = waits ? new UTF8Encoding(false) : null };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        if (input is not null)
            process.StandardInput.BaseStream.Write(input);
        process.StandardInput.Close();
        // xclip and wl-copy stay to hand the copy out, so what they print never ends.
        string output = waits ? process.StandardOutput.ReadToEnd() : "";
        if (!process.WaitForExit(30000))
            throw new TimeoutException(program);
        return output;
    }

    /// <summary>In a file, because a command line has no room for much and changes other alphabets.</summary>
    private static string TempFile(byte[] data, string ending)
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory("check-").FullName, "copy" + ending);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static string PowerShell(string script) =>
        Run("powershell.exe", ["-NoProfile", "-STA", "-Command", "[Console]::OutputEncoding = New-Object Text.UTF8Encoding $false; Add-Type -AssemblyName System.Windows.Forms, System.Drawing; " + script]);

    private static string Script(string script) => Run("osascript", ["-l", "JavaScript", "-e", "ObjC.import('AppKit'); const board = $.NSPasteboard.generalPasteboard; " + script]);

    private static void Unix(string type, byte[] data)
    {
        if (IsWayland)
            Run("wl-copy", ["--type", type], data, waits: false);
        else
            Run("xclip", ["-selection", "clipboard", "-t", type], data, waits: false);
    }

    public static void CopyText(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        if (OperatingSystem.IsWindows())
            PowerShell($"[Windows.Forms.Clipboard]::SetText([IO.File]::ReadAllText('{TempFile(data, ".txt")}'))");
        else if (OperatingSystem.IsMacOS())
            Script($"board.clearContents; board.setStringForType($.NSString.stringWithContentsOfFileEncodingError('{TempFile(data, ".txt")}', 4, null), 'public.utf8-plain-text')");
        else
            Unix(IsWayland ? "text/plain;charset=utf-8" : "UTF8_STRING", data);
    }

    public static void CopyHtml(string html, string text)
    {
        if (OperatingSystem.IsWindows())
        {
            // Windows wants to know where the piece begins and ends, in bytes.
            string Build(int a, int b, int c, int d) => $"Version:0.9\r\nStartHTML:{a:D8}\r\nEndHTML:{b:D8}\r\nStartFragment:{c:D8}\r\nEndFragment:{d:D8}\r\n";
            const string before = "<html><body><!--StartFragment-->", after = "<!--EndFragment--></body></html>";
            int head = Build(0, 0, 0, 0).Length, from = head + before.Length, to = from + Encoding.UTF8.GetByteCount(html);
            string file = TempFile(Encoding.UTF8.GetBytes(Build(head, to + after.Length, from, to) + before + html + after), ".html");
            PowerShell($"$d = New-Object Windows.Forms.DataObject; $d.SetText('{text}'); $d.SetData('HTML Format', (New-Object IO.MemoryStream (,[IO.File]::ReadAllBytes('{file}')))); [Windows.Forms.Clipboard]::SetDataObject($d, $true)");
        }
        else if (OperatingSystem.IsMacOS())
            Script($"board.clearContents; board.setStringForType('{text}', 'public.utf8-plain-text'); board.setStringForType('{html}', 'public.html')");
        else
            Unix("text/html", Encoding.UTF8.GetBytes(html));
    }

    public static void CopyPicture(byte[] png)
    {
        string file = TempFile(png, ".png");
        if (OperatingSystem.IsWindows())
            PowerShell($"[Windows.Forms.Clipboard]::SetImage([Drawing.Image]::FromFile('{file}'))");
        else if (OperatingSystem.IsMacOS())
            Script($"board.clearContents; board.setDataForType($.NSData.dataWithContentsOfFile('{file}'), 'public.png')");
        else
            Unix("image/png", png);
    }

    public static void CopyFile(string path)
    {
        if (OperatingSystem.IsWindows())
            PowerShell($"Set-Clipboard -LiteralPath '{path}'");
        else if (OperatingSystem.IsMacOS())
            Script($"board.clearContents; board.writeObjects($.NSArray.arrayWithObject($.NSURL.fileURLWithPath('{path}')))");
        else
            Unix("text/uri-list", Encoding.UTF8.GetBytes(FileLists.ToAddress(path) + "\r\n"));
    }

    /// <summary>As a password manager does it.</summary>
    public static void CopySecret(string secret)
    {
        if (OperatingSystem.IsWindows())
            PowerShell($"$d = New-Object Windows.Forms.DataObject; $d.SetText('{secret}'); $d.SetData('ExcludeClipboardContentFromMonitorProcessing', (New-Object IO.MemoryStream (,[byte[]](0,0,0,0)))); [Windows.Forms.Clipboard]::SetDataObject($d, $true)");
        else if (OperatingSystem.IsMacOS())
            Script($"board.clearContents; board.setStringForType('{secret}', 'public.utf8-plain-text'); board.setStringForType('', 'org.nspasteboard.ConcealedType')");
        else
            Unix("x-kde-passwordManagerHint", "secret"u8.ToArray());
    }

    public static string ReadText()
    {
        if (OperatingSystem.IsWindows())
            return PowerShell("[Console]::Write([Windows.Forms.Clipboard]::GetText())");
        if (OperatingSystem.IsMacOS())
            return Script("board.stringForType('public.utf8-plain-text').js").TrimEnd('\n');
        return IsWayland ? Run("wl-paste", ["--no-newline"]) : Run("xclip", ["-selection", "clipboard", "-o", "-t", "UTF8_STRING"]);
    }

    /// <summary>The names of what is on the clipboard now.</summary>
    public static string ReadFormats()
    {
        if (OperatingSystem.IsWindows())
            return PowerShell("[Console]::Write(([Windows.Forms.Clipboard]::GetDataObject().GetFormats() -join ' '))");
        if (OperatingSystem.IsMacOS())
            return Script("ObjC.deepUnwrap(board.types).join(' ')");
        return IsWayland ? Run("wl-paste", ["--list-types"]) : Run("xclip", ["-selection", "clipboard", "-o", "-t", "TARGETS"]);
    }
}
