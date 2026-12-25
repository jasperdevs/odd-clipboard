using System.Buffers.Binary;
using System.Text;

namespace OddClipboard.Commands;

/// <summary>How a command ended. The same in every Odd app, and the help lists them.</summary>
public static class ExitCode
{
    public const int Done = 0, Failed = 1, NotUnderstood = 2, NeedsYes = 3, Stopped = 130;
}

/// <summary>Something the person who typed the command can do something about. The text is what they see.</summary>
public sealed class CommandProblem(string text, int code = ExitCode.Failed) : Exception(text)
{
    public int Code { get; } = code;
}

/// <summary>The other end of the pipe or the terminal is gone, so there is nobody to tell anything.</summary>
public sealed class TerminalGoneException(Exception inner) : IOException(inner.Message, inner);

/// <summary>What a command reads and writes. The terminal can be that of another process, see <see cref="Talk"/>.</summary>
public interface ICommandIo
{
    /// <summary>File names without a folder start here.</summary>
    string Folder { get; }
    bool ShowsOutput { get; }
    bool HasInput { get; }

    /// <summary>Whether somebody sits there who can answer.</summary>
    bool CanAsk { get; }

    /// <summary>The result, and nothing else.</summary>
    void Write(ReadOnlySpan<byte> bytes);

    /// <summary>Notes and problems, beside the result.</summary>
    void Note(string line);
    bool Ask(string question);

    /// <summary>All that is piped in. Throws a <see cref="CommandProblem"/> when it is more than this.</summary>
    byte[] ReadInput(long most);
}

/// <summary>The terminal of this process.</summary>
public sealed class ConsoleIo : ICommandIo, IDisposable
{
    private readonly Stream _output = Console.OpenStandardOutput();
    private readonly TextWriter _notes = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };

    public ConsoleIo()
    {
        try
        {
            // What is written is UTF-8. Only Windows has to be told.
            if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected)
                Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch (IOException) { }
    }

    public string Folder { get; } = Environment.CurrentDirectory;
    public bool ShowsOutput { get; } = !Console.IsOutputRedirected;
    public bool HasInput { get; } = Console.IsInputRedirected;
    public bool CanAsk => !Console.IsInputRedirected && !Console.IsErrorRedirected;

    public void Write(ReadOnlySpan<byte> bytes)
    {
        try { _output.Write(bytes); }
        catch (IOException ex) { throw new TerminalGoneException(ex); }
    }

    public void Note(string line) => _notes.WriteLine(line);

    public bool Ask(string question)
    {
        _notes.Write(question + " [y/N] ");
        return IsYes(Console.ReadLine());
    }

    internal static bool IsYes(string? answer) => answer?.Trim().ToLowerInvariant() is "y" or "yes";

    public byte[] ReadInput(long most)
    {
        using var input = Console.OpenStandardInput();
        return ReadAll(input, most);
    }

    internal static byte[] ReadAll(Stream input, long most)
    {
        using var all = new MemoryStream();
        var piece = new byte[81920];
        for (int count; (count = input.Read(piece)) > 0;)
        {
            all.Write(piece, 0, count);
            if (all.Length > most)
                throw TooMuch(most);
        }

        return all.ToArray();
    }

    internal static CommandProblem TooMuch(long most) => new($"That is more than {most / 1024 / 1024} MB. You can keep larger copies with: oddclipboard settings largest-megabytes 512");

    public void Dispose()
    {
        _output.Flush();
        _output.Dispose();
    }
}

/// <summary>
/// The open app does what a command says, so that its list, its settings and the command always show the same. The command
/// sends its words through a pipe that only this user can open, and gets the output back. Each message is one letter, the
/// length in four bytes, and that many bytes. The command of Windows, in command/src/main.rs, speaks the same.
/// </summary>
public static class Talk
{
    internal const byte Words = (byte)'R', Input = (byte)'I', InputEnds = (byte)'E', InputIsTooMuch = (byte)'T', Yes = (byte)'Y', No = (byte)'N';
    internal const byte Output = (byte)'O', Notes = (byte)'P', WantsInput = (byte)'I', Question = (byte)'A', Ends = (byte)'X';
    private const int LargestMessage = 16 * 1024 * 1024, Piece = 256 * 1024;

