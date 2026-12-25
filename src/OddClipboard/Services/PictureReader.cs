using System.Threading.Channels;

namespace OddClipboard.Services;

/// <summary>
/// Reads the words in copied pictures, so that search finds them. It uses what the system has for that and nothing goes
/// anywhere else. One picture at a time, at low priority, however it came into the history.
/// </summary>
internal sealed partial class PictureReader : IDisposable
{
    private readonly Channel<bool> _news = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly HashSet<long> _tried = []; // only on its own thread
    private readonly History _history;
    private readonly Func<bool> _wanted;
    private readonly CancellationTokenSource _stop = new();

    public PictureReader(History history, Func<bool> wanted)
    {
        _history = history;
        _wanted = wanted;
        new Thread(Work) { IsBackground = true, Name = "Words in pictures", Priority = ThreadPriority.Lowest }.Start();
    }

    /// <summary>Something changed, so there may be pictures that were not read yet.</summary>
    public void Look() => _news.Writer.TryWrite(true);

    private void Work()
    {
        try
        {
            while (_news.Reader.WaitToReadAsync(_stop.Token).AsTask().GetAwaiter().GetResult())
            {
                _news.Reader.TryRead(out _);
                // The newest first, and one that comes meanwhile before the older ones.
                while (_wanted() && !_stop.IsCancellationRequested && _history.Entries.FirstOrDefault(entry => entry is { Kind: ClipKind.Image, PictureText: null } && !_tried.Contains(entry.Id)) is { } next)
                {
                    _tried.Add(next.Id);
                    Read(next.Id);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Read(long id)
    {
        try
        {
            if (_history.Find(id) is not { PictureText: null } entry || entry.Width < 24 || entry.Height < 12 || _history.Load(id)?.Get(ClipFormats.Png) is not { } png)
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
        _news.Writer.TryComplete();
    }
}
