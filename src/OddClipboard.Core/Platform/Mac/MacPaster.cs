using System.Runtime.InteropServices;

namespace OddClipboard.Platform.Mac;

/// <summary>Presses Command+V in the program that was in front. macOS wants the user to allow that in its settings first.</summary>
internal sealed unsafe class MacPaster : IPaster
{
    private ushort _v = 9;

    public bool CanPaste => Apple.AXIsProcessTrusted() != 0;

    public void AskForPermission() => Apple.Pool(() =>
    {
        nint options = Apple.Send(Apple.Class("NSDictionary"), "dictionaryWithObject:forKey:", Apple.Send(Apple.Class("NSNumber"), "numberWithBool:", 1), Apple.Text("AXTrustedCheckOptionPrompt"));
        return Apple.AXIsProcessTrustedWithOptions(options);
    });

    private static nint FrontProgram() => Apple.Send(Apple.Send(Apple.Class("NSWorkspace"), "sharedWorkspace"), "frontmostApplication");
    internal static string? FrontApp() => Apple.Pool(() => Apple.Text(Apple.Send(FrontProgram(), "bundleIdentifier")));

    /// <summary>Those that are in the Dock.</summary>
    public static IReadOnlyList<string> OpenApps() => Apple.Pool(() =>
    {
        var apps = new List<string>();
        nint list = Apple.Send(Apple.Send(Apple.Class("NSWorkspace"), "sharedWorkspace"), "runningApplications");
        foreach (nint app in Apple.Items(list))
            if (Apple.Send(app, "activationPolicy") == 0 && Apple.Text(Apple.Send(app, "bundleIdentifier")) is { } name)
                apps.Add(name);
        return apps;
    });

    /// <summary>On the main thread: the keyboard may only be asked there.</summary>
    public PasteTarget FindTarget() => Apple.Pool(() =>
    {
        _v = Apple.FindKey('v') ?? 9;
        nint program = FrontProgram();
        return new PasteTarget((int)Apple.Send(program, "processIdentifier"), Apple.Text(Apple.Send(program, "bundleIdentifier")), CanPaste ? FindCaret() : null);
    });

    private static (int, int, int, int)? FindCaret()
    {
        nint system = Apple.AXUIElementCreateSystemWide(), field = 0, selected = 0, area = 0, letter = 0;
        try
        {
            Apple.AXUIElementSetMessagingTimeout(system, 0.15f);
            if (Apple.AXUIElementCopyAttributeValue(system, Apple.Text("AXFocusedUIElement"), out field) != 0 || field == 0
                || Apple.AXUIElementCopyAttributeValue(field, Apple.Text("AXSelectedTextRange"), out selected) != 0 || selected == 0)
                return null;
            if (Measure(selected) is { } bounds)
                return bounds;
            // Nothing is selected, so there is no area. The letter beside the cursor has one.
            Apple.Range range;
            if (Apple.AXValueGetValue(selected, 4, &range) == 0)
                return null;
            foreach (nint start in (ReadOnlySpan<nint>)[range.Start, range.Start - 1])
            {
                if (start < 0)
                    continue;
                var one = new Apple.Range { Start = start, Length = 1 };
                letter = Apple.AXValueCreate(4, &one);
                var beside = Measure(letter);
                Apple.CFRelease(letter);
                if (beside is { } found)
                    return start == range.Start ? found with { Item3 = 1 } : (found.Item1 + found.Item3, found.Item2, 1, found.Item4);
            }

            return null;

            (int, int, int, int)? Measure(nint part)
            {
                if (Apple.AXUIElementCopyParameterizedAttributeValue(field, Apple.Text("AXBoundsForRange"), part, out area) != 0 || area == 0)
                    return null;
                Apple.Area result;
                bool read = Apple.AXValueGetValue(area, 3, &result) != 0;
                Apple.CFRelease(area);
                return read && result.Height > 1 ? ((int)result.X, (int)result.Y, Math.Max(1, (int)result.Width), (int)result.Height) : null;
            }
        }
        finally
        {
            foreach (nint item in (ReadOnlySpan<nint>)[selected, field, system])
                if (item != 0)
                    Apple.CFRelease(item);
        }
    }

    public bool? IsAnyModifierDown => (Apple.CGEventSourceFlagsState(0) & 0x1E0000) != 0;
    public bool CanType => CanPaste;

    public PasteResult Type(string text, PasteTarget target) => Apple.Pool(() =>
    {
        if (!BringToFront(target))
            return PasteResult.OnlyCopied;
        nint source = Apple.CGEventSourceCreate(0);
        const ushort enter = 36, tab = 48;
        foreach (var letter in text.ReplaceLineEndings("\n").EnumerateRunes())
        {
            // Someone clicked elsewhere, and the rest must not land there.
            if (!IsInFront(target))
                return PasteResult.OnlyCopied;
            string one = letter.ToString();
            foreach (bool down in (ReadOnlySpan<bool>)[true, false])
            {
                nint e = Apple.CGEventCreateKeyboardEvent(source, one == "\n" ? enter : one == "\t" ? tab : (ushort)0, down);
                Apple.CGEventSetFlags(e, 0);
                if (one is not ("\n" or "\t"))
                    fixed (char* letters = one)
                        Apple.CGEventKeyboardSetUnicodeString(e, one.Length, letters);
                Apple.CGEventPost(1, e);
                Apple.CFRelease(e);
            }

            Thread.Sleep(4);
        }

        if (source != 0)
            Apple.CFRelease(source);
        return PasteResult.Pasted;
    });

    /// <summary>A number of 32 bits. What is in the rest of the register means nothing.</summary>
    private static bool IsInFront(PasteTarget target) => target.Window == 0 || (int)Apple.Send(FrontProgram(), "processIdentifier") == (int)target.Window;

    /// <summary>False when something else came to the front. It must not get what was meant for another program.</summary>
    private bool BringToFront(PasteTarget target)
    {
        nint program = target.Window == 0 ? 0 : Apple.Send(Apple.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", target.Window);
        if (program != 0)
            Apple.Send(program, "activateWithOptions:", 2);
        if (!CanPaste)
            return false;
        var here = program == 0 ? target with { Window = 0 } : target; // it was closed
        for (int i = 0; i < 50 && !IsInFront(here); i++)
            Thread.Sleep(10);
        if (!IsInFront(here))
            return false;
        Thread.Sleep(40);
        return IsInFront(here);
    }

    public PasteResult Paste(PasteTarget target) => Apple.Pool(() =>
    {
        if (!BringToFront(target))
            return PasteResult.OnlyCopied;
        const ulong command = 0x100008;
        nint source = Apple.CGEventSourceCreate(0);
        foreach (bool down in (ReadOnlySpan<bool>)[true, false])
        {
            nint e = Apple.CGEventCreateKeyboardEvent(source, _v, down);
            // Exactly these, whatever is still held from the shortcut.
            Apple.CGEventSetFlags(e, command);
            Apple.CGEventPost(1, e);
            Apple.CFRelease(e);
        }

        if (source != 0)
            Apple.CFRelease(source);
        return PasteResult.Pasted;
    });
}
