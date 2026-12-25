using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;

namespace OddClipboard.UI;

/// <summary>The pages.</summary>
public partial class SettingsWindow
{
    // General

    private void FillGeneral(StackPanel page)
    {
        page.Children.Add(Section("Shortcuts", first: true));
        var said = Note();
        System.Windows.Controls.TextBox Box(string title, string name, Func<Settings, (uint, uint)> get, Action<Settings, uint, uint> set) =>
            ShortcutBox.Create(title, () => get(_running.Settings.Current), (modifiers, key) =>
            {
                _running.Settings.Change(all => set(all, modifiers, key));
                if (_running.TakeShortcuts().Contains(name))
                    ShowNote(said, Parts.T("Another program has {0}. Choose another one.", HotkeyFormatter.Format(modifiers, key)));
            }, text => ShowNote(said, text));

        page.Children.Add(Card("\uE765", "Open clipboard", "Shows everything you copied, next to where you type. Press it again to close.",
            Box("Open clipboard", Shortcuts.Show, all => (all.OpenModifiers, all.OpenKey), (all, modifiers, key) => (all.OpenModifiers, all.OpenKey) = (modifiers, key))));
        page.Children.Add(Card("\uE8D2", "Paste as plain text", "Pastes what you copied last without its fonts and colors, without opening a window.",
            Box("Paste as plain text", Shortcuts.Plain, all => (all.PlainModifiers, all.PlainKey), (all, modifiers, key) => (all.PlainModifiers, all.PlainKey) = (modifiers, key))));
        page.Children.Add(said);
        if (OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 })
            page.Children.Add(Card("\uE946", "Your desktop decides about shortcuts", "On Wayland it may ask you to allow them, and may give you others. Where it has none for programs, make a shortcut in its settings that starts OddClipboard with the word: show"));

        page.Children.Add(Section("Pasting"));
        if (!_running.Paster.CanPaste)
            page.Children.Add(Card("\uE7BA", "OddClipboard may not paste yet", OperatingSystem.IsMacOS()
                ? "macOS asks you to allow it under Privacy & Security, Accessibility. Until then OddClipboard only copies, and you press ⌘V."
                : "Until your desktop allows it, OddClipboard only copies, and you press Ctrl+V.", Push("Allow", _running.Paster.AskForPermission, does: true)));
        page.Children.Add(Card("\uE77F", "Enter", "What it does with the copy you choose. Shift+Enter switches between formatted and plain text.",
            Choice(all => all.Enter, (all, value) => all.Enter = value, (EnterDoes.Paste, "Paste"), (EnterDoes.PastePlain, "Paste as plain text"), (EnterDoes.Copy, "Only copy"))));
        page.Children.Add(Card("\uE8FD", "Paste with 1 to 9", OperatingSystem.IsMacOS() ? "The number keys paste the newest copies while the search box is empty. With ⌘ they always do." : "The number keys paste the newest copies while the search box is empty. With Ctrl they always do.", Switch(all => all.NumbersPaste, (all, on) => all.NumbersPaste = on)));
        page.Children.Add(Card("\uE81C", "Move what you paste to the top", "So that you find it there next time.", Switch(all => all.MovePastedUp, (all, on) => all.MovePastedUp = on)));
        page.Children.Add(Card("\uE71B", "Clean links when you copy them", "Removes the parts that only track you, like utm_source. The link still goes to the same page.", Switch(all => all.CleanLinksAlways, (all, on) => all.CleanLinksAlways = on)));

        page.Children.Add(Section("Window"));
        page.Children.Add(Card("\uE8B0", "Where it opens", "Not every program tells where you type. Then it opens next to the mouse.",
            Choice(all => all.Place, (all, value) => all.Place = value, (PopupPlace.Text, "Next to the text cursor"), (PopupPlace.Mouse, "Next to the mouse"), (PopupPlace.Center, "In the middle of the screen"))));
        page.Children.Add(Card("\uE740", "Size", "Of the text and everything else in OddClipboard.",
            Choice(all => all.UiScale, (all, value) => all.UiScale = value, (0.8, "80%"), (0.9, "90%"), (1.0, "100%"), (1.1, "110%"), (1.25, "125%"), (1.4, "140%"))));
        if (LocalizationService.Languages.Count(language => LocalizationService.HasInterfaceTranslations(language.Code)) > 1)
            page.Children.Add(Card("\uF2B7", "Language", "OddClipboard uses it the next time it starts.", LanguageChoice()));

