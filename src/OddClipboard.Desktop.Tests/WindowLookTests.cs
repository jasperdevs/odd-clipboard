using OddClipboard.WindowTests;
using Xunit;

namespace OddClipboard.Desktop.Tests;

/// <summary>Every window opens in the look of both systems.</summary>
public class WindowLookTests
{
    public static TheoryData<string, bool, bool> All()
    {
        var all = new TheoryData<string, bool, bool>();
        foreach (var mac in (bool[])[true, false])
            foreach (var dark in (bool[])[true, false])
                foreach (var name in Demo.Windows)
                    all.Add(name, mac, dark);
        return all;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Opens(string name, bool mac, bool dark) => AppThread.Run(() =>
    {
        AppThread.UseLook(mac, dark);
        var running = Demo.Start(empty: name == "ClipboardEmpty");
        var window = Demo.Open(name, running);
        AppThread.PutGreyBehindTheGlass(window);
        AppThread.PutSidebarToTheEdges(window);
        // The small pictures in the list come a moment later.
        for (int i = 0; i < 15; i++)
        {
            Thread.Sleep(10);
            AppThread.Settle();
        }

        AppThread.Save(window, $"{(mac ? "mac" : "linux")}-{(dark ? "dark" : "light")}-{name}");
        Assert.True(window.IsVisible);
        Assert.InRange(window.ActualWidth, 100, 1920);
        Assert.InRange(window.ActualHeight, 60, 1080);
        window.Close();
        AppThread.Settle();
    });
}
