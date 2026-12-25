using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OddClipboard.WindowTests;
using OddSnap;
using OddSnap.Presentation;
using Xunit;

namespace OddClipboard.Windows.Tests;

/// <summary>Every window opens and is drawn.</summary>
public class WindowLookTests
{
    public static TheoryData<string, bool> All()
    {
        var all = new TheoryData<string, bool>();
        foreach (var dark in (bool[])[true, false])
            foreach (var name in Demo.Windows)
                all.Add(name, dark);
        return all;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Opens(string name, bool dark) => AppThread.Run(() =>
    {
        AppThread.UseLook(dark);
        var running = Demo.Start(empty: name == "ClipboardEmpty");
        var window = Demo.Open(name, running);
        AppThread.UseLook(dark); // it looked at the setting of Windows when it came to the front
        AppThread.Settle();
        AppThread.Save(window, $"windows-{(dark ? "dark" : "light")}-{name}");
        Assert.InRange(window.ActualWidth, 100, 1920);
        Assert.InRange(window.ActualHeight, 60, 1080);
        window.Close();
        AppThread.Settle();
    });
}

/// <summary>The one thread that all windows live on.</summary>
internal static class AppThread
{
    private static readonly Dispatcher Windows = Start();

    private static Dispatcher Start()
    {
        string folder = Services.AppPaths.Override = Directory.CreateTempSubdirectory("oddclipboard-look-").FullName;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(folder, true); }
            catch (IOException) { }
        };
        using var ready = new ManualResetEventSlim();
        Dispatcher? dispatcher = null;
        var thread = new Thread(() =>
        {
            // Its pictures are in the app. WPF looks for them in the program that runs, which is the test, and only lets that be set once.
            typeof(System.Windows.Application).GetField("_resourceAssembly", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.SetValue(null, typeof(OddSnap.App).Assembly);
            var app = new OddSnap.App { OnlyHasResources = true };
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.InitializeComponent();
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Windows" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Wait(TimeSpan.FromSeconds(60)))
            throw new TimeoutException("The app did not start.");
        return dispatcher!;
    }

    public static void Run(Action test)
    {
        Exception? problem = null;
        Windows.Invoke(() =>
        {
            try { test(); }
            catch (Exception ex) { problem = ex; }
        });
        if (problem is not null)
            ExceptionDispatchInfo.Throw(problem);
    }

    /// <summary>Until nothing is left to do.</summary>
    public static void Settle()
    {
        var frame = new DispatcherFrame();
        var end = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.ApplicationIdle, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        end.Stop();
    }

    public static void UseLook(bool dark)
    {
        // The app only follows Windows, and tests must not change what Windows is set to.
        typeof(Theme).GetProperty(nameof(Theme.IsDark))!.SetValue(null, dark);
        OddSnap.App.ShowTheme();
        Theme.ApplyTo(System.Windows.Application.Current.Resources);
        (typeof(Theme).GetField(nameof(Theme.Changed), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null) as Action)?.Invoke();
        Settle();
    }

    public static void Save(Window window, string name, double scale = 1.5)
    {
        if (Environment.GetEnvironmentVariable("ODDCLIPBOARD_TEST_PICTURES") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        var content = (FrameworkElement)VisualTreeHelper.GetChild(window, 0); // with the margins of what is in it
        var visual = new DrawingVisual();
        var size = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(window.Background is SolidColorBrush { Color.A: > 0 } back ? back : (System.Windows.Media.Brush)window.FindResource("SolidBackgroundFillColorBaseBrush"), null, size);
            drawing.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, size);
        }

        var picture = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
