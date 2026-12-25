using System.Windows;
using OddClipboard.Services;
using OddClipboard.UI;
using OddSnap.Services;
using OddSnap.UI;

namespace OddSnap;

/// <summary>
/// The app. It has OddSnap's name here because it is the class behind OddSnap's App.xaml, which holds the styles,
/// title bars and fonts that every window of the family uses. Everything of OddClipboard itself is in OddClipboard.*.
/// </summary>
public partial class App : Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        StartTimes.Reached("code");
        var velopack = Velopack.VelopackApp.Build();
        // Velopack removes its own files. What OddClipboard registered goes with them, so nothing points at a file that is gone.
        if (OperatingSystem.IsWindows())
        {
            velopack.OnAfterInstallFastCallback(_ => TerminalCommand.TrySet(true));
            velopack.OnBeforeUninstallFastCallback(_ =>
            {
                StartEntry.TrySet(false);
                TerminalCommand.TrySet(false);
            });
        }

        velopack.Run();
        StartTimes.Reached("updates");

        if (args is [CommandHost.ServeArgument, var pipe])
            return CommandHost.Serve(pipe);
        // Started at sign-in there is nothing to show. Started again by hand, the window opens.
        bool inBackground = args.Contains(StartEntry.BackgroundArgument);
        var words = args.Where(word => word != StartEntry.BackgroundArgument && !word.StartsWith("-psn", StringComparison.Ordinal)).ToArray();
        if (words.Length > 0)
            return CommandHost.Run(words);

        // What holds the place may be a command that is about to finish, and does not answer.
        while (!SingleInstance.TryBecomeTheOne(TimeSpan.FromSeconds(0.3)))
            if (inBackground ? SingleInstance.Tell("log", "--quiet") : SingleInstance.Tell("show"))
                return 0;

        PrepareSystem();
        var app = new App { IsStartedByHand = !inBackground };
        app.InitializeComponent();
        StartTimes.Reached("styles");
        app.Run();
        SingleInstance.Release();
        return 0;
    }

    /// <summary>Nothing on Windows. Linux and macOS start here what their windows and pictures need.</summary>
    static partial void PrepareSystem();

    /// <summary>For tests, which need the styles and must not start the rest.</summary>
    internal bool OnlyHasResources { get; init; }
    internal bool IsStartedByHand { get; init; }

    private Running? _running;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (OnlyHasResources)
            return;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, problem) =>
        {
            Log.Error("app.unhandled", problem.Exception);
            problem.Handled = true; // one window that fails must not take the history with it
        };
        AppDomain.CurrentDomain.UnhandledException += (_, problem) =>
        {
            if (problem.ExceptionObject is Exception exception)
                Log.Error("app.crash", exception);
        };
        TaskScheduler.UnobservedTaskException += (_, problem) => Log.Error("app.task", problem.Exception);

        Helpers.UiChrome.UseQuickToolTips();
        WheelScrolling.Register();
        _running = Running.Start(IsStartedByHand);
    }

    /// <summary>The colors, language and size of everything. Also for the windows in tests.</summary>
    internal static void ApplyLook(string language, double scale)
    {
        LocalizationService.ApplyCurrentCulture(language);
        UiScale.Set(scale);
        Theme.Refresh();
        ApplyFluentControlTheme();
    }

    internal static void FollowTheme() => Theme.Changed += ApplyFluentControlTheme;

    internal static void ShowTheme() => ApplyFluentControlTheme();

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        _running?.Dispose();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _running?.Dispose();
        base.OnExit(e);
    }
}
