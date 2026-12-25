using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using OddSnap.UI;

namespace OddClipboard.UI;

/// <summary>The small moving picture of the first start: copies land on a pile, one is chosen, and it slides to where someone types.</summary>
internal sealed class PickPicture : Border
{
    private const double RowHeight = 28, Gap = 4, RowWidth = 208, Wide = 440, High = 136, Left = 20, TextLeft = 268;
    private const int Rows = 3;
    private readonly Border[] _rows = new Border[Rows];
    private readonly Border _pasted;
    private readonly DispatcherTimer _time = new() { Interval = TimeSpan.FromSeconds(1.1) };
    private int _step;

    public PickPicture()
    {
        Height = High;
        CornerRadius = new CornerRadius(8);
        Margin = new Thickness(0, 0, 0, 20);
        ClipToBounds = true;
        SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");
        AutomationProperties.SetName(this, "");
        var ground = new Canvas { Width = Wide, Height = High, FlowDirection = System.Windows.FlowDirection.LeftToRight, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };

        for (int i = 0; i < Rows; i++)
        {
            _rows[i] = Row(i, "CardBackgroundFillColorDefaultBrush", "TextFillColorTertiaryBrush");
            Put(ground, _rows[i], Left, TopOf(i));
        }

        var page = new Border { Width = 152, Height = High - 40, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
        page.SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        page.SetResourceReference(BorderBrushProperty, "CardStrokeColorDefaultBrush");
        Put(ground, page, TextLeft, 20);
        for (int i = 0; i < 2; i++)
            Put(ground, Line(i == 0 ? 112 : 84, "TextFillColorDisabledBrush"), TextLeft + 16, 36 + i * 14);
        _pasted = Line(100, "AccentFillColorDefaultBrush");
        Put(ground, _pasted, TextLeft + 16, 68);
        Child = ground;

        _time.Tick += (_, _) => Next();
        IsVisibleChanged += (_, _) => Begin();
        Unloaded += (_, _) => _time.Stop();
        ShowEnd();
    }

    private static double TopOf(int row) => 20 + row * (RowHeight + Gap);

    private static void Put(Canvas ground, FrameworkElement what, double left, double top)
    {
        Canvas.SetLeft(what, left);
        Canvas.SetTop(what, top);
        what.RenderTransform = new TranslateTransform();
        ground.Children.Add(what);
    }

    private static Border Line(double width, string color)
    {
        var line = new Border { Width = width, Height = 6, CornerRadius = new CornerRadius(3) };
        line.SetResourceReference(BackgroundProperty, color);
        return line;
    }

    private static Border Row(int index, string ground, string words)
    {
        var line = Line(index switch { 0 => 132, 1 => 96, _ => 150 }, words);
        line.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        line.VerticalAlignment = VerticalAlignment.Center;
        var row = new Border { Width = RowWidth, Height = RowHeight, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = new Thickness(12, 0, 12, 0), Child = line };
        row.SetResourceReference(BackgroundProperty, ground);
        row.SetResourceReference(BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return row;
    }

    private static TranslateTransform Slide(Border row) => (TranslateTransform)row.RenderTransform!;

    private void Begin()
    {
        _time.Stop();
        if (!IsVisible || Motion.Disabled)
        {
            ShowEnd();
            return;
        }

        _step = 0;
        Next();
        _time.Start();
    }

    /// <summary>What someone sees who wants nothing to move.</summary>
    private void ShowEnd()
    {
        Choose(1);
        _pasted.Opacity = 1;
    }

    private void Choose(int chosen)
    {
        for (int i = 0; i < Rows; i++)
            _rows[i].SetResourceReference(BorderBrushProperty, i == chosen ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush");
    }

    private void Next()
    {
        switch (_step++ % 5)
        {
            case 0: // copies land on the pile
                Choose(-1);
                _pasted.BeginAnimation(OpacityProperty, null);
                _pasted.Opacity = 0;
                for (int i = 0; i < Rows; i++)
                {
                    Slide(_rows[i]).BeginAnimation(TranslateTransform.YProperty, Motion.FromTo(-24 - 12 * i, 0, 320 + 90 * i, Motion.SmoothOut));
                    _rows[i].BeginAnimation(OpacityProperty, Motion.FromTo(0, 1, 200 + 90 * i));
                }

                break;
            case 1:
                Choose(0);
                break;
            case 2:
                Choose(1);
                break;
            case 3: // the chosen one goes to the text
                Slide(_pasted).BeginAnimation(TranslateTransform.XProperty, Motion.FromTo(Left - TextLeft, 0, 320, Motion.SmoothOut));
                _pasted.BeginAnimation(OpacityProperty, Motion.FromTo(0, 1, 160));
                break;
        }
    }
}
