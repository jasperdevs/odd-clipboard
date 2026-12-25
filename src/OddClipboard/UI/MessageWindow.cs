using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>A small message in the corner, like those of OddSnap. It never takes the keyboard, and goes by itself.</summary>
internal sealed partial class MessageWindow : BareWindow
{
    private static MessageWindow? _open;
    private readonly DispatcherTimer _time;
    private readonly bool _stays;
    private readonly TextBlock _heading, _message;

    internal MessageWindow(string title, string text, string? action, Action? clicked, bool stays = false)
    {
        _stays = stays;
        Title = Parts.T(title);
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = UiChrome.UiFontFamily;
        OddSnapWindowChrome.Apply(this);
        NeverInFront();

        var heading = _heading = Parts.Line(Title, wraps: true);
        heading.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        var message = _message = Parts.Line(Parts.T(text), wraps: true);
        message.Margin = new Thickness(0, 2, 0, 0);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        var words = new StackPanel { Children = { heading, message }, MaxWidth = 292, HorizontalAlignment = HorizontalAlignment.Left };
        if (stays)
        {
            // What it says changes, and a window that jumps in the corner each time is a nuisance.
            words.Width = words.MaxWidth;
            (message.TextWrapping, message.TextTrimming) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis);
        }

        if (action is not null)
        {
            var button = WindowParts.Answer(action, () =>
            {
                Close();
                clicked?.Invoke();
            });
            button.Margin = new Thickness(0, 12, 0, 4);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            words.Children.Add(button);
        }

        var close = Parts.IconButton("\uE711", "Close", Close, Sizes.SmallIcon);
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Margin = new Thickness(8, -4, -4, 0);
        DockPanel.SetDock(close, Dock.Right);
        var content = new Border { BorderThickness = Look.Outline, Padding = new Thickness(16, 12, 12, 12), MinWidth = 196, MaxWidth = 360, Child = new DockPanel { Children = { close, words } } };
        content.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeColorFlyoutBrush");
        Content = content;
        Parts.Read(this);
        UiScale.ApplyToWindow(this, content, scaleWindowBounds: false);

        SizeChanged += (_, _) => PutInCorner();
        Loaded += (_, _) => PutInCorner();
        // Time to read it. One with a button waits longer.
        _time = new DispatcherTimer { Interval = TimeSpan.FromSeconds(action is null ? Math.Max(4, message.Text.Length / 14.0) : 10) };
        _time.Tick += (_, _) => Close();
        if (!stays)
        {
            Loaded += (_, _) => _time.Start();
            MouseEnter += (_, _) => _time.Stop();
            MouseLeave += (_, _) => _time.Start();
        }

        Closed += (_, _) =>
        {
            _time.Stop();
            if (_open == this)
                _open = null;
            Services.Running.Current?.RestSoon();
        };
    }

    /// <summary>For one that stays: it says something else now, in as many lines as before. Both are translated already.</summary>
    public void Say(string title, string text) => (Title, _heading.Text, _message.Text) = (title, title, text);

    /// <summary>The texts are translated here. A new one takes the place of the last.</summary>
    public static void Show(string title, string text, string? action = null, Action? clicked = null)
    {
        _open?.Close();
        _open = new MessageWindow(title, text, action, clicked);
        _open.Show();
    }

    /// <summary>The last message goes, for one that stays.</summary>
    public static void MakeRoom() => _open?.Close();

    partial void NeverInFront();

    private void PutInCorner()
    {
        var area = WindowPlacement.WorkAreaOf(this);
        // Above the one that stays, and not on top of it.
        double below = System.Windows.Application.Current?.Windows.OfType<MessageWindow>().Where(other => other != this && !_stays && other is { _stays: true, IsVisible: true }).Sum(other => other.ActualHeight + 8) ?? 0;
        WindowPlacement.Put(this, area.Right - ActualWidth - 8, area.Bottom - ActualHeight - 8 - below);
    }
}
