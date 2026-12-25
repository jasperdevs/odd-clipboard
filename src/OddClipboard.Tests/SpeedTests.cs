using System.Diagnostics;

namespace OddClipboard.Tests;

/// <summary>
/// The main jobs stay quick. The limits are about twenty times what docs-internal/SPEED.md has, so that a slow or busy
/// machine doesn't fail, but something that grows much faster than the history does.
/// </summary>
public class SpeedTests
{
    private static double Best(int times, Action work) => Enumerable.Range(0, times).Min(_ =>
    {
        var watch = Stopwatch.StartNew();
        work();
        return watch.Elapsed.TotalMilliseconds;
    });

    [Fact]
    public void A_search_in_ten_thousand_copies_keeps_up_with_typing()
    {
        ClipEntry[] entries = [.. MadeUp.Texts(10_000).Select((text, i) => new ClipEntry { Id = i + 1, Text = text })];
        Assert.InRange(Best(2, () =>
        {
            Searcher.Rest();
            Searcher.Find(entries, "warm");
        }), 0, 1000);
        foreach (var query in new[] { "meeting thursday", "cofee", "gardn weekned", "xqzwvk" })
            Assert.InRange(Best(3, () => Searcher.Find(entries, query)), 0, 100);
    }

    [Fact]
    public void A_picture_of_a_large_screen_is_ready_in_a_moment()
    {
        byte[] bitmap = Dib.Write(MadeUp.Screenshot(3840, 2160));
        Assert.InRange(Best(2, () => Assert.NotNull(PictureFiles.FromBitmap(bitmap))), 0, 1500);
    }
}
