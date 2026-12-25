using System.Threading.Channels;

namespace OddClipboard.Services;

/// <summary>
/// Reads the words in copied pictures, so that search finds them. It uses what the system has for that and nothing goes
/// anywhere else. One picture at a time, at low priority, after the copy was kept.
/// </summary>
internal sealed partial class PictureReader : IDisposable
{
    private readonly Channel<long> _waiting = Channel.CreateUnbounded<long>();
    private readonly History _history;
    private readonly Func<bool> _wanted;
    private readonly CancellationTokenSource _stop = new();

    public PictureReader(History history, Func<bool> wanted)
    {
        _history = history;
        _wanted = wanted;
        new Thread(Work) { IsBackground = true, Name = "Words in pictures", Priority = ThreadPriority.Lowest }.Start();
    }

    public void Add(ClipEntry entry)
    {
        if (entry is { Kind: ClipKind.Image, PictureText: null })
            _waiting.Writer.TryWrite(entry.Id);
    }

    private void Work()
    {
        try
        {
            while (_waiting.Reader.WaitToReadAsync(_stop.Token).AsTask().GetAwaiter().GetResult())
                while (_waiting.Reader.TryRead(out long id))
                    Read(id);
        }
        catch (OperationCanceledException) { }
    }

    private void Read(long id)
    {
        try
        {
            if (!_wanted() || _history.Find(id) is not { PictureText: null } entry || entry.Width < 24 || entry.Height < 12 || _history.Load(id)?.Get(ClipFormats.Png) is not { } png)
                return;
            // Nothing in it is an answer too, and then it is not read again after a restart. Null means it could not be read.
            if (ReadText(png, entry.Width, entry.Height)?.Trim() is { } text)
                _history.SetPictureText(id, text);
        }
        catch (Exception ex)
        {
            Log.Warning("pictures.read", ex.Message, ex);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _waiting.Writer.TryComplete();
    }
}
