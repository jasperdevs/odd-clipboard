using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OddClipboard.UI;
using OddClipboard.WindowTests;
using Xunit;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using ListBox = System.Windows.Controls.ListBox;

namespace OddClipboard.Windows.Tests;

/// <summary>A history of thousands, of which the list only ever has the rows around where one is.</summary>
public class LongListTests
{
    [Fact]
    public void End_Up_and_scrolling_work_in_a_long_history() => AppThread.Run(() =>
    {
        AppThread.UseLook(true);
        var running = Demo.Start(empty: true);
        for (int i = 0; i < 3000; i++)
            running.History.Add(ClipContent.FromText($"copy number {i}"));
        var window = (PickerWindow)Demo.Open("Clipboard", running);
        AppThread.Settle();
        var list = Find<ListBox>(window)!;
        var scroller = Find<ScrollViewer>(list)!;
        string? Selected() => (list.SelectedItem as PickerRow)?.Entry.Text;
        bool IsInView(FrameworkElement row) => row.TranslatePoint(default, scroller).Y is var top && top >= -1 && top + row.ActualHeight <= scroller.ViewportHeight + 1;
        void Press(Key key) => window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        Press(Key.End);
        AppThread.Settle();
        Assert.Equal("copy number 0", Selected());
        Assert.True(IsInView((PickerRow)list.SelectedItem), $"{Selected()} is at {((PickerRow)list.SelectedItem).TranslatePoint(default, scroller).Y} of {scroller.ViewportHeight}");
        Assert.InRange(list.Items.Count, 30, 200);

        for (int i = 1; i <= 100; i++)
        {
            Press(Key.Up);
            Assert.Equal($"copy number {i}", Selected());
        }

        AppThread.Settle();
        Assert.True(IsInView((PickerRow)list.SelectedItem), $"{Selected()} is at {((PickerRow)list.SelectedItem).TranslatePoint(default, scroller).Y} of {scroller.ViewportHeight}");

        // Scrolled to the first row there is: more come above it, and it stays where it is.
        var first = (PickerRow)list.Items[0]!;
        int rows = list.Items.Count;
        scroller.ScrollToVerticalOffset(1);
        AppThread.Settle();
        Assert.True(list.Items.Count > rows, $"{rows} rows");
        Assert.InRange(first.TranslatePoint(default, scroller).Y, -20, 20);

        Press(Key.Home);
        AppThread.Settle();
        Assert.Equal("copy number 2999", Selected());
        Assert.Equal(0, scroller.VerticalOffset, 20.0);
        window.Close();
        AppThread.Settle();
    });

    private static T? Find<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if ((child as T ?? Find<T>(child)) is { } found)
                return found;
        }

        return null;
    }
}
