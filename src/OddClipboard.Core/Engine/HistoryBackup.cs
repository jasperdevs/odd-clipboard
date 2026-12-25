using System.Buffers.Binary;
using System.Security.Cryptography;

namespace OddClipboard;

/// <summary>
/// The whole history in one file, for another computer or in case this one breaks. Each copy in it is encrypted with a key
/// made from a password.
/// </summary>
public static class HistoryBackup
{
    private static ReadOnlySpan<byte> Start => "OddClipboard history 1\n"u8;
    private const string Place = "backup.";

    /// <summary>Secrets are not in it, as they are never written to a disk.</summary>
    /// <returns>How many copies are in it.</returns>
    public static int Export(History history, Stream to, string password)
    {
        if (password.Length < 8)
            throw new SyncProblem("Use a password with 8 letters or more.");
        var salt = RandomNumberGenerator.GetBytes(16);
        using var vault = new Vault(FolderSync.KeyOf(password, salt));
        to.Write(Start);
        to.Write(salt);
        Part(vault.Protect("OddClipboard"u8, Place));
        int count = 0;
        // The oldest first, so that they come back in the same order.
        foreach (var entry in history.Entries.Reverse())
            if (!entry.IsSensitive && history.Load(entry.Id) is { } content)
                Part(FolderSync.Pack(vault, entry, content, Place + count++));
        // The end, so that a file that was cut off is noticed.
        Part(vault.Protect(BitConverter.GetBytes(count), Place + "end"));
        return count;

        void Part(byte[] data)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
            to.Write(length);
            to.Write(data);
        }
    }

    /// <summary>Adds what is in the file. What is here already stays, once.</summary>
    /// <returns>How many copies were in it, and whether the file ended too early.</returns>
    public static (int Count, bool IsWhole) Import(History history, Stream from, string password)
    {
        var start = new byte[Start.Length];
        var salt = new byte[16];
        if (from.ReadAtLeast(start, start.Length, false) < start.Length || !start.AsSpan().SequenceEqual(Start) || from.ReadAtLeast(salt, 16, false) < 16 || Part() is not { } check)
            throw new SyncProblem("That file has no history of OddClipboard in it.");
        using var vault = new Vault(FolderSync.KeyOf(password, salt));
        try
        {
            vault.Open(check, Place);
        }
        catch (CryptographicException)
        {
            throw new SyncProblem("This is not the password of that file.");
        }

        int count = 0;
        while (Part() is { } data)
        {
            if (FolderSync.Unpack(vault, data, Place + count) is not { } read)
                return (count, IsEnd(vault, data, count));
            history.Bring(read.Content, news => FolderSync.Say(read.About, news));
            count++;
        }

        return (count, false);

        byte[]? Part()
        {
            var length = new byte[4];
            if (from.ReadAtLeast(length, 4, false) < 4)
                return null;
            int size = BinaryPrimitives.ReadInt32LittleEndian(length);
            if (size is <= 0 or >= 1 << 30)
                return null;
            var data = new byte[size];
            return from.ReadAtLeast(data, size, false) == size ? data : null;
        }
    }

    private static bool IsEnd(Vault vault, byte[] data, int count)
    {
        try
        {
            return BitConverter.ToInt32(vault.Open(data, Place + "end")) == count;
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
