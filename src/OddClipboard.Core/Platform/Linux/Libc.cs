using System.Runtime.InteropServices;

namespace OddClipboard.Platform.Linux;

internal static unsafe partial class Libc
{
    [StructLayout(LayoutKind.Sequential)] public struct PollItem { public int File; public short Wanted, Got; }
    [StructLayout(LayoutKind.Sequential)] public struct Part { public byte* Start; public nuint Length; }
    [StructLayout(LayoutKind.Sequential)] public struct Header { public void* Name; public uint NameLength; public Part* Parts; public nuint PartCount; public void* Control; public nuint ControlLength; public int Flags; }

    [LibraryImport("libc", SetLastError = true)] public static partial int poll(PollItem* items, nuint count, int milliseconds);
    [LibraryImport("libc", SetLastError = true)] public static partial int pipe2(int* ends, int flags);
    [LibraryImport("libc", SetLastError = true)] public static partial nint read(int file, byte* data, nuint length);
    [LibraryImport("libc", SetLastError = true)] public static partial nint write(int file, byte* data, nuint length);
    [LibraryImport("libc", SetLastError = true)] public static partial int close(int file);
    [LibraryImport("libc", SetLastError = true)] public static partial int socket(int domain, int type, int protocol);
    [LibraryImport("libc", SetLastError = true)] public static partial int connect(int file, byte* address, uint length);
    [LibraryImport("libc", SetLastError = true)] public static partial nint sendmsg(int file, Header* message, int flags);
    [LibraryImport("libc", SetLastError = true)] public static partial nint recvmsg(int file, Header* message, int flags);
    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)] public static partial int memfd_create(string name, uint flags);
    public const int CloseOnExec = 0x80000, NonBlocking = 0x800;

    public static (int Read, int Write) Pipe(int flags = CloseOnExec)
    {
        int* ends = stackalloc int[2];
        return pipe2(ends, flags) == 0 ? (ends[0], ends[1]) : throw new IOException("No pipe.");
    }

    /// <summary>Everything until the other side closes it. Null when it takes too long or is too large.</summary>
    public static byte[]? ReadAll(int file, long largest, int milliseconds, out bool tooLarge)
    {
        tooLarge = false;
        long end = Environment.TickCount64 + milliseconds;
        using var result = new MemoryStream();
        var part = new byte[65536];
        while (true)
        {
            var item = new PollItem { File = file, Wanted = 1 };
            int left = (int)Math.Max(0, end - Environment.TickCount64);
            if (left == 0 || poll(&item, 1, left) <= 0)
                return null;
            nint count;
            fixed (byte* start = part)
                count = read(file, start, (nuint)part.Length);
            if (count == 0)
                return result.ToArray();
            if (count < 0)
                return null;
            result.Write(part, 0, (int)count);
            if (result.Length > largest)
            {
                tooLarge = true;
                return null;
            }

            // It is coming, so it may take as long as it needs.
            end = Math.Max(end, Environment.TickCount64 + milliseconds);
        }
    }

    public static void WriteAll(int file, byte[] data)
    {
        fixed (byte* start = data)
            for (nint at = 0; at < data.Length;)
            {
                var item = new PollItem { File = file, Wanted = 4 };
                if (poll(&item, 1, 30_000) <= 0)
                    return;
                nint count = write(file, start + at, (nuint)(data.Length - at));
                if (count <= 0)
                    return;
                at += count;
            }
    }
}
