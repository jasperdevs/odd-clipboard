using System.Runtime.ExceptionServices;
using Avalonia.Headless;
using Avalonia.Threading;
using OddSnap;
using OddSnap.Desktop.Tests;
using OddSnap.Services;
using SkiaSharp;
using System.Windows;
using System.Windows.Controls;

namespace OddClipboard.Desktop.Tests;

/// <summary>The one thread that all windows of a program live on. They are only in memory. After OddSnap's AppThread.</summary>
internal static class AppThread
{
    private static readonly System.Collections.Concurrent.BlockingCollection<Action> Work = [];

    public static QuietDesktop Quiet { get; } = new();

    public static string DataFolder { get; } = Directory.CreateTempSubdirectory("oddclipboard-look-").FullName;

    static AppThread()
    {
        // Never the settings and the log of the person whose computer this is.
        Services.AppPaths.Override = DataFolder;
        var thread = new Thread(() =>
        {
            HostApp.Platform = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            OddSnap.Toolkit.Desktop.Current = Quiet;
            HostApp.PopupsStayInside = true;
            HostApp.Start();
            foreach (var work in Work.GetConsumingEnumerable())
                work();
        })
        { IsBackground = true, Name = "Windows" };
        thread.Start();
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(DataFolder, true); }
            catch (IOException) { }
        };
    }

    public static void Run(Action test)
    {
        Exception? problem = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try { test(); }
            catch (Exception ex) { problem = ex; }
            done.Set();
        });
        if (!done.Wait(TimeSpan.FromMinutes(3)))
            throw new TimeoutException("The window did not finish.");
        if (problem is not null)
            ExceptionDispatchInfo.Throw(problem);
    }

    /// <summary>Nothing runs the loop of the program here, and without it no timer is ever due.</summary>
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "PromoteTimers")]
    private static extern void StartDueTimers(Dispatcher dispatcher);

    public static void Settle()
    {
        for (int i = 0; i < 6; i++)
        {
            StartDueTimers(Dispatcher.UIThread);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>The app with its resources, in the look of one of the systems.</summary>
    public static void UseLook(bool mac, bool dark)
    {
        bool isNew = System.Windows.Application.Current is null || SystemLook.IsMac != mac;
        SystemLook.IsMac = OddSnap.Helpers.HotkeyFormatter.IsMacStyle = mac;
        // Nothing is behind the holes here, and the glass is one plain grey then.
        Quiet.Glass = mac ? OddSnap.Toolkit.GlassKind.Liquid : OddSnap.Toolkit.GlassKind.None;
        WindowTests.Demo.FilesApp = mac ? "Finder" : "Files";
        LocalizationService.ForgetLanguages();
        Quiet.IsDark = dark;
        Quiet.Accent = mac ? System.Drawing.Color.FromArgb(0, 122, 255) : System.Drawing.Color.FromArgb(0x35, 0x84, 0xE4);
        if (isNew)
        {
            var app = new App { OnlyHasResources = true };
            OddSnap.Presentation.Theme.OnSystemThemeChanged();
            App.ApplyFluentControlTheme();
            app.InitializeComponent();
        }

        OddSnap.Presentation.Theme.OnSystemThemeChanged();
        App.ApplyFluentControlTheme();
        Settle();
    }

    /// <summary>Glass has nothing behind it here. All pictures of the family have the same plain grey there.</summary>
    public static void PutGreyBehindTheGlass(Window window)
    {
        if (SystemLook.IsMac)
            window.Resources["PanelBackgroundBrush"] = new System.Windows.Media.SolidColorBrush(Quiet.IsDark ? System.Windows.Media.Color.FromRgb(0x26, 0x27, 0x2B) : System.Windows.Media.Color.FromRgb(0xEC, 0xEC, 0xEE));
    }

    /// <summary>The sidebar as the newest macOS has it, up to the edges, wherever the picture is made. All pictures of the family are like that.</summary>
    public static void PutSidebarToTheEdges(Window window)
    {
        if (!SystemLook.IsMac || window.FindName("SidebarPane") is not Border pane)
            return;
        bool narrow = window.FindName("TitleText") is FrameworkElement { Visibility: Visibility.Visible };
        (pane.Margin, pane.CornerRadius, pane.Padding) = (default, default, new Thickness(10, narrow ? 10 : 52, 10, 0));
        // There the menu is the system's own, and the chosen page has its blue.
        pane.Resources["NavSelectedBrush"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 122, 255));
        pane.Resources["NavSelectedTextBrush"] = System.Windows.Media.Brushes.White;
        pane.Resources["NavSelectedWeight"] = FontWeights.Normal;
        Settle();
    }

    /// <summary>What copies, selects all and undoes. The system decides it and not the look.</summary>
    public static Avalonia.Input.RawInputModifiers CommandKey => OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;

    private static Avalonia.Controls.TopLevel TopOf(Window window) => Avalonia.Controls.TopLevel.GetTopLevel(((ViewSurface)window.Surface!).View)!;

    public static void Type(Window window, string text)
    {
        TopOf(window).KeyTextInput(text);
        Settle();
    }

    public static void Press(Window window, Avalonia.Input.PhysicalKey key, Avalonia.Input.RawInputModifiers modifiers = default)
    {
        TopOf(window).KeyPressQwerty(key, modifiers);
        TopOf(window).KeyReleaseQwerty(key, modifiers);
        Settle();
    }

    /// <summary>What a window looks like now, in this many pixels per unit.</summary>
    public static void Save(Window window, string name, double scale = 0)
    {
        Settle();
        if (scale == 0)
            scale = double.TryParse(Environment.GetEnvironmentVariable("ODDCLIPBOARD_TEST_SCALE"), out double asked) ? asked : 1.5;
        if (Environment.GetEnvironmentVariable("ODDCLIPBOARD_TEST_PICTURES") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        Save(window.Surface!, Path.Combine(folder, name + ".png"), scale);
        // The menus that are open over it are pictures of their own.
        for (int i = 0; i < PopupSurface.All.Count; i++)
            Save(PopupSurface.All[i], Path.Combine(folder, $"{name}-menu{i + 1}.png"), scale);
    }

    private static void Save(Surface surface, string path, double scale)
    {
        var size = surface.Root.RenderSize;
        using var picture = new SKBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(picture))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)(scale / surface.Scale));
            surface.Draw(canvas);
        }

        using var file = File.Create(path);
        picture.Encode(file, SKEncodedImageFormat.Png, 100);
    }
}