        page.Children.Add(Section("Startup"));
        var startNote = Note();
        page.Children.Add(Card("\uE7E8", "Start when you sign in", "Only what you copy while OddClipboard runs is kept.", Switch(all => all.StartWithSystem, (all, on) => all.StartWithSystem = on,
            () => ShowNote(startNote, StartEntry.TrySet(_running.Settings.Current.StartWithSystem) is { } problem ? Parts.T("That did not work") + ": " + problem : ""))));
        page.Children.Add(startNote);
    }

    private ComboBox LanguageChoice()
    {
        var languages = LocalizationService.Languages.Where(language => LocalizationService.HasInterfaceTranslations(language.Code)).ToArray();
        return Choice(all => all.Language, (all, value) => all.Language = value, [("auto", "Same as the system"), .. languages.Select(language => (language.Code, language.NativeName))]);
    }

    private static TextBlock Note()
    {
        var note = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        note.Margin = new Thickness(16, 4, 0, 8);
        note.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        return note;
    }

    private static void ShowNote(TextBlock note, string text)
    {
        note.Text = text;
        note.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // History

    private TextBlock? _usage;

    private void FillHistory(StackPanel page)
    {
        page.Children.Add(Section("How long", first: true));
        page.Children.Add(Card("\uE8FD", "Number of copies", "Older ones go first. What you pinned and your snippets always stay.",
            Choice(all => all.KeepItems, (all, value) => all.KeepItems = value, (100, "100"), (500, "500"), (1000, "1,000"), (5000, "5,000"), (20000, "20,000"), (0, "No limit"))));
        page.Children.Add(Card("\uE823", "Age", "Copies older than this are deleted.",
            Choice(all => all.KeepDays, (all, value) => all.KeepDays = value, (1, "1 day"), (7, "1 week"), (30, "1 month"), (90, "3 months"), (365, "1 year"), (0, "No limit"))));
        page.Children.Add(Card("\uE964", "Space on the disk", "All copies together, with their pictures.",
            Choice(all => all.KeepMegabytes, (all, value) => all.KeepMegabytes = value, (100, "100 MB"), (512, "512 MB"), (2048, "2 GB"), (10240, "10 GB"), (0, "No limit"))));

        page.Children.Add(Section("What"));
        page.Children.Add(Card("\uE91B", "Pictures", "Screenshots and pictures from websites and programs.", Switch(all => all.KeepPictures, (all, on) => all.KeepPictures = on)));
        page.Children.Add(Card("\uE8C1", "Find words in pictures", OperatingSystem.IsLinux()
            ? "Search finds a screenshot by what it says. It needs Tesseract, which most Linux distributions have as a package."
            : "Search finds a screenshot by what it says. Your computer reads it, nothing is sent anywhere.", Switch(all => all.ReadPictures, (all, on) => all.ReadPictures = on)));
        page.Children.Add(Card("\uE8B7", "Files", "Only where they are, not what is in them.", Switch(all => all.KeepFiles, (all, on) => all.KeepFiles = on)));
        page.Children.Add(Card("\uE9D2", "Largest copy", "A larger one can still be pasted as always. OddClipboard just does not keep it.",
            Choice(all => all.LargestMegabytes, (all, value) => all.LargestMegabytes = value, (8, "8 MB"), (64, "64 MB"), (256, "256 MB"), (512, "512 MB"))));

        page.Children.Add(Section("Your history"));
        var usage = Card("\uE838", "On this computer", " ", Push("Open the folder", () => AppInfo.Open(AppPaths.Data)));
        _usage = (TextBlock)WordsOf(usage).Children[1];
        page.Children.Add(usage);
        ShowUsage();
        var delete = Push("Delete", () =>
        {
            if (ThemedConfirmDialog.Confirm(this, "Delete the history?", "Everything you copied is deleted for good. What you pinned and your snippets stay.", "Delete", "Cancel"))
                _running.History.Clear();
        });
        page.Children.Add(Card("\uE74D", "Delete the history", "Everything but what you pinned and your snippets.", delete));
    }

    private static StackPanel WordsOf(Border card) => (StackPanel)((Grid)card.Child!).Children[1];

    private void ShowUsage()
    {
        if (_usage is null)
            return;
        var entries = _running.History.Entries;
        _usage.Text = Parts.Count(entries.Count(entry => !entry.IsSnippet), "1 copy", "{0} copies") + "  ·  " + FileSizes.Format(entries.Sum(entry => entry.Size));
    }

    private void HistoryChanged() => Dispatcher.BeginInvoke(() =>
    {
        ShowUsage();
        if (_pages.ContainsKey(SnippetsTab))
            Again(SnippetsTab);
    });

    // Privacy

    private bool _wasPaused;
    private int _leftOut = -1;

    private void FillPrivacy(StackPanel page)
    {
        var settings = _running.Settings.Current;
        (_wasPaused, _leftOut) = (settings.IsPausedNow, settings.LeftOutApps.Count);
        page.Children.Add(Section("Your copies stay here", first: true));
        page.Children.Add(Card("\uE72E", _running.History.Start == HistoryStart.OnlyInMemory ? "The history is only in memory" : "The history is encrypted", _running.History switch
        {
            { HasNoKey: true } => "The system did not give OddClipboard the key, so nothing is on the disk. It is gone when OddClipboard closes.",
            { Start: HistoryStart.OnlyInMemory } => "OddClipboard could not write to its folder, so nothing is on the disk. It is gone when OddClipboard closes.",
            { KeyPlace: KeyPlace.System } => OperatingSystem.IsWindows() ? "Windows keeps the key for your account. Nothing you copy leaves this computer."
                : OperatingSystem.IsMacOS() ? "macOS keeps the key in your keychain. Nothing you copy leaves this computer." : "Your desktop keeps the key in its keyring. Nothing you copy leaves this computer.",
            _ => "This system has no place for keys, so the key is in a file that only your account can read. Nothing you copy leaves this computer."
        }));
        page.Children.Add(Card("\uE769", settings.IsPausedNow ? "Paused" : "Pause", settings.IsPausedNow ? "New copies are not kept." : "Copy things without OddClipboard keeping them.", settings.IsPausedNow
            ? [Push("Resume", _running.Resume, does: true)]
            : [Push("For 15 minutes", () => _running.Pause(TimeSpan.FromMinutes(15))), Push("Pause", () => _running.Pause(null))]));

        page.Children.Add(Section("Secrets"));
        page.Children.Add(Card("\uEA18", "Passwords from password managers", "They mark what you copy as secret, and OddClipboard never keeps it. This is always on."));
        page.Children.Add(Card("\uE8D7", "Look for keys and card numbers", "Hides what looks like a card number, a private key or an access key, and never saves it to the disk.", Switch(all => all.FindSecrets, (all, on) => all.FindSecrets = on)));
        page.Children.Add(Card("\uE916", "What to do with them", "Pin one, and it stays like any other copy.", Choice(all => all.SkipSecrets ? 0 : all.SecretMinutes, (all, value) =>
        {
            all.SkipSecrets = value == 0;
            if (value > 0)
                all.SecretMinutes = value;
        }, (0, "Don't keep them"), (1, "Forget after 1 minute"), (10, "Forget after 10 minutes"), (60, "Forget after 1 hour"))));
        page.Children.Add(Card("\uE7E8", "Delete the history when OddClipboard closes", "Also when you sign out or shut down, or at the latest when it starts again. What you pinned and your snippets stay.", Switch(all => all.ClearOnExit, (all, on) => all.ClearOnExit = on)));

        page.Children.Add(Section("Programs that are left out"));
        foreach (var app in settings.LeftOutApps.Order(StringComparer.CurrentCultureIgnoreCase))
        {
            var remove = Parts.IconButton("\uE711", "Remove", () => _running.Settings.Change(all => all.LeftOutApps.Remove(app)), Sizes.SmallIcon);
            var card = Card("\uED1A", EntryLook.AppName(app), app.Equals(EntryLook.AppName(app), StringComparison.Ordinal) ? "" : app, remove);
            page.Children.Add(card);
        }

        var add = Push("Add", () => { });
        add.Click += (_, _) => ChooseApp(add);
        if (!_running.Keeper.Clipboard.KnowsPrograms)
            page.Children.Add(Card("\uE7BA", "This does not work on your desktop", "Wayland does not tell which program you copied from. Pause OddClipboard instead. Password managers are still respected."));
        page.Children.Add(Card("\uE710", "Leave out a program", "What you copy in it is never kept.", add));
    }

    private void ChooseApp(UIElement below)
    {
        var menu = Parts.Menu();
        var left = _running.Settings.Current.LeftOutApps;
        void LeaveOut(string app)
        {
            if (app.Length > 0 && !_running.Settings.Current.LeftOutApps.Contains(app, StringComparer.OrdinalIgnoreCase))
                _running.Settings.Change(all => all.LeftOutApps.Add(app));
        }

        foreach (var app in _running.History.Entries.Select(entry => entry.SourceApp).OfType<string>().Where(app => app.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Except(left, StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).Take(20))
            menu.Items.Add(Parts.Item(EntryLook.AppName(app), () => LeaveOut(app), isTranslated: true));
        if (menu.Items.Count > 0)
            menu.Items.Add(new Separator());
        menu.Items.Add(Parts.Item("Another one...", () =>
        {
            if (AskWindow.Ask(this, "Leave out a program", OperatingSystem.IsWindows() ? "Its file name, like keepass.exe" : OperatingSystem.IsMacOS() ? "Its name, like com.example.app" : "Its name, like keepassxc", "") is { } name)
                LeaveOut(name);
        }));
        menu.PlacementTarget = below;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        Parts.Read(menu);
        menu.IsOpen = true;
    }

    private void SettingsChanged() => Dispatcher.BeginInvoke(() =>
    {
        var settings = _running.Settings.Current;
        if (_pages.ContainsKey(PrivacyTab) && (settings.IsPausedNow != _wasPaused || settings.LeftOutApps.Count != _leftOut))
            Again(PrivacyTab);
    });

    // Snippets

    private void FillSnippets(StackPanel page)
    {
        var about = Styled(new TextBlock { Text = Parts.T("Texts you need again and again: an address, a reply, a signature. They are in the clipboard window too, and never go by themselves.") }, "InfoText");
        about.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(about);
        page.Children.Add(Card("\uE710", "New snippet", "{date}, {time} and {clipboard} are filled in when you paste it.", Push("New snippet", () => Edit(null), does: true)));
        foreach (var group in _running.History.Entries.Where(entry => entry.IsSnippet).OrderBy(entry => entry.Title ?? entry.Line, StringComparer.CurrentCultureIgnoreCase).GroupBy(entry => entry.Group ?? "").OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var label = Section("Snippets");
            if (group.Key.Length > 0)
                label.Text = group.Key;
            page.Children.Add(label);
            foreach (var entry in group)
            {
                var edit = Parts.IconButton("\uE70F", "Edit", () => Edit(entry));
                var delete = Parts.IconButton("\uE74D", "Delete", () =>
                {
                    if (ThemedConfirmDialog.Confirm(this, "Delete this snippet?", entry.Title ?? entry.Line, "Delete", "Cancel"))
                        _running.History.Delete(entry.Id);
                });
                page.Children.Add(Card("\uE70B", "", "", edit, delete).Also(card => ShowSnippet(card, entry)));
            }
        }
    }

    /// <summary>What the user wrote is not translated.</summary>
    private static void ShowSnippet(Border card, ClipEntry entry)
    {
        var words = WordsOf(card);
        ((TextBlock)words.Children[0]).Text = entry.Title ?? TextRules.OneLine(entry.Text, 60);
        if (entry.Title is not null)
        {
            var line = Styled(new TextBlock { Text = TextRules.OneLine(entry.Text, 120) }, "SettingDescription");
            line.TextWrapping = TextWrapping.NoWrap;
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            words.Children.Add(line);
        }
    }

    private void Edit(ClipEntry? entry)
    {
        var editor = new EditWindow(_running, entry, entry is null ? "" : _running.History.Load(entry.Id)?.Text ?? "", null, isSnippet: true) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        editor.Show();
    }

    // About

    private Velopack.UpdateInfo? _update;

    private void FillAbout(StackPanel page)
    {
        var logo = new Image { Source = AppLogo.Picture, Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 12) };
        var name = Parts.Line("OddClipboard", Sizes.Subtitle);
        name.FontWeight = FontWeights.SemiBold;
        var version = Parts.Line(Parts.T("Version {0}", AppInfo.Version), color: "TextFillColorSecondaryBrush");
        version.Margin = new Thickness(0, 2, 0, 16);
        page.Children.Add(new StackPanel { Children = { logo, name, version } });

        Wpf.Ui.Controls.Button? button = null;
        var card = Card("\uE895", "Updates", "OddClipboard looks for them once a day.", button = Push("Check now", () => _ = CheckForUpdate(button!)));
        _updateText = (TextBlock)WordsOf(card).Children[1];
        page.Children.Add(card);
        page.Children.Add(Card("\uE896", "Look for updates", "Asks GitHub which version is the newest. It is the only thing OddClipboard uses the internet for.", Switch(all => all.LookForUpdates, (all, on) => all.LookForUpdates = on)));
        page.Children.Add(Card("\uE789", "Show what's new", "A small window after an update.", Switch(all => all.ShowNews, (all, on) => all.ShowNews = on)));

        page.Children.Add(Section("More"));
        page.Children.Add(Card("\uE774", "Website", "How everything works, and downloads for your other computers.", Push("Open", () => AppInfo.Open(AppInfo.Website))));
        page.Children.Add(Card("\uE943", "Source code", "OddClipboard is free and open source, under the GPL 3.0.", Push("Open", () => AppInfo.Open(AppInfo.Repository))));
        page.Children.Add(Card("\uEBE8", "Report a problem", "Something is wrong, or missing? The log never has anything you copied.", Push("Open the log", () => AppInfo.Open(Log.Folder)), Push("Report", () => AppInfo.Open(AppInfo.Repository + "/issues/new/choose"))));
        page.Children.Add(Card("\uEB51", "Support OddClipboard", "It has no ads and no paid version. Donations keep it going.", Push("Donate", () => AppInfo.Open(AppInfo.Website + "donate/"))));
        page.Children.Add(Card("\uE722", "OddSnap", "Screenshots, recordings and everything around them, from the same maker.", Push("Open", () => AppInfo.Open(AppInfo.Family))));
    }

    private TextBlock? _updateText;

    private async Task CheckForUpdate(Wpf.Ui.Controls.Button button)
    {
        button.IsEnabled = false;
        try
        {
            if (_update is { } update)
            {
                _updateText!.Text = Parts.T("Downloading the update...");
                await _running.InstallUpdateAsync(update, percent => Dispatcher.BeginInvoke(() => _updateText.Text = Parts.T("Downloading the update...") + " " + percent + "%"));
                return;
            }

            _updateText!.Text = Parts.T("Checking...");
            if (!Updates.CanInstall)
                _updateText.Text = Parts.T("This copy can't update itself. Get the newest one from the website.");
            else if ((_update = await Updates.FindAsync()) is { } found)
            {
                _updateText.Text = Parts.T("Version {0} is here. It takes a moment, and your history stays.", found.TargetFullRelease.Version);
                button.Content = Parts.T("Update");
            }
            else
                _updateText.Text = Parts.T("This is the newest version.");
        }
        catch (Exception ex)
        {
            Log.Warning("updates", ex.Message);
            _updateText!.Text = Parts.T("GitHub could not be reached. Try again later.");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }
}

internal static class With
{
    public static T Also<T>(this T thing, Action<T> work)
    {
        work(thing);
        return thing;
    }
}
