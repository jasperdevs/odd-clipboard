using System.Diagnostics;
using System.Globalization;
using System.IO;
using OddSnap.Services;

namespace OddClipboard.Services;

/// <summary>With Vision on macOS, which is also what Live Text uses, and with Tesseract on Linux when it is installed.</summary>
internal sealed partial class PictureReader
{
    internal static string? ReadText(byte[] png, int width, int height)
        => OperatingSystem.IsMacOS() ? Platform.Mac.PictureText.Read(png) : ReadWithTesseract(png);

    private static readonly Lazy<string?> Languages = new(() =>
    {
        if (Programs.Find("tesseract") is not { } program || Run(program, ["--list-langs"], null) is not { } list)
            return null;
        var there = list.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Skip(1).ToHashSet();
        string own = CultureInfo.CurrentUICulture.ThreeLetterISOLanguageName switch
        {
            "zho" => CultureInfo.CurrentUICulture.Name.Contains("TW") || CultureInfo.CurrentUICulture.Name.Contains("HK") ? "chi_tra" : "chi_sim",
            var name => name
        };
        var wanted = new[] { own, "eng" }.Where(there.Contains).Distinct().ToArray();
        return wanted.Length > 0 ? string.Join('+', wanted) : there.FirstOrDefault(name => name != "osd");
    });

    private static string? ReadWithTesseract(byte[] png)
        => Languages.Value is { } languages ? Run(Programs.Find("tesseract")!, ["stdin", "stdout", "-l", languages, "--psm", "3"], png) : null;

    /// <summary>The picture goes in through a pipe, so that no copy of it lands on the disk.</summary>
    private static string? Run(string program, string[] arguments, byte[]? input)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, Environment = { ["OMP_THREAD_LIMIT"] = "1" } });
        if (process is null)
            return null;
        var text = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        try
        {
            if (input is not null)
                process.StandardInput.BaseStream.Write(input);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // It ended early. What it said is all there is.
        }

        if (!process.WaitForExit(60_000))
        {
            process.Kill(entireProcessTree: true);
            return null;
        }

        return process.ExitCode == 0 ? text.GetAwaiter().GetResult() : null;
    }
}
