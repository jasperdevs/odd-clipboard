using System.Security.Cryptography;
using System.Text;

namespace OddClipboard;

/// <summary>Encrypts what goes to disk with AES-256-GCM. What it is part of is mixed in, so rows can't be swapped around.</summary>
public sealed class Vault(byte[] key) : IDisposable
{
    private const int Nonce = 12, Tag = 16;
    private readonly AesGcm _aes = new(key, Tag);
    private readonly byte[] _hashKey = HMACSHA256.HashData(key, "OddClipboard: same copy"u8);

    public byte[] Protect(ReadOnlySpan<byte> data, string place)
    {
        var result = new byte[Nonce + Tag + data.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, Nonce));
        lock (_aes)
            _aes.Encrypt(result.AsSpan(0, Nonce), data, result.AsSpan(Nonce + Tag), result.AsSpan(Nonce, Tag), Encoding.UTF8.GetBytes(place));
        return result;
    }

    /// <exception cref="CryptographicException">It was changed, or belongs to another key.</exception>
    public byte[] Open(ReadOnlySpan<byte> data, string place)
    {
        if (data.Length < Nonce + Tag)
            throw new CryptographicException("Too short to be ours.");
        var result = new byte[data.Length - Nonce - Tag];
        lock (_aes)
            _aes.Decrypt(data[..Nonce], data[(Nonce + Tag)..], data.Slice(Nonce, Tag), result, Encoding.UTF8.GetBytes(place));
        return result;
    }

    /// <summary>The same for two equal copies, and says nothing about them to anyone without the key.</summary>
    public string HashOf(ReadOnlySpan<byte> data) => Convert.ToHexString(HMACSHA256.HashData(_hashKey, data));

    public void Dispose() => _aes.Dispose();
}

/// <summary>Where the key of the history is.</summary>
public enum KeyPlace
{
    /// <summary>With the system: Windows' data protection, the Keychain of macOS or the keyring of the Linux desktop.</summary>
    System,

    /// <summary>In a file only the user can read, because the system has nothing better.</summary>
    File
}

/// <summary>Gets the key of the history from the system, and makes one the first time.</summary>
public interface IKeyStore
{
    /// <summary>Null when there is none yet.</summary>
    /// <exception cref="KeyUnavailableException">There may be one, but the system does not give it now.</exception>
    byte[]? Load();
    void Save(byte[] key);
    KeyPlace Place { get; }

    /// <summary>Before a new key is saved: one that is there but can't be opened is kept under another name.</summary>
    void PutAside() { }
}

public sealed class KeyUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>A key in a file, readable only by the user. The last resort, and what the settings say when it is used.</summary>
public sealed class FileKeyStore(string path) : IKeyStore
{
    public KeyPlace Place => KeyPlace.File;

    public byte[]? Load()
    {
        try
        {
            return File.Exists(path) && File.ReadAllBytes(path) is { Length: 32 } key ? key : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new KeyUnavailableException("The key file can't be read.", ex);
        }
    }

    public void Save(byte[] key) => WriteOnlyForUser(path, key);
    public void PutAside() => PutAside(path);

    internal static void PutAside(string path)
    {
        if (File.Exists(path))
            File.Move(path, Path.Combine(Path.GetDirectoryName(path)!, $"history-unreadable-{DateTime.Now:yyyyMMdd-HHmmss-fff}.key"));
    }

    internal static void WriteOnlyForUser(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var temporary = path + ".new";
        File.Delete(temporary);
        using (var file = new FileStream(temporary, options))
        {
            file.Write(data);
            file.Flush(flushToDisk: true);
        }

        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>For tests and for a history that is only in memory.</summary>
public sealed class MemoryKeyStore : IKeyStore
{
    private byte[]? _key;
    public KeyPlace Place => KeyPlace.System;
    public byte[]? Load() => _key;
    public void Save(byte[] key) => _key = key;
}
