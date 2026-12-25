using Avalonia.Input;
using OddClipboard.Platform;
using OddClipboard.UI;
using OddClipboard.WindowTests;
using Xunit;

namespace OddClipboard.Desktop.Tests;

/// <summary>The clipboard window with real key presses, in memory.</summary>
public class PickerTests
{
    private sealed record Open(Services.Running Running, PickerWindow Window, StandInClipboard Clipboard, StandInPaster Paster);

    private static void With(Action<Open> test, Action<Settings>? change = null) => AppThread.Run(() =>
    {
        AppThread.UseLook(mac: false, dark: true);
        var running = Demo.Start(change: change);
        var window = (PickerWindow)Demo.Open("Clipboard", running);
        AppThread.Settle();
        try { test(new Open(running, window, (StandInClipboard)running.Keeper.Clipboard, (StandInPaster)running.Paster)); }
        finally { window.Close(); AppThread.Settle(); }
    });

    /// <summary>What the rows say, words in bold as well.</summary>
    private static IEnumerable<string> Rows(System.Windows.DependencyObject from)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(from, i);
            if (child is System.Windows.Controls.TextBlock block)
                yield return block.Inlines.Count > 0 ? string.Concat(block.Inlines.OfType<System.Windows.Documents.Run>().Select(run => run.Text)) : block.Text;
            foreach (var inside in Rows(child))
                yield return inside;
        }
    }

    private static void WaitForPaste(Open open, int pastes = 1)
    {
        for (var end = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < end && open.Paster.Pastes < pastes;)
        {
            Thread.Sleep(10);
            AppThread.Settle();
        }

        AppThread.Settle();
        Assert.Equal(pastes, open.Paster.Pastes);
    }

    [Fact]
    public void A_message_that_stays_keeps_its_size() => AppThread.Run(() =>
    {
        AppThread.UseLook(false, true);
        var message = new MessageWindow("2 copies left", "Ctrl+V pastes this next:\nHi", "Stop", () => { }, stays: true);
        message.Show();
        AppThread.Settle();
        var before = (message.ActualWidth, message.ActualHeight);
        message.Say("1 copy left", "Ctrl+V pastes this next:\nhttps://example.com/a/long/one?that=needs&more=than&one=line");
        AppThread.Settle();
        AppThread.Save(message, "linux-dark-QueueLong");
        Assert.Equal(before, (message.ActualWidth, message.ActualHeight));
        Assert.True(message.DesiredSize.Height <= message.ActualHeight + 0.5);
        message.Close();
        AppThread.Settle();
    });

    [Fact]
    public void Enter_pastes_the_newest_and_the_window_goes() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.Equal("See you at half past seven!", open.Clipboard.Content!.Text);
        Assert.False(open.Window.IsVisible);
    });

    [Fact]
    public void Typing_searches_with_a_mistake_and_Enter_pastes_what_is_found() => With(open =>
    {
        AppThread.Type(open.Window, "wikipdia");
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.Equal("https://en.wikipedia.org/wiki/Clipboard_(computing)", open.Clipboard.Content!.Text);
    });

    [Fact]
    public void Words_in_a_picture_find_it() => With(open =>
    {
        AppThread.Type(open.Window, "croissant");
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.True(open.Clipboard.Content!.Has(ClipFormats.Png));
    });

    [Fact]
    public void Enter_waits_for_the_search_in_a_large_history() => With(open =>
    {
        for (int i = 0; i < 2000; i++)
            open.Running.History.Add(ClipContent.FromText($"copy number {i}"));
        AppThread.Settle();
        open.Window.TypeForPicture("wikipedia");
        AppThread.Press(open.Window, PhysicalKey.Enter); // at once
        WaitForPaste(open);
        Assert.StartsWith("https://en.wikipedia.org", open.Clipboard.Content!.Text);
    });

    [Fact]
    public void Shift_and_Enter_leave_the_formatting_out() => With(open =>
    {
        AppThread.Type(open.Window, "meeting on thursday");
        AppThread.Press(open.Window, PhysicalKey.Enter, RawInputModifiers.Shift);
        WaitForPaste(open);
        Assert.Equal([ClipFormats.Text], open.Clipboard.Content!.Formats.Select(format => format.Name));
    });

    [Fact]
    public void Control_and_a_number_paste_that_one() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.Digit3, AppThread.CommandKey);
        WaitForPaste(open);
        Assert.StartsWith("https://en.wikipedia.org", open.Clipboard.Content!.Text);
    });

    [Fact]
    public void A_number_alone_is_typed_unless_the_setting_says_otherwise()
    {
        With(open =>
        {
            AppThread.Press(open.Window, PhysicalKey.Digit2);
            Assert.Equal(0, open.Paster.Pastes);
            Assert.True(open.Window.IsVisible);
        });
        With(open =>
        {
            AppThread.Press(open.Window, PhysicalKey.Digit2);
            WaitForPaste(open);
            Assert.StartsWith("def greet", open.Clipboard.Content!.Text);
        }, settings => settings.NumbersPaste = true);
    }

    [Fact]
    public void Several_are_pasted_in_the_order_they_were_marked() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.ArrowDown);
        AppThread.Press(open.Window, PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        var text = open.Clipboard.Content!.Text!;
        Assert.InRange(text.IndexOf("def greet", StringComparison.Ordinal), 0, text.IndexOf("See you", StringComparison.Ordinal));
    });

    [Fact]
    public void Deleting_can_be_undone() => With(open =>
    {
        int before = open.Running.History.Entries.Count;
        AppThread.Press(open.Window, PhysicalKey.Delete);
        Assert.Equal(before - 1, open.Running.History.Entries.Count);
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        Assert.Equal(before, open.Running.History.Entries.Count);
        Assert.Equal("See you at half past seven!", open.Running.History.Newest!.Text);
    });

    [Fact]
    public void Everything_deleted_comes_back_one_after_the_other() => With(open =>
    {
        var before = open.Running.History.Entries.Select(entry => entry.Text).ToArray();
        for (int i = 0; i < 3; i++)
            AppThread.Press(open.Window, PhysicalKey.Delete);
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        Assert.Equal(before.Length - 2, open.Running.History.Entries.Count);
        // Also after the window was closed and opened again.
        open.Window.Dismiss();
        open.Window.Open(new PasteTarget(0, null, null));
        AppThread.Settle();
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        Assert.Equal(before, open.Running.History.Entries.Select(entry => entry.Text));
    });

    [Fact]
    public void The_text_before_an_edit_comes_back() => With(open =>
    {
        var history = open.Running.History;
        long id = history.Add(new ClipContent([new ClipFormat(ClipFormats.Text, "Umbrella"u8.ToArray()), new ClipFormat(ClipFormats.Html, "<b>Umbrella</b>"u8.ToArray())]))!.Id;
        var former = history.Remember(id);
        Assert.True(history.Edit(id, "gone"));
        open.Window.Dismiss();
        open.Window.OpenAt(new PasteTarget(0, null, null), id, former);
        AppThread.Settle();
        // Deleted after it, so it has another number when it is back.
        AppThread.Press(open.Window, PhysicalKey.Delete);
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        Assert.Contains(history.Entries, entry => entry.Text == "gone");
        AppThread.Press(open.Window, PhysicalKey.Z, AppThread.CommandKey);
        var back = Assert.Single(history.Entries, entry => entry.Text == "Umbrella");
        Assert.NotNull(history.Load(back.Id)!.Get(ClipFormats.Html));
        Assert.DoesNotContain(history.Entries, entry => entry.Text == "gone");
    });

    [Fact]
    public void What_is_far_behind_the_start_of_a_text_is_shown() => With(open =>
    {
        open.Running.History.Add(ClipContent.FromText(string.Join('\n', Enumerable.Range(1, 5000).Select(i => $"Line {i}: a cup of coffee")) + "\nThe marmalade is on the shelf"));
        AppThread.Settle();
        AppThread.Type(open.Window, "marmalade");
        for (var end = DateTime.UtcNow.AddSeconds(10); DateTime.UtcNow < end && Rows(open.Window).All(text => !text.Contains("on the shelf"));)
        {
            Thread.Sleep(20);
            AppThread.Settle();
        }

        Assert.Contains(Rows(open.Window), text => text.Contains("The marmalade is on the shelf"));
    });

    [Fact]
    public void Pinning_and_filters_work_from_the_keyboard() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.P, AppThread.CommandKey);
        Assert.True(open.Running.History.Newest!.IsPinned);
        for (int i = 0; i < 5; i++)
            AppThread.Press(open.Window, PhysicalKey.ArrowRight); // to the colors
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.Equal("#0A7D45", open.Clipboard.Content!.Text);
    });

    [Fact]
    public void Where_pasting_is_not_allowed_it_is_copied_and_says_so() => With(open =>
    {
        open.Paster.CanPaste = false;
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.Equal("See you at half past seven!", open.Clipboard.Content!.Text);
        MessageWindow? message = null;
        for (int i = 0; i < 200 && message is null; i++)
        {
            Thread.Sleep(10);
            AppThread.Settle();
            message = System.Windows.Application.Current!.Windows.OfType<MessageWindow>().LastOrDefault();
        }

        Assert.NotNull(message);
        Assert.True(message.IsVisible);
        message.Close();
    });

    [Fact]
    public void Escape_closes_it() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.Escape);
        Assert.False(open.Window.IsVisible);
        Assert.Equal(0, open.Clipboard.Writes);
    });

    [Theory]
    [InlineData(100, 100, 100, 128)] // below
    [InlineData(100, 1000, 100, 392)] // above, where there is no room below
    [InlineData(1900, 100, 1512, 128)] // not over the right side
    public void It_opens_next_to_the_text(double x, double y, double left, double top) =>
        Assert.Equal((left, top), PickerWindow.NextTo(new System.Windows.Rect(x, y, 1, 20), new System.Windows.Rect(0, 0, 1920, 1040), 400, 600));

    [Theory]
    [InlineData(0, "copy number 0")]
    [InlineData(150, "copy number 150")]
    public void End_goes_to_the_oldest_of_a_long_history_and_Up_comes_back(int up, string expected) => With(open =>
    {
        open.Running.History.Clear(keepPinned: false);
        for (int i = 0; i < 3000; i++)
            open.Running.History.Add(ClipContent.FromText($"copy number {i}"));
        AppThread.Settle();
        AppThread.Press(open.Window, PhysicalKey.End);
        for (int i = 0; i < up; i++)
            AppThread.Press(open.Window, PhysicalKey.ArrowUp);
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.Equal(expected, open.Clipboard.Content!.Text);
    });

    [Fact]
    public void The_numbers_come_back_from_far_below() => With(open =>
    {
        for (int i = 0; i < 1000; i++)
            open.Running.History.Add(ClipContent.FromText($"copy number {i}"));
        AppThread.Settle();
        AppThread.Press(open.Window, PhysicalKey.End);
        AppThread.Press(open.Window, PhysicalKey.Digit2, AppThread.CommandKey);
        WaitForPaste(open);
        Assert.StartsWith("copy number 99", open.Clipboard.Content!.Text);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(600)] // long enough for the list to be made before
    public void The_newest_copy_is_first_however_soon_it_opens_again(int wait) => With(open =>
    {
        void Wait()
        {
            for (int i = 0; i < wait / 10; i++)
            {
                Thread.Sleep(10);
                AppThread.Settle();
            }
        }

        AppThread.Type(open.Window, "wikipedia");
        AppThread.Press(open.Window, PhysicalKey.Escape);
        Wait();
        open.Running.History.Add(ClipContent.FromText("the newest"));
        Wait();
        open.Window.Open(new PasteTarget(1, "editor", null));
        AppThread.Settle();
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open);
        Assert.Equal("the newest", open.Clipboard.Content!.Text);
        Wait();
        open.Running.History.Delete([open.Running.History.Newest!.Id]);
        Wait();
        open.Window.Open(new PasteTarget(1, "editor", null));
        AppThread.Settle();
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open, 2);
        Assert.NotEqual("the newest", open.Clipboard.Content!.Text);
    });

    [Fact]
    public void Space_shows_the_chosen_copy_large_and_that_stays() => With(open =>
    {
        double before = open.Window.Width;
        AppThread.Press(open.Window, PhysicalKey.Space);
        Assert.True(open.Running.Settings.Current.ShowPreview);
        Assert.True(open.Window.Width > before * 1.5);
        AppThread.Press(open.Window, PhysicalKey.Space);
        Assert.False(open.Running.Settings.Current.ShowPreview);
        Assert.Equal(before, open.Window.Width, 1);
    });

    [Fact]
    public void A_size_that_was_pulled_is_there_the_next_time() => With(open =>
    {
        (open.Window.Width, open.Window.Height) = (600, 640);
        AppThread.Settle();
        open.Window.Dismiss();
        Assert.Equal((600, 640), (open.Running.Settings.Current.WindowWidth, open.Running.Settings.Current.WindowHeight));
        open.Window.Open(new PasteTarget(0, null, (500, 100, 2, 20)));
        AppThread.Settle();
        Assert.Equal((600, 640), (open.Window.Width, open.Window.Height));
    });

    [Fact]
    public void Letting_go_of_the_shortcut_after_going_down_pastes() => With(open =>
    {
        open.Paster.IsAnyModifierDown = true;
        open.Window.WatchKeys();
        Assert.True(open.Window.CycleNext());
        Assert.True(open.Window.CycleNext());
        open.Paster.IsAnyModifierDown = false;
        WaitForPaste(open);
        Assert.StartsWith("https://en.wikipedia.org", open.Clipboard.Content!.Text);
        Assert.False(open.Window.CycleNext());
    });

    [Fact]
    public void Numbers_mean_the_newest_also_below_pinned_ones() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.Digit1);
        WaitForPaste(open);
        Assert.Equal("See you at half past seven!", open.Clipboard.Content!.Text);
    }, all => all.PinnedFirst = all.NumbersPaste = true);

    [Fact]
    public void A_dragged_picture_is_a_file_and_a_text_is_text() => With(open =>
    {
        var picture = open.Running.History.Copies.First(entry => entry.Kind == ClipKind.Image);
        Services.AppPaths.Override ??= Directory.CreateTempSubdirectory("oddclipboard-drag-").FullName;
        var data = open.Window.DataFor([picture.Id])!;
        string path = Assert.Single((string[])data.GetData(System.Windows.DataFormats.FileDrop)!);
        Assert.True(new FileInfo(path).Length > 1000);
        PickerWindow.ForgetDragged();
        Assert.False(File.Exists(path));
        var texts = open.Running.History.Copies.Where(entry => entry.Kind == ClipKind.Text && !entry.IsSensitive).Take(2).ToArray();
        Assert.Equal($"{texts[0].Text}{Environment.NewLine}{open.Running.History.Load(texts[1].Id)!.Text}", open.Window.DataFor([texts[0].Id, texts[1].Id])!.GetData(System.Windows.DataFormats.UnicodeText));
    });

    [Fact]
    public void Copies_are_pasted_one_after_the_other() => With(open =>
    {
        var ids = open.Running.History.Copies.Take(2).Select(entry => entry.Id).Reverse().ToArray();
        Assert.True(open.Running.Queue.Start(ids));
        open.Running.Queue.Next();
        WaitForPaste(open);
        for (int i = 0; i < 100 && open.Running.Queue.Left != 1; i++, Thread.Sleep(10))
            AppThread.Settle();
        Assert.StartsWith("def greet", open.Clipboard.Content!.Text);
        for (int i = 0; i < 20; i++, Thread.Sleep(10))
            AppThread.Settle();
        open.Running.Queue.Next();
        WaitForPaste(open, 2);
        Assert.Equal("See you at half past seven!", open.Clipboard.Content!.Text);
        for (int i = 0; i < 20; i++, Thread.Sleep(10))
            AppThread.Settle();
        Assert.Equal(0, open.Running.Queue.Left);
    });

    [Fact]
    public void Alt_and_Enter_paste_and_the_window_is_there_again() => With(open =>
    {
        AppThread.Press(open.Window, PhysicalKey.Enter, RawInputModifiers.Alt);
        WaitForPaste(open);
        for (int i = 0; i < 100 && !open.Window.IsVisible; i++, Thread.Sleep(10))
            AppThread.Settle();
        Assert.True(open.Window.IsVisible);
        AppThread.Press(open.Window, PhysicalKey.Enter);
        WaitForPaste(open, 2);
        Assert.False(open.Window.IsVisible);
    });
}
