using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Image = System.Windows.Controls.Image;
using TextBlock = System.Windows.Controls.TextBlock;

namespace OddClipboard.UI;

/// <summary>A small message in the corner, once after an update, with the notes of this version. After OddSnap's window of that name.</summary>
internal sealed class WhatsNewWindow : BareWindow
{
    public WhatsNewWindow(IReadOnlyList<ReleaseNote> notes, Action hideForever)
    {
        Title = Parts.T("What's new in OddClipboard");
        Width = Sizes.DialogWidth;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false; // it must not take the keyboard from what someone is doing
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = UiChrome.UiFontFamily;
        OddSnapWindowChrome.Apply(this);
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        var logo = new Image { Source = AppLogo.Picture, Width = 32, Height = 32, Margin = new Thickness(0, 0, 12, 0) };
        var title = Parts.Line(Title, Sizes.Subtitle, wraps: true);
        title.FontWeight = FontWeights.SemiBold;
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        DockPanel.SetDock(logo, Dock.Left);
        var layout = new StackPanel();
        layout.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 16), Children = { logo, title } });

        var list = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        foreach (var note in notes)
        {
            var text = Parts.Line("", wraps: true);
            if (note.IsHeading)
            {
                text.Text = note.Text;
                text.FontWeight = FontWeights.SemiBold;
                text.Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 8, 0, 8);
                AutomationProperties.SetHeadingLevel(text, AutomationHeadingLevel.Level2);
                list.Children.Add(text);
                continue;
            }

            if (note.Label.Length > 0)
                text.Inlines.Add(new Run(note.Label + " ") { FontWeight = FontWeights.SemiBold });
            text.Inlines.Add(new Run(note.Text));
            var dot = new TextBlock { Text = "•", FontSize = Sizes.Text, Width = 16 };
            DockPanel.SetDock(dot, Dock.Left);
            list.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { dot, text } });
        }

        layout.Children.Add(new ScrollViewer { MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });

        var hide = WindowParts.Answer("Don't show again", () =>
        {
            hideForever();
            Close();
        });
        var website = WindowParts.Answer("Website", () =>
        {
            AppInfo.Open(AppInfo.Website);
            Close();
        });
        var close = WindowParts.Answer("Close", Close, does: true, cancels: true);
        hide.Margin = website.Margin = close.Margin = new Thickness(8, 8, 0, 0);
        // These texts are long in some languages, and may need a second line.
        var answers = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var answer in WindowParts.InOrder(hide, website, close))
            answers.Children.Add(answer);
        layout.Children.Add(answers);

        var content = new Border { Padding = new Thickness(24, 20, 24, 20), Child = layout };
        Content = content;
        list.FlowDirection = System.Windows.FlowDirection.LeftToRight; // the notes are in English
        Parts.Read(this);
        UiScale.ApplyToWindow(this, content, scaleWindowBounds: true);
        SizeChanged += (_, _) => PutInCorner();
        Loaded += (_, _) => PutInCorner();
    }

    private void PutInCorner()
    {
        var area = WindowPlacement.WorkAreaOf(this);
        WindowPlacement.Put(this, area.Right - ActualWidth - 16, area.Bottom - ActualHeight - 16);
    }
}
