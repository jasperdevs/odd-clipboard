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
        page.Children.Add(Section("Startup", first: true));
        var startNote = Note();
        page.Children.Add(Card("\uE7E8", "Start when you sign in", "Only what you copy while OddClipboard runs is kept.", Switch(all => all.StartWithSystem, (all, on) => all.StartWithSystem = on,
            () => ShowNote(startNote, StartEntry.TrySet(_running.Settings.Current.StartWithSystem) is { } problem ? Parts.T("That didn't work") + ": " + problem : ""))));
        page.Children.Add(Card("\uE756", "Use in the terminal", "Type oddclipboard in any new terminal.", Switch(all => all.CommandInTerminal, (all, on) => all.CommandInTerminal = on,
            () => ShowNote(startNote, TerminalCommand.TrySet(_running.Settings.Current.CommandInTerminal, mayChangeFile: true) is { } problem ? Parts.T("That didn't work") + ": " + problem : ""))));
        page.Children.Add(startNote);

        page.Children.Add(Section("Appearance"));
        if (LocalizationService.Languages.Count(language => LocalizationService.HasInterfaceTranslations(language.Code)) > 1)
            page.Children.Add(Card("\uF2B7", "Language", "OddClipboard uses it the next time it starts.", LanguageChoice()));

        page.Children.Add(Card("\uE740", "Size", "Of the text and everything else in OddClipboard.",
            Choice(all => all.UiScale, (all, value) => all.UiScale = value, (0.8, "80%"), (0.9, "90%"), (1.0, "100%"), (1.1, "110%"), (1.25, "125%"), (1.4, "140%"))));
        page.Children.Add(Card("\uE7AD", "Disable animations", "Turn off movement and fades.", Switch(all => !all.Animations, (all, on) => all.Animations = !on)));

        page.Children.Add(Section("Clipboard window"));
        page.Children.Add(Card("\uE8A0", "Preview", "Shows the chosen copy large beside the list, to read it before you paste. Space turns it on and off too.", Switch(all => all.ShowPreview, (all, on) => all.ShowPreview = on)));
        page.Children.Add(Card("\uE718", "Pinned copies on top", "In your own order, above the newest ones.", Switch(all => all.PinnedFirst, (all, on) => all.PinnedFirst = on)));
        page.Children.Add(Card("\uE8B0", "Where it opens", "Not every app tells where you type. Then it opens next to the pointer.",
            Choice(all => all.Place, (all, value) => all.Place = value, (PopupPlace.Text, "Next to the text cursor"), (PopupPlace.Mouse, "Next to the pointer"), (PopupPlace.Center, "In the middle of the screen"))));

        page.Children.Add(Section("Shortcuts"));
        var said = Note();
        System.Windows.Controls.TextBox Box(string title, string name, string property, Func<Settings, (uint, uint)> get, Action<Settings, uint, uint> set) =>
            ShortcutBox.Create(title, () => get(_running.Settings.Current), (modifiers, key) =>
            {
                _running.Settings.Change(all => set(all, modifiers, key));
                if (_running.TakeShortcuts().Contains(name))
                    ShowNote(said, Parts.T("Another app has {0}. Choose another one.", HotkeyFormatter.Format(modifiers, key)));
            }, (modifiers, key) => ShortcutBox.ProblemOf(_running.Settings.Current, property, modifiers, key), text => ShowNote(said, text));

        page.Children.Add(Card("\uE765", "Open clipboard", "Shows everything you copied, next to where you type.",
            Box("Open clipboard", Shortcuts.Show, nameof(Settings.OpenKey), all => (all.OpenModifiers, all.OpenKey), (all, modifiers, key) => (all.OpenModifiers, all.OpenKey) = (modifiers, key))));
        page.Children.Add(Card("\uE8D2", "Paste as plain text", "Pastes your last copy without its fonts and colors.",
            Box("Paste as plain text", Shortcuts.Plain, nameof(Settings.PlainKey), all => (all.PlainModifiers, all.PlainKey), (all, modifiers, key) => (all.PlainModifiers, all.PlainKey) = (modifiers, key))));
        page.Children.Add(Card("\uE7A7", "Paste the copy before the last", "For the one that you just copied over.",
            Box("Paste the copy before the last", Shortcuts.Previous, nameof(Settings.PreviousKey), all => (all.PreviousModifiers, all.PreviousKey), (all, modifiers, key) => (all.PreviousModifiers, all.PreviousKey) = (modifiers, key))));
        page.Children.Add(said);
        if (OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 })
            page.Children.Add(Card("\uE946", "Your desktop decides about shortcuts", "It may ask you to allow them, or give you others. If it has none for apps, add one in its settings that runs: oddclipboard show"));

        page.Children.Add(Section("Pasting"));
        if (!_running.Paster.CanPaste)
            page.Children.Add(Card("\uE7BA", "OddClipboard may not paste yet", Parts.IsMac
                ? "macOS asks you to allow it under Privacy & Security, Accessibility. Until then OddClipboard only copies, and you press ⌘V."
                : "Until your desktop allows it, OddClipboard only copies, and you press Ctrl+V.", Push("Allow", _running.Paster.AskForPermission, does: true)));
        page.Children.Add(Card("\uE77F", "Enter", "What it does with the copy you choose. Shift+Enter switches between formatted and plain text.",
            Choice(all => all.Enter, (all, value) => all.Enter = value, (EnterDoes.Paste, "Paste"), (EnterDoes.PastePlain, "Paste as plain text"), (EnterDoes.Copy, "Only copy"))));
        page.Children.Add(Card("\uE8FD", "Paste with 1 to 9", Parts.IsMac ? "The number keys paste the newest copies while the search box is empty. With ⌘ they always do." : "The number keys paste the newest copies while the search box is empty. With Ctrl they always do.", Switch(all => all.NumbersPaste, (all, on) => all.NumbersPaste = on)));
        page.Children.Add(Card("\uE8AB", "Several copies together", "What is between them when you paste several at once.",
            Choice(all => all.JoinWith, (all, value) => all.JoinWith = value, PickerWindow.Joins)));
        page.Children.Add(Card("\uE81C", "Move what you paste to the top", "So that you find it there next time.", Switch(all => all.MovePastedUp, (all, on) => all.MovePastedUp = on)));
        page.Children.Add(Card("\uE71B", "Clean links when you copy them", "Removes the parts that only track you, like utm_source. The link still goes to the same page.", Switch(all => all.CleanLinksAlways, (all, on) => all.CleanLinksAlways = on)));

        page.Children.Add(Section("Back up and reset"));
        var backupNote = Note();
        page.Children.Add(Card("\uE8C8", "Back up settings", "Save your settings to a file, or take them from one. Your copies are not in it.",
            Push("Export settings", () => ShowNote(backupNote, ExportSettings())), Push("Import settings", () => ShowNote(backupNote, ImportSettings()))));
        page.Children.Add(Card("\uE777", "Reset settings", "Set everything back to how it was at first. Your history stays.", Push("Reset", () =>
        {
            if (!Confirm.Ask(this, "Reset the settings?", "Everything goes back to how it was at first, also the apps you left out. Your shortcut and your history stay.", "Reset", "Cancel"))
                return;
            _running.Settings.Reset();
            TakeOver();
        })));
        page.Children.Add(backupNote);
    }

    private const string SettingsFiles = "JSON|*.json";

    private string ExportSettings()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "OddClipboard settings.json", DefaultExt = ".json", Filter = SettingsFiles };
        if (dialog.ShowDialog(this) != true)
            return "";
        try
        {
            System.IO.File.WriteAllBytes(dialog.FileName, _running.Settings.Export());
            return "";
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            return Parts.T("That didn't work") + ": " + ex.Message;
        }
    }

    private string ImportSettings()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = SettingsFiles, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true)
            return "";
        try
        {
            _running.Settings.Import(System.IO.File.ReadAllBytes(dialog.FileName));
        }
        catch (System.Text.Json.JsonException)
        {
            return Parts.T("That file has no settings of OddClipboard in it.");
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            return Parts.T("That didn't work") + ": " + ex.Message;
        }

        TakeOver();
        return "";
    }

    /// <summary>After all settings changed at once: what the system keeps for them, and the pages.</summary>
    private void TakeOver()
    {
        _running.TakeSettings();
        ShowAgain();
    }

    /// <summary>Everything was changed from outside, such as by a command.</summary>
    internal void ShowAgain()
    {
        foreach (var tab in _pages.Keys.ToArray())
            Again(tab);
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
        _shownHistory = HistoryPageOf(_running.Settings.Current);
        page.Children.Add(Section("How long", first: true));
        page.Children.Add(Card("\uE8FD", "Number of copies", "Older ones go first. What you pinned and your snippets always stay.",
            Choice(all => all.KeepItems, (all, value) => all.KeepItems = value, DeletesNow, (100, "100"), (500, "500"), (1000, "1,000"), (5000, "5,000"), (20000, "20,000"), (0, "No limit"))));
        page.Children.Add(Card("\uE823", "Age", "Copies older than this are deleted.",
            Choice(all => all.KeepDays, (all, value) => all.KeepDays = value, DeletesNow, (1, "1 day"), (7, "1 week"), (30, "1 month"), (90, "3 months"), (365, "1 year"), (0, "No limit"))));
        page.Children.Add(Card("\uE964", "Space on the disk", "All copies together, with their pictures.",
            Choice(all => all.KeepMegabytes, (all, value) => all.KeepMegabytes = value, DeletesNow, (100, "100 MB"), (512, "512 MB"), (2048, "2 GB"), (10240, "10 GB"), (0, "No limit"))));

        page.Children.Add(Section("What"));
        page.Children.Add(Card("\uE91B", "Pictures", "Screenshots and pictures from websites and apps.", Switch(all => all.KeepPictures, (all, on) => all.KeepPictures = on)));
        page.Children.Add(Card("\uE8C1", "Find words in pictures", OperatingSystem.IsLinux()
            ? "Search finds a screenshot by what it says. It needs Tesseract, which most Linux distributions have as a package."
            : "Search finds a screenshot by what it says. Your computer reads it, and nothing is sent anywhere.", Switch(all => all.ReadPictures, (all, on) => all.ReadPictures = on)));
        page.Children.Add(Card("\uE8B7", "Files", "Only where they are, not what's in them.", Switch(all => all.KeepFiles, (all, on) => all.KeepFiles = on)));
        page.Children.Add(Card("\uE9D2", "Largest copy", "You can still paste a larger one. OddClipboard doesn't keep it.",
            Choice(all => all.LargestMegabytes, (all, value) => all.LargestMegabytes = value, (8, "8 MB"), (64, "64 MB"), (256, "256 MB"), (512, "512 MB"))));

        FillRules(page);
        FillSharing(page);

        page.Children.Add(Section("Your history"));
        var usage = Card("\uE838", "On this computer", " ", Push("Open the folder", () => AppInfo.Open(AppPaths.Data)));
        _usage = (TextBlock)WordsOf(usage).Children[1];
        page.Children.Add(usage);
        ShowUsage();
        var note = Note();
        var save = Push("Save", () => { });
        var add = Push("Add", () => { });
        save.Click += (_, _) => _ = SaveHistory(save, note);
        add.Click += (_, _) => _ = AddHistory(add, note);
        page.Children.Add(Card("\uE74E", "Save the history in a file", "All of it with your snippets, for a backup or a new computer. A password protects it.", save));
        page.Children.Add(Card("\uE8F4", "Add copies from a file", "From a history you saved, or from Ditto or Maccy. What is here already stays.", add));
        page.Children.Add(note);
        var delete = Push("Delete...", () => { });
        delete.Click += (_, _) => ChooseWhatToDelete(delete);
        page.Children.Add(Card("\uE74D", "Delete the history", "All of it, or only the last minutes. What you pinned and your snippets stay.", delete));
    }

    /// <summary>A lower limit deletes what is over it. A slip in a list must not cost anyone their history.</summary>
    private bool DeletesNow(Action<Settings> change)
    {
        var now = _running.Settings.Current;
        var chosen = new Settings { KeepItems = now.KeepItems, KeepDays = now.KeepDays, KeepMegabytes = now.KeepMegabytes };
        change(chosen);
        int count = _running.History.CountOver(chosen.Limits) - _running.History.CountOver(now.Limits);
        return count <= 0 || Confirm.Ask(this, "Delete older copies?", Parts.Count(count, "1 copy is over this limit, and is deleted for good.", "{0} copies are over this limit, and are deleted for good."), "Delete", "Cancel");
    }

    private void ChooseWhatToDelete(UIElement below)
    {
        var menu = Parts.Menu();
        foreach (var (name, time) in ((string, TimeSpan?)[])[("The last 10 minutes", TimeSpan.FromMinutes(10)), ("The last hour", TimeSpan.FromHours(1)), ("The last 24 hours", TimeSpan.FromDays(1)), ("Everything", null)])
        {
            if (time is null)
                menu.Items.Add(new Separator());
            var since = time is { } last ? DateTime.UtcNow - last : (DateTime?)null;
            int count = _running.History.CountToClear(since);
            var item = Parts.Item(name, () =>
            {
                string goes = Parts.Count(count, "1 copy is deleted for good.", "{0} copies are deleted for good.") + " " + Parts.T("What you pinned and your snippets stay.");
                if (_running.Settings.Current.SyncFolder is not null)
                    goes += " " + Parts.T("They go on your other computers too.");
                if (Confirm.Ask(this, time is null ? "Delete the history?" : "Delete these copies?", goes, "Delete", "Cancel"))
                    _running.History.Clear(since: since);
            }, count.ToString("N0", LocalizationService.CurrentCulture));
            item.IsEnabled = count > 0;
            menu.Items.Add(item);
        }

        menu.PlacementTarget = below;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        Parts.Read(menu);
        menu.IsOpen = true;
    }

    // The history in a file

    private const string HistoryFiles = "OddClipboard|*.oddclipboard";

    private async Task SaveHistory(Wpf.Ui.Controls.Button button, TextBlock note)
    {
        ShowNote(note, "");
        if (PasswordWindow.Ask(this, "Save the history in a file", "Choose a password for the file. Without it nobody can open it, not even you.", "Next", twice: true) is not { } password)
            return;
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = $"OddClipboard {DateTime.Now:yyyy-MM-dd}.oddclipboard", DefaultExt = ".oddclipboard", Filter = HistoryFiles };
        if (dialog.ShowDialog(this) != true)
            return;
        string path = dialog.FileName, unfinished = path + ".part";
        await Work(button, note, "Saving...", () =>
        {
            int count;
            using (var file = System.IO.File.Create(unfinished))
                count = HistoryBackup.Export(_running.History, file, password);
            System.IO.File.Move(unfinished, path, overwrite: true);
            return Parts.Count(count, "1 copy is in the file.", "{0} copies are in the file.");
        });
        try { System.IO.File.Delete(unfinished); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
    }

    private async Task AddHistory(Wpf.Ui.Controls.Button button, TextBlock note)
    {
        ShowNote(note, "");
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Parts.T("Histories") + "|*.oddclipboard;*.db;*.sqlite", CheckFileExists = true };
        // Where the other app keeps them on this system, for who has it.
        string other = OperatingSystem.IsWindows() ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ditto") : OperatingSystem.IsMacOS()
            ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Containers/org.p0deje.Maccy/Data/Library/Application Support/Maccy") : "";
        if (System.IO.Directory.Exists(other))
            dialog.InitialDirectory = other;
        if (dialog.ShowDialog(this) != true)
            return;
        bool isOther;
        try
        {
            isOther = OtherHistories.IsOne(dialog.FileName);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            ShowNote(note, Parts.T("That didn't work") + ": " + ex.Message);
            return;
        }

        string? password = null;
        if (!isOther && (password = PasswordWindow.Ask(this, "Add copies from a file", "The password that you chose when you saved it.", "Add", twice: false)) is null)
            return;
        await Work(button, note, "Adding the copies...", () => WhatCameIn(HistoryFile.Add(_running.History, _running.Settings, dialog.FileName, password)));
    }

    internal static string WhatCameIn(HistoryFile.Added added)
    {
        var said = new List<string> { Parts.Count(added.Count, "1 copy was in the file.", "{0} copies were in the file.") };
        if (added.New < added.Count)
            said.Add(Parts.T("{0} of them are new.", added.New.ToString("N0", LocalizationService.CurrentCulture)));
        if (added.Secrets > 0)
            said.Add(Parts.T("{0} more look like a password or a card number, and stayed out.", added.Secrets.ToString("N0", LocalizationService.CurrentCulture)));
        if (added.IsRoomier)
            said.Add(Parts.T("The limits at the top of this page are higher now, so that none of them is deleted."));
        if (!added.IsWhole)
            said.Add(Parts.T("The end of the file is missing."));
        return string.Join(" ", said);
    }

    /// <summary>Something that takes a moment, with a word about it and about how it went.</summary>
    private async Task Work(Wpf.Ui.Controls.Button button, TextBlock note, string doing, Func<string> work)
    {
        button.IsEnabled = false;
        ShowNote(note, Parts.T(doing));
        try
        {
            string said = await Task.Run(work);
            ShowNote(note, said);
        }
        catch (SyncProblem problem)
        {
            ShowNote(note, Parts.T(problem.Message));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            ShowNote(note, Parts.T("That didn't work") + ": " + ex.Message);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    // Rules

    private void FillRules(StackPanel page)
    {
        page.Children.Add(Section("Your own rules"));
        var rules = _running.Settings.Current.Rules;
        for (int i = 0; i < rules.Count; i++)
        {
            int at = i;
            var rule = rules[i];
            var (title, about) = RuleWindow.Describe(rule);
            var on = Switch(all => at < all.Rules.Count && !all.Rules[at].IsOff, (all, isOn) =>
            {
                if (at >= all.Rules.Count)
                    return;
                all.Rules[at].IsOff = !isOn;
                _shownHistory = HistoryPageOf(all); // the switch shows it already
            });
            AutomationProperties.SetName(on, title);
            var edit = Parts.IconButton("\uE70F", "Edit", () =>
            {
                if (RuleWindow.Ask(this, _running, rule) is { } changed)
                    _running.Settings.Change(all =>
                    {
                        if (at < all.Rules.Count)
                            all.Rules[at] = changed;
                    });
            });
            var delete = Parts.IconButton("\uE74D", "Delete", () => _running.Settings.Change(all => all.Rules.Remove(rule)));
            page.Children.Add(Card("\uE71C", "", "", on, edit, delete).Also(card =>
            {
                // What the user wrote is not translated.
                var words = WordsOf(card);
                ((TextBlock)words.Children[0]).Text = title;
                words.Children.Add(Styled(new TextBlock { Text = about }, "SettingDescription"));
            }));
        }

        page.Children.Add(Card("\uE710", "New rule", "Skip, change, or group copies by what is in them or which app they come from.", Push("New rule", () =>
        {
            if (RuleWindow.Ask(this, _running, new CopyRule()) is { } made)
                _running.Settings.Change(all => all.Rules.Add(made));
        })));
    }

    // Other computers

    private TextBlock? _sharing;

    private void FillSharing(StackPanel page)
    {
        page.Children.Add(Section("Your other computers"));
        var note = Note();
        _sharing = null;
        if (_running.Settings.Current.SyncFolder is { } folder)
        {
            var on = Card("\uE895", "Shared through a folder", " ", Push("Open the folder", () => AppInfo.Open(folder)), Push("Stop", () =>
            {
                if (Confirm.Ask(this, "Stop sharing?", "This computer keeps its copies. The encrypted files stay in the folder for your other computers.", "Stop", "Cancel"))
                    _ = Task.Run(_running.Sync.TurnOff);
            }));
            _sharing = (TextBlock)WordsOf(on).Children[1];
            AutomationProperties.SetLiveSetting(_sharing, AutomationLiveSetting.Polite);
            page.Children.Add(on);
            page.Children.Add(Card("\uE8FD", "What is shared", "Secrets are never shared.",
                Choice(all => all.SyncWhat, (all, value) => all.SyncWhat = value, (SyncWhat.Everything, "Everything"), (SyncWhat.Kept, "Pinned copies and snippets"))));
            ShowSharing();
        }
        else
        {
            var choose = Push("Choose a folder", () => { });
            choose.Click += (_, _) => _ = Share(choose, note);
            page.Children.Add(Card("\uE895", "Share your copies", "Choose a folder that all your computers have, like one in OneDrive, Dropbox, or Syncthing. Everything in it is encrypted.", choose));
        }

        page.Children.Add(note);
    }

    private async Task Share(Wpf.Ui.Controls.Button button, TextBlock note)
    {
        ShowNote(note, "");
        var dialog = new Microsoft.Win32.OpenFolderDialog();
        if (dialog.ShowDialog(this) != true)
            return;
        string folder = dialog.FolderName;
        bool isFirst = FolderSync.Look(folder) != SyncFolderState.InUse;
        if (PasswordWindow.Ask(this, "Share your copies", isFirst ? "Choose a password. You need it on your other computers, and nobody can bring it back." : "Another computer uses this folder already. Type the password you chose there.", "Share", twice: isFirst) is not { } password)
            return;
        await Work(button, note, "One moment...", () =>
        {
            _running.Sync.TurnOn(folder, password);
            return "";
        });
    }

    private void ShowSharing()
    {
        if (_sharing is null)
            return;
        var sync = _running.Sync;
        string about = _running.Settings.Current.SyncFolder ?? "";
        _sharing.Text = sync.Problem is { } problem ? Parts.T(problem) : sync.Done is { } done ? about + "  \u00B7  " + Parts.T("Up to date at {0}", done.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture)) : about;
        _sharing.SetResourceReference(TextBlock.ForegroundProperty, sync.Problem is null ? "ThemeTextSecondaryBrush" : "SystemFillColorCautionBrush");
    }

    private void SharingChanged() => Dispatcher.BeginInvoke(ShowSharing);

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
    private bool _wasShared;
    private string _shownHistory = "";

    /// <summary>What the history page is built from, besides its switches.</summary>
    private static string HistoryPageOf(Settings all) => all.SyncFolder + "\n" + string.Join('\n', all.Rules.Select(rule => $"{rule.Find}|{rule.IsPattern}|{rule.App}|{rule.Does}|{rule.With}|{rule.IsOff}"));

    private void FillPrivacy(StackPanel page)
    {
        var settings = _running.Settings.Current;
        (_wasPaused, _leftOut, _wasShared) = (settings.IsPausedNow, settings.LeftOutApps.Count, settings.SyncFolder is not null);
        string where = Parts.T(settings.SyncFolder is null ? "Nothing you copy leaves this computer." : "Only what you share with your other computers leaves it, encrypted with your password.");
        page.Children.Add(Section(settings.SyncFolder is null ? "Your copies stay here" : "Your copies are yours", first: true));
        page.Children.Add(Card("\uE72E", _running.History.Start == HistoryStart.OnlyInMemory ? "The history is only in memory" : "The history is encrypted", _running.History switch
        {
            { HasNoKey: true } => "The system didn't give OddClipboard the key, so nothing is on the disk. It is gone when OddClipboard closes.",
            { Start: HistoryStart.OnlyInMemory } => "OddClipboard couldn't write to its folder, so nothing is on the disk. It is gone when OddClipboard closes.",
            { KeyPlace: KeyPlace.System } => Parts.IsMac ? Parts.T("macOS keeps the key in your keychain.") + " " + where
                : OperatingSystem.IsWindows() ? Parts.T("Windows keeps the key for your account.") + " " + where : Parts.T("Your desktop keeps the key in its keyring.") + " " + where,
            _ => Parts.T("This system has no place for keys, so the key is in a file that only your account can read.") + " " + where
        }));
        page.Children.Add(Card("\uE769", settings.IsPausedNow ? "Paused" : "Pause", settings.IsPausedNow ? "New copies are not kept." : "Copy things without OddClipboard keeping them.", settings.IsPausedNow
            ? [Push("Resume", _running.Resume, does: true)]
            : [Push("For 15 minutes", () => _running.Pause(TimeSpan.FromMinutes(15))), Push("Pause", () => _running.Pause(null))]));

        page.Children.Add(Section("Secrets"));
        page.Children.Add(Card("\uEA18", "Passwords from password managers", "They mark what you copy as secret, and OddClipboard never keeps it. This is always on."));
        page.Children.Add(Card("\uE8D7", "Look for passwords and card numbers", "Hides what looks like a password, a card number, or an access key, and never saves it to the disk.", Switch(all => all.FindSecrets, (all, on) => all.FindSecrets = on)));
        page.Children.Add(Card("\uE916", "What to do with them", "Pin one, and it stays like any other copy.", Choice(all => all.SkipSecrets ? 0 : all.SecretMinutes, (all, value) =>
        {
            all.SkipSecrets = value == 0;
            if (value > 0)
                all.SecretMinutes = value;
        }, (0, "Don't keep them"), (1, "Forget after 1 minute"), (10, "Forget after 10 minutes"), (60, "Forget after 1 hour"))));
        page.Children.Add(Card("\uE7E8", "Delete the history when OddClipboard closes", "Also when you sign out or shut down. What you pinned and your snippets stay.", Switch(all => all.ClearOnExit, (all, on) => all.ClearOnExit = on)));

        page.Children.Add(Section("Apps that are left out"));
        foreach (var app in settings.LeftOutApps.Order(StringComparer.CurrentCultureIgnoreCase))
        {
            var remove = Parts.IconButton("\uE711", "Remove", () => _running.Settings.Change(all => all.LeftOutApps.Remove(app)), Sizes.SmallIcon);
            var card = Card("\uED1A", EntryLook.AppName(app), app.Equals(EntryLook.AppName(app), StringComparison.Ordinal) ? "" : app, remove);
            page.Children.Add(card);
        }

        var add = Push("Add", () => { });
        add.Click += (_, _) => ChooseApp(add);
        if (!_running.Keeper.Clipboard.KnowsPrograms)
            page.Children.Add(Card("\uE7BA", "This doesn't work on your desktop", "Wayland doesn't tell which app you copied from. Pause OddClipboard instead. Passwords from password managers are still left out."));
        page.Children.Add(Card("\uE710", "Leave out an app", "What you copy in it is never kept.", add));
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
        // Someone thinks of it before anything was copied there.
        var open = Platform.Systems.OpenApps().Except(left, StringComparer.OrdinalIgnoreCase).Where(app => !app.StartsWith("OddClipboard", StringComparison.OrdinalIgnoreCase)).OrderBy(EntryLook.AppName, StringComparer.CurrentCultureIgnoreCase).Take(30).ToArray();
        if (open.Length > 0)
        {
            var now = Parts.Item("Open now");
            foreach (var app in open)
                now.Items.Add(Parts.Item(EntryLook.AppName(app), () => LeaveOut(app), isTranslated: true));
            menu.Items.Add(now);
        }

        if (menu.Items.Count > 0)
            menu.Items.Add(new Separator());
        if (OperatingSystem.IsWindows())
            menu.Items.Add(Parts.Item("Find its file...", () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Parts.T("Apps") + "|*.exe", CheckFileExists = true, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) };
                if (dialog.ShowDialog(this) == true)
                    LeaveOut(System.IO.Path.GetFileName(dialog.FileName));
            }));
        menu.Items.Add(Parts.Item("Type its name...", () =>
        {
            if (AskWindow.Ask(this, "Leave out an app", OperatingSystem.IsWindows() ? "Its file name, like keepass.exe" : OperatingSystem.IsMacOS() ? "Its name, like com.example.app" : "Its name, like keepassxc", "",
                problem: name => name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0 ? "An app can't have that name." : null) is { } name)
                LeaveOut(OperatingSystem.IsWindows() && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name + ".exe" : name);
        }));
        menu.PlacementTarget = below;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        Parts.Read(menu);
        menu.IsOpen = true;
    }

    private void SettingsChanged() => Dispatcher.BeginInvoke(() =>
    {
        var settings = _running.Settings.Current;
        foreach (var (_, show) in _shows.ToArray())
            show();
        if (_pages.ContainsKey(PrivacyTab) && (settings.IsPausedNow != _wasPaused || settings.LeftOutApps.Count != _leftOut || settings.SyncFolder is not null != _wasShared))
            Again(PrivacyTab);
        if (_pages.ContainsKey(HistoryTab) && HistoryPageOf(settings) != _shownHistory)
            Again(HistoryTab);
    });

    // Snippets

    private void FillSnippets(StackPanel page)
    {
        var about = Styled(new TextBlock { Text = Parts.T("Texts you need again and again: an address, a reply, or a signature. They are in the clipboard window too, and always stay.") }, "InfoText");
        about.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(about);
        page.Children.Add(Card("\uE710", "New snippet", "It can have a shortcut of its own, and blanks like {date} or {ask:Name} that are filled in when you paste it.", Push("New snippet", () => Edit(null), does: true)));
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
                    if (Confirm.Ask(this, "Delete this snippet?", entry.Title ?? entry.Line, "Delete", "Cancel"))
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
        page.Children.Add(Section("Updates", first: true));
        Wpf.Ui.Controls.Button? button = null;
        var card = Card("\uE9D5", "OddClipboard v" + AppInfo.Version, "OddClipboard looks for updates once a day.", button = Push("Check now", () => _ = CheckForUpdate(button!)));
        _updateText = (TextBlock)WordsOf(card).Children[1];
        AutomationProperties.SetLiveSetting(_updateText, AutomationLiveSetting.Polite);
        page.Children.Add(card);
        page.Children.Add(Card("\uE895", "Look for updates", "Asks GitHub for the newest version. OddClipboard uses the internet for nothing else.", Switch(all => all.LookForUpdates, (all, on) => all.LookForUpdates = on)));
        page.Children.Add(Card("\uE789", "Show what's new", "A small window after an update.", Switch(all => all.ShowNews, (all, on) => all.ShowNews = on)));

        page.Children.Add(Section("Help"));
        page.Children.Add(Link("\uE897", "Website", "How everything works, and downloads for your other computers.", () => AppInfo.Open(AppInfo.Website)));
        page.Children.Add(Link("\uEBE8", "Report a bug", "Or tell us what is missing. It opens GitHub.", () => AppInfo.Open(AppInfo.Repository + "/issues/new/choose")));
        page.Children.Add(Link("\uE9F9", "Open the log", "It helps to find a bug. It never has anything you copied.", () => AppInfo.Open(Log.Folder)));

        page.Children.Add(Section("Links"));
        page.Children.Add(Link("\uE943", "GitHub", "The source code. Report a bug here.", () => AppInfo.Open(AppInfo.Repository)));
        page.Children.Add(Link("\uE8BD", "Discord", "Ask a question or talk to others.", () => AppInfo.Open(AppInfo.Discord)));
        page.Children.Add(Link("\uE722", "OddSnap", "Screenshots and recordings, from the same maker.", () => AppInfo.Open(AppInfo.Family)));

        page.Children.Add(Section("Support"));
        page.Children.Add(Link("\uEB51", "Donate", "OddClipboard has no ads and no paid version. Donations keep it going.", () => AppInfo.Open(AppInfo.Website + "donate/")));

        page.Children.Add(Section("Uninstall"));
        page.Children.Add(OperatingSystem.IsWindows()
            ? Card("\uE74D", "Uninstall OddClipboard", "Your history and settings stay. Delete the history first if you don't want to keep it.", Push("Uninstall", Uninstall))
            : Card("\uE74D", "Uninstall OddClipboard", OperatingSystem.IsMacOS() ? "Quit OddClipboard, then move it from Applications to the Trash." : "Quit OddClipboard, then delete its file."));

        var logo = new Image { Source = AppLogo.Picture, Width = 32, Height = 32, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = Parts.Line("OddClipboard v" + AppInfo.Version);
        var line = Parts.Line(Parts.T("Free and open source clipboard history app"), Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true);
        line.Margin = new Thickness(0, 2, 0, 0);
        DockPanel.SetDock(logo, Dock.Left);
        page.Children.Add(new DockPanel { Margin = new Thickness(16, 24, 16, 4), Children = { logo, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, line } } } });
    }

    private void Uninstall()
    {
        if (!Confirm.Ask(this, "Uninstall OddClipboard?", "It is removed from this PC. Your history and settings stay in their folder.", "Uninstall", "Cancel"))
            return;
        if (Updates.Uninstall())
            _running.Quit();
        else
            AppInfo.Open("ms-settings:appsfeatures"); // a copy without an installer, or from a store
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
            _updateText!.Text = Parts.T("OddClipboard couldn't reach GitHub. Try again later.");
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
