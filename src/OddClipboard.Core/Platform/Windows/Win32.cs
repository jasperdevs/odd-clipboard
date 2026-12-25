using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace OddClipboard.Platform.Windows;

internal static unsafe partial class Win32
{
    public const uint ClipboardUpdate = 0x031D, Timer = 0x0113, App = 0x8000, Quit = 0x0012, Destroy = 0x0002, RenderFormat = 0x0305;
    public static readonly nint MessageOnly = -3;

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowClass
    {
        public int Size, Style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public char* MenuName, ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)] public struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public int X, Y; public uint Private; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct GuiThreadInfo { public int Size, Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public Rect CaretArea; }
    [StructLayout(LayoutKind.Sequential)] public struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public nint Extra; public long Unused; }
    [StructLayout(LayoutKind.Sequential)] public struct Input { public uint Type; public KeyInput Key; }

    [LibraryImport("user32", SetLastError = true)] public static partial ushort RegisterClassExW(ref WindowClass type);
    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] public static partial nint CreateWindowExW(uint extended, string type, string? name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyWindow(nint window);
    [LibraryImport("user32")] public static partial nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [LibraryImport("user32")] public static partial int GetMessageW(out Message message, nint window, uint first, uint last);
    [LibraryImport("user32")] public static partial nint DispatchMessageW(ref Message message);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostMessageW(nint window, uint message, nint w, nint l);
    [LibraryImport("user32")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32")] public static partial nint SetTimer(nint window, nint id, uint milliseconds, nint call);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool KillTimer(nint window, nint id);

    [LibraryImport("user32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool AddClipboardFormatListener(nint window);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RemoveClipboardFormatListener(nint window);
    [LibraryImport("user32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool OpenClipboard(nint window);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool CloseClipboard();
    [LibraryImport("user32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool EmptyClipboard();
    [LibraryImport("user32")] public static partial uint EnumClipboardFormats(uint format);
    [LibraryImport("user32", SetLastError = true)] public static partial nint GetClipboardData(uint format);
    [LibraryImport("user32", SetLastError = true)] public static partial nint SetClipboardData(uint format, nint memory);
    [LibraryImport("user32")] public static partial uint GetClipboardSequenceNumber();
    [LibraryImport("user32")] public static partial nint GetClipboardOwner();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterClipboardFormatW(string name);
    [LibraryImport("user32")] public static partial int GetClipboardFormatNameW(uint format, char* name, int length);

    [LibraryImport("kernel32")] public static partial nint GetModuleHandleW(nint name);
    [LibraryImport("kernel32")] public static partial nint GlobalAlloc(uint flags, nuint size);
    [LibraryImport("kernel32")] public static partial nint GlobalFree(nint memory);
    [LibraryImport("kernel32")] public static partial byte* GlobalLock(nint memory);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GlobalUnlock(nint memory);
    [LibraryImport("kernel32")] public static partial nuint GlobalSize(nint memory);

    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32")] public static partial nint GetOpenClipboardWindow();
    [LibraryImport("user32")] public static partial nint SendMessageTimeoutW(nint window, uint message, nint w, nint l, uint how, uint milliseconds, out nint result);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(nint window);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindow(nint window);
    [LibraryImport("user32")] public static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [LibraryImport("user32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ClientToScreen(nint window, ref Point point);
    [LibraryImport("user32", SetLastError = true)] public static partial uint SendInput(uint count, Input* inputs, int size);
    [LibraryImport("user32")] public static partial short GetAsyncKeyState(int key);
    [LibraryImport("kernel32", SetLastError = true)] public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool QueryFullProcessImageNameW(nint process, uint flags, char* name, ref uint length);
    [LibraryImport("advapi32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool OpenProcessToken(nint process, uint access, out nint token);
    [LibraryImport("advapi32")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetTokenInformation(nint token, int kind, out int value, int size, out int needed);

    [StructLayout(LayoutKind.Sequential)] public struct Blob { public int Size; public byte* Data; }
    [LibraryImport("crypt32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool CryptProtectData(ref Blob data, string? about, nint entropy, nint reserved, nint prompt, uint flags, out Blob result);
    [LibraryImport("crypt32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool CryptUnprotectData(ref Blob data, nint about, nint entropy, nint reserved, nint prompt, uint flags, out Blob result);
    [LibraryImport("kernel32")] public static partial nint LocalFree(nint memory);

    /// <summary>The file name of the program a window belongs to, like firefox.exe.</summary>
    public static string? ProgramOf(nint window)
    {
        if (window == 0)
            return null;
        GetWindowThreadProcessId(window, out uint process);
        nint handle = process == 0 ? 0 : OpenProcess(0x1000, false, process);
        if (handle == 0)
            return null;
        try
        {
            char* name = stackalloc char[1024];
            uint length = 1024;
            return QueryFullProcessImageNameW(handle, 0, name, ref length) ? Path.GetFileName(new string(name, 0, (int)length)) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}

/// <summary>Windows keeps the key: only this user of this computer can open the file it is in.</summary>
internal sealed unsafe class WindowsKeyStore(string path) : IKeyStore
{
    public KeyPlace Place => KeyPlace.System;

    public byte[]? Load()
    {
        if (!File.Exists(path))
            return null;
        try
        {
            // Null when Windows can't open it, after the password was reset from outside for example: that key is lost, until it can again.
            return Convert(File.ReadAllBytes(path), protect: false) is { Length: 32 } key ? key : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new KeyUnavailableException("The key file can't be read.", ex);
        }
    }

    public void PutAside() => FileKeyStore.PutAside(path);
    public void Save(byte[] key) => FileKeyStore.WriteOnlyForUser(path, Convert(key, protect: true) ?? throw new KeyUnavailableException("Windows can't protect the key.", new Win32Exception()));

    private static byte[]? Convert(byte[] data, bool protect)
    {
        fixed (byte* start = data)
        {
            var from = new Win32.Blob { Size = data.Length, Data = start };
            const uint withoutQuestions = 1;
            bool done = protect
                ? Win32.CryptProtectData(ref from, "OddClipboard", 0, 0, 0, withoutQuestions, out var to)
                : Win32.CryptUnprotectData(ref from, 0, 0, 0, 0, withoutQuestions, out to);
            if (!done)
                return null;
            var span = new Span<byte>(to.Data, to.Size);
            var result = span.ToArray();
            CryptographicOperations.ZeroMemory(span);
            Win32.LocalFree((nint)to.Data);
            return result;
        }
    }
}