    /// <summary>For the side that has the terminal. Returns the exit code.</summary>
    public static int Send(Stream pipe, IReadOnlyList<string> arguments, ICommandIo io)
    {
        using (var words = new MemoryStream())
        {
            var length = new byte[4];
            words.WriteByte((byte)((io.ShowsOutput ? 1 : 0) | (io.HasInput ? 2 : 0) | (io.CanAsk ? 4 : 0)));
            foreach (var word in (IEnumerable<string>)[io.Folder, .. arguments])
            {
                var bytes = Encoding.UTF8.GetBytes(word);
                BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
                words.Write(length);
                words.Write(bytes);
            }

            Put(pipe, Words, words.ToArray());
        }

        while (true)
        {
            var (kind, data) = Get(pipe);
            switch (kind)
            {
                case Output:
                    io.Write(data);
                    break;
                case Notes:
                    io.Note(Encoding.UTF8.GetString(data));
                    break;
                case Question:
                    Put(pipe, io.Ask(Encoding.UTF8.GetString(data)) ? Yes : No, []);
                    break;
                case WantsInput:
                    byte[] all;
                    try
                    {
                        all = io.ReadInput(BinaryPrimitives.ReadInt64LittleEndian(data));
                    }
                    catch (CommandProblem)
                    {
                        Put(pipe, InputIsTooMuch, []);
                        break;
                    }

                    for (int at = 0; at < all.Length; at += Piece)
                        Put(pipe, Input, all.AsSpan(at, Math.Min(Piece, all.Length - at)));
                    Put(pipe, InputEnds, []);
                    break;
                case Ends:
                    return BinaryPrimitives.ReadInt32LittleEndian(data);
                default:
                    throw new IOException("OddClipboard answered something else.");
            }
        }
    }

    /// <summary>For the side that does it. <paramref name="run"/> gets the words and the terminal at the other end.</summary>
    public static void Answer(Stream pipe, Func<string[], ICommandIo, int> run)
    {
        var (kind, data) = Get(pipe);
        if (kind != Words || data.Length < 1)
            throw new IOException("That was no command.");
        var words = new List<string>();
        for (int at = 1; at < data.Length;)
        {
            int length = data.Length - at >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at)) : -1;
            at += 4;
            if (length < 0 || length > data.Length - at)
                throw new IOException("That was no command.");
            words.Add(Encoding.UTF8.GetString(data, at, length));
            at += length;
        }

        if (words.Count == 0)
            throw new IOException("That was no command.");
        int code = run([.. words.Skip(1)], new FarIo(new Far(pipe), words[0], data[0]));
        var end = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(end, code);
        Put(pipe, Ends, end);
    }

    /// <summary>The pipe, with errors that can't be taken for those of files.</summary>
    private sealed class Far(Stream pipe)
    {
        public void Put(byte kind, ReadOnlySpan<byte> data)
        {
            try { Talk.Put(pipe, kind, data); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { throw new TerminalGoneException(ex); }
        }

        public (byte Kind, byte[] Data) Get()
        {
            try { return Talk.Get(pipe); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { throw new TerminalGoneException(ex); }
        }
    }

    private sealed class FarIo(Far pipe, string folder, byte flags) : ICommandIo
    {
        public string Folder => folder;
        public bool ShowsOutput => (flags & 1) != 0;
        public bool HasInput => (flags & 2) != 0;
        public bool CanAsk => (flags & 4) != 0;

        public void Write(ReadOnlySpan<byte> bytes)
        {
            for (int at = 0; at < bytes.Length; at += Piece)
                pipe.Put(Output, bytes.Slice(at, Math.Min(Piece, bytes.Length - at)));
        }

        public void Note(string line) => pipe.Put(Notes, Encoding.UTF8.GetBytes(line));

        public bool Ask(string question)
        {
            pipe.Put(Question, Encoding.UTF8.GetBytes(question));
            return pipe.Get().Kind == Yes;
        }

        public byte[] ReadInput(long most)
        {
            var limit = new byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(limit, most);
            pipe.Put(WantsInput, limit);
            using var all = new MemoryStream();
            while (true)
            {
                var (kind, data) = pipe.Get();
                if (kind == InputEnds)
                    return all.ToArray();
                if (kind != Input || all.Length + data.Length > most)
                    throw ConsoleIo.TooMuch(most);
                all.Write(data);
            }
        }
    }

    private static void Put(Stream pipe, byte kind, ReadOnlySpan<byte> data)
    {
        var message = new byte[5 + data.Length];
        message[0] = kind;
        BinaryPrimitives.WriteInt32LittleEndian(message.AsSpan(1), data.Length);
        data.CopyTo(message.AsSpan(5));
        pipe.Write(message);
        pipe.Flush();
    }

    private static (byte Kind, byte[] Data) Get(Stream pipe)
    {
        var head = new byte[5];
        pipe.ReadExactly(head);
        int length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(1));
        if (length is < 0 or > LargestMessage)
            throw new IOException("That message is too long.");
        var data = new byte[length];
        pipe.ReadExactly(data);
        return (head[0], data);
    }
}
