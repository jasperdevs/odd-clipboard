using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace OddClipboard.Platform.Mac;

/// <summary>Just enough of Apple's runtime to talk to the pasteboard.</summary>
internal static unsafe partial class Apple
{
    private const string Runtime = "/usr/lib/libobjc.dylib", Services = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices", Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [LibraryImport(Runtime, StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport(Runtime, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(Runtime)] private static partial nint objc_autoreleasePoolPush();
    [LibraryImport(Runtime)] private static partial void objc_autoreleasePoolPop(nint pool);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial nint Get(nint target, nint selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial nint Get(nint target, nint selector, nint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial nint Get(nint target, nint selector, nint a, nint b);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial byte Ask(nint target, nint selector, nint a);

    private static readonly ConcurrentDictionary<string, nint> Selectors = new(), Classes = new();
    private static readonly nint AppKit = NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");

    public static nint Class(string name) => AppKit == 0 ? 0 : Classes.GetOrAdd(name, objc_getClass);
    private static nint Selector(string name) => Selectors.GetOrAdd(name, sel_registerName);
    public static nint Send(nint target, string selector) => target == 0 ? 0 : Get(target, Selector(selector));
    public static nint Send(nint target, string selector, nint a) => target == 0 ? 0 : Get(target, Selector(selector), a);
    public static nint Send(nint target, string selector, nint a, nint b) => target == 0 ? 0 : Get(target, Selector(selector), a, b);
    public static bool Has(nint target, string selector) => target != 0 && Ask(target, Selector("respondsToSelector:"), Selector(selector)) != 0;

    public static T Pool<T>(Func<T> work)
    {
        nint pool = objc_autoreleasePoolPush();
        try { return work(); }
        finally { objc_autoreleasePoolPop(pool); }
    }

    public static nint Text(string text)
    {
        fixed (byte* start = System.Text.Encoding.UTF8.GetBytes(text + "\0"))
            return Send(Class("NSString"), "stringWithUTF8String:", (nint)start);
    }

    public static string? Text(nint text) => text == 0 ? null : Marshal.PtrToStringUTF8(Send(text, "UTF8String"));

    public static nint Data(byte[] data)
    {
        fixed (byte* start = data)
            return Send(Class("NSData"), "dataWithBytes:length:", (nint)start, data.Length);
    }

    public static byte[]? Data(nint data)
    {
        long length = data == 0 ? 0 : Send(data, "length");
        return length is <= 0 or > int.MaxValue ? null : new ReadOnlySpan<byte>((void*)Send(data, "bytes"), (int)length).ToArray();
    }

    public static List<nint> Items(nint list)
    {
        var items = new List<nint>();
        for (nint i = 0, count = Send(list, "count"); i < count; i++)
            items.Add(Send(list, "objectAtIndex:", i));
        return items;
    }

    public static nint List(IReadOnlyList<nint> items)
    {
        nint list = Send(Class("NSMutableArray"), "array");
        foreach (nint item in items)
            Send(list, "addObject:", item);
        return list;
    }

    // Keys and the text cursor

    [StructLayout(LayoutKind.Sequential)] public struct Area { public double X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)] public struct Range { public nint Start, Length; }

    [LibraryImport(Services)] public static partial byte AXIsProcessTrusted();
    [LibraryImport(Services)] public static partial byte AXIsProcessTrustedWithOptions(nint options);
    [LibraryImport(Services)] public static partial nint AXUIElementCreateSystemWide();
    [LibraryImport(Services)] public static partial int AXUIElementSetMessagingTimeout(nint element, float seconds);
    [LibraryImport(Services)] public static partial int AXUIElementCopyAttributeValue(nint element, nint name, out nint value);
    [LibraryImport(Services)] public static partial int AXUIElementCopyParameterizedAttributeValue(nint element, nint name, nint parameter, out nint value);
    [LibraryImport(Services)] public static partial byte AXValueGetValue(nint value, int type, void* result);
    [LibraryImport(Services)] public static partial nint AXValueCreate(int type, void* value);
    [LibraryImport(Services)] public static partial nint CGEventSourceCreate(int state);
    [LibraryImport(Services)] public static partial nint CGEventCreateKeyboardEvent(nint source, ushort key, [MarshalAs(UnmanagedType.U1)] bool down);
    [LibraryImport(Services)] public static partial ulong CGEventSourceFlagsState(int state);
    [LibraryImport(Services)] public static partial void CGEventSetFlags(nint e, ulong flags);
    [LibraryImport(Services)] public static partial void CGEventKeyboardSetUnicodeString(nint e, nint length, char* text);
    [LibraryImport(Services)] public static partial void CGEventPost(int place, nint e);
    [LibraryImport(Foundation)] public static partial void CFRelease(nint item);

    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    [LibraryImport(Carbon)] private static partial nint TISCopyCurrentKeyboardLayoutInputSource();
    [LibraryImport(Carbon)] private static partial nint TISGetInputSourceProperty(nint source, nint key);
    [LibraryImport(Carbon)] private static partial int UCKeyTranslate(nint layout, ushort key, ushort action, uint modifiers, uint keyboard, uint options, ref uint dead, nint most, out nint length, char* text);
    [LibraryImport(Carbon)] private static partial byte LMGetKbdType();

    /// <summary>The place of a letter on this keyboard while Command is held. Only on the main thread.</summary>
    public static ushort? FindKey(char letter)
    {
        nint source = TISCopyCurrentKeyboardLayoutInputSource();
        if (source == 0)
            return null;
        try
        {
            nint name = *(nint*)NativeLibrary.GetExport(NativeLibrary.Load(Carbon), "kTISPropertyUnicodeKeyLayoutData");
            nint data = TISGetInputSourceProperty(source, name);
            nint layout = data == 0 ? 0 : Send(data, "bytes");
            if (layout == 0)
                return null;
            var text = stackalloc char[4];
            for (ushort key = 0; key < 64; key++)
            {
                uint dead = 0;
                const uint command = 1; // some keyboards change their letters with it
                if (UCKeyTranslate(layout, key, 3, command, LMGetKbdType(), 1, ref dead, 4, out nint length, text) == 0 && length == 1 && text[0] == letter)
                    return key;
            }

            return null;
        }
        finally
        {
            CFRelease(source);
        }
    }
}
