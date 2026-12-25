using System.Diagnostics;

namespace OddClipboard.Platform.Mac;

/// <summary>
/// The key in the Keychain of macOS. It goes through Apple's own tool for it: a program without a paid signature is a
/// stranger to the Keychain after every update, and the user would have to type the password each time.
/// </summary>
internal sealed class MacKeyStore : IKeyStore
{
    private const string Where = "-a OddClipboard -s com.jasperdevs.oddclipboard.history";
    public KeyPlace Place => KeyPlace.System;

    public byte[]? Load()
    {
        var (code, text) = Run("find-generic-password " + Where + " -w", null);
        return code switch
        {
            0 when text.Trim() is { Length: 64 } key && key.All(char.IsAsciiHexDigit) => Convert.FromHexString(key),
            0 or 44 => null,
            _ => throw new KeyUnavailableException("The Keychain does not give the key.")
        };
    }

    public void Save(byte[] key)
    {
        // Through its input: what is on a command line can be read by other programs.
        Run("-i", $"add-generic-password -U {Where} -l \"OddClipboard history\" -w {Convert.ToHexString(key)}\n");
        if (Load() is not { } saved || !saved.AsSpan().SequenceEqual(key))
            throw new KeyUnavailableException("The Keychain did not take the key.");
    }

    private static (int Code, string Text) Run(string arguments, string? input)
    {
        try
        {
            using var tool = Process.Start(new ProcessStartInfo("/usr/bin/security", arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true })!;
            if (input is not null)
                tool.StandardInput.Write(input);
            tool.StandardInput.Close();
            var text = tool.StandardOutput.ReadToEndAsync();
            var errors = tool.StandardError.ReadToEndAsync();
            // The user may have to unlock the Keychain.
            if (!tool.WaitForExit(120_000))
            {
                tool.Kill();
                return (-1, "");
            }

            Task.WaitAll(text, errors);
            return (tool.ExitCode, text.Result);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            throw new KeyUnavailableException("The Keychain can't be reached.", ex);
        }
    }
}
