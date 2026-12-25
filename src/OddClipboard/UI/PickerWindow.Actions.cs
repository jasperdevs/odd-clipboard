using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using OddClipboard.Platform;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.UI;

namespace OddClipboard.UI;

/// <summary>What can be done with a copy.</summary>
internal sealed partial class PickerWindow
{
    /// <summary>What Shift changes about Enter: without formatting, or with it for someone who usually pastes without.</summary>
    private EnterDoes OtherWay() => _running.Settings.Current.Enter == EnterDoes.PastePlain ? EnterDoes.Paste : EnterDoes.PastePlain;

    /// <summary>What was marked, in the order it was marked in, or else the selected one.</summary>
    private IReadOnlyList<long> Chosen => _marked.Count > 0 ? [.. _marked] : Selected is { } entry ? [entry.Id] : [];

    private void PasteSelected(EnterDoes? how = null, JoinWith? join = null, bool staysOpen = false)
    {
        var ids = Chosen;
        if (ids.Count == 0)
            return;
        var does = how ?? _running.Settings.Current.Enter;
        var target = _target;
        WithBlanks(ids, answers => Finish(() => _running.Pasting.Paste(ids, does, target, answers: answers, join: join), copies: does == EnterDoes.Copy, again: staysOpen ? target : null));
    }

    /// <summary>A snippet can ask for something first, such as a name.</summary>
    private void WithBlanks(IReadOnlyList<long> ids, Action<IReadOnlyDictionary<string, string>?> paste)
    {
        if (_running.Pasting.Blanks(ids) is not { Count: > 0 } blanks)
        {
            paste(null);
            return;
        }

        string title = ids.Count == 1 && _running.History.Find(ids[0])?.Title is { Length: > 0 } name ? name : Parts.T("Fill in");
        Dismiss();
        new BlanksWindow(title, blanks, paste).Show();
    }

    private void PasteInTurn()
    {
        var ids = Chosen;
        Dismiss();
        if (!_running.Queue.Start(ids))
            MessageWindow.Show("That doesn't work here", Parts.T("Another app has {0}, or your desktop doesn't give it to apps.", HotkeyFormatter.Shown("Ctrl+V")));
    }

    private void TypeSelected()
    {
        if (Selected is not { } entry)
            return;
        var target = _target;
        WithBlanks([entry.Id], answers => Finish(() => _running.Pasting.TypeOut(entry.Id, target, answers), copies: true));
    }

    private void NameSelected()
    {
        if (Selected is not { } entry)
            return;
        _holds++;
        string? name = AskWindow.Ask(this, "Give it a name", "Name", entry.Title ?? "", mayBeEmpty: entry.Title is not null);
        _holds--;
        if (name is not null)
            _running.History.SetTitle(entry.Id, name);
        Activate();
        Refresh();
        _search.Focus();
    }

    /// <summary>What was copied right before and after it is often what someone looks for as well.</summary>
    private void ShowAmongOthers()
    {
        if (Selected is not { } entry)
            return;
        (_group, _app, _days) = (null, null, 0);
        SetFilter(entry.IsSnippet ? PickerFilter.Snippets : PickerFilter.All);
        _search.Text = "";
        Refresh(selectFirst: true);
        if (IndexOf(_shown, entry.Id) is >= 0 and var at)
            Select(at);
        _search.Focus();
    }

    /// <summary>The link in the browser, or the folder of a file.</summary>
    private void OpenSelected()
    {
        if (Selected is not { } entry || (entry.Kind == ClipKind.Link ? LinkOf(entry) : entry.Kind == ClipKind.Files ? Folder(entry) : null) is not { } address)
            return;
        Dismiss();
        AppInfo.Open(address);
    }

    private void SaveAsFile()
    {
        if (Selected is not { } entry || _running.History.Load(entry.Id) is not { } content)
            return;
        var (ending, data) = entry.Kind == ClipKind.Image && content.Get(ClipFormats.Png) is { } png ? ("png", png) : ("txt", System.Text.Encoding.UTF8.GetBytes(content.AsPlainText().Text ?? ""));
        string name = string.Concat(TextRules.OneLine(entry.Title ?? entry.PageTitle ?? (entry.Kind == ClipKind.Image ? $"{Parts.T("Picture")} {entry.Added.ToLocalTime():yyyy-MM-dd HH.mm.ss}" : entry.Line), 60).Split(Path.GetInvalidFileNameChars())).Trim(' ', '.', '…');
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = (name.Length > 0 ? name : "Copy") + "." + ending, DefaultExt = "." + ending, Filter = $"{ending.ToUpperInvariant()}|*.{ending}" };
        _holds++;
        Topmost = false; // the dialog is not the window's own on every system, and would be below it
        try
        {
            if (dialog.ShowDialog(this) == true)
            {
                File.WriteAllBytes(dialog.FileName, data);
                Dismiss();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageWindow.Show("That didn't work", ex.Message);
        }
        finally
        {
            _holds--;
            Topmost = true;
        }

        if (IsVisible)
        {
            Activate();
            _search.Focus();
        }
    }

    // Dragging a copy into another program

    private static string DragFolder => Path.Combine(AppPaths.Data, "dragged");

    /// <summary>Pictures that were dragged went out as files. They are deleted when OddClipboard starts and when it closes.</summary>
    internal static void ForgetDragged()
    {
        try
        {
            if (Directory.Exists(DragFolder))
                Directory.Delete(DragFolder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("drag", ex.Message);
        }
    }

    internal void DragOut(PickerRow row)
    {
        _list.SelectedItem = row;
        IReadOnlyList<long> ids = _marked.Contains(row.Entry.Id) ? [.. _marked] : [row.Entry.Id];
        if (DataFor(ids) is not { } data)
            return;
        _holds++;
        var done = System.Windows.DragDropEffects.None;
        try
        {
            done = System.Windows.DragDrop.DoDragDrop(row, data, System.Windows.DragDropEffects.Copy);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            Log.Warning("drag", ex.Message);
        }
        finally
        {
            _holds--;
        }

        if (done == System.Windows.DragDropEffects.None)
        {
            if (IsVisible)
                Activate();
            _search.Focus();
            return;
        }

        foreach (long id in ids)
            _running.History.MarkPasted(id, moveUp: false);
        Dismiss();
    }

    internal System.Windows.DataObject? DataFor(IReadOnlyList<long> ids)
    {
        if (_running.Pasting.ForDragging(ids) is not { } content)
            return null;
        var data = new System.Windows.DataObject();
        if (content.Files.Count > 0)
            data.SetData(System.Windows.DataFormats.FileDrop, content.Files.ToArray());
        else if (content.Text is { } text)
            data.SetData(System.Windows.DataFormats.UnicodeText, text);
        else if (content.Get(ClipFormats.Png) is { } png)
        {
            // A picture goes into a folder, a mail, or a website as a file, and that is what all of them take.
            try
            {
                Directory.CreateDirectory(DragFolder);
                string path = Path.Combine(DragFolder, $"{Parts.T("Picture")} {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
                File.WriteAllBytes(path, png);
                data.SetData(System.Windows.DataFormats.FileDrop, new[] { path });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Warning("drag", ex.Message);
                return null;
            }
        }
        else
            return null;
        return data;
    }

    /// <summary>Goes away first, so that the program below is in front again when it should paste.</summary>
    /// <param name="again">Opens again for this one afterwards, for filling in a form.</param>
    private void Finish(Func<PasteResult> work, bool copies = false, PasteTarget? again = null)
    {
        Dismiss();
        Task.Run(() =>
        {
            PasteResult result;
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                Log.Error("paste", ex);
                result = PasteResult.Failed;
            }

            Dispatcher.BeginInvoke(() =>
            {
                if (result == PasteResult.Failed)
                    MessageWindow.Show("That didn't work", "Another app is using the clipboard right now. Try again in a moment.");
                else if (result == PasteResult.OnlyCopied && !copies)
                    MessageWindow.Show("It is on the clipboard", Parts.T("Press {0} where you want it.", HotkeyFormatter.Shown("Ctrl+V")));
                else if (result == PasteResult.Pasted && again is not null && !IsVisible)
                    Open(again);
            });
        });
    }

    private void DeleteSelected()
    {
        var ids = Chosen;
        if (ids.Count == 0)
            return;
        _marked.Clear();
        if (_running.History.Delete(ids) is { Items.Count: > 0 } deleted)
            _deleted.Add((deleted, null));
        (_typedSince, _sayDeleted) = (false, true);
        Refresh();
    }

    private void Undo()
    {
        if (_deleted is not [.., var last])
            return;
        _deleted.RemoveAt(_deleted.Count - 1);
        if (last.Former is { } former)
        {
            _running.History.PutBack(former);
            Refresh(select: former.Id);
            SayBack();
            return;
        }

        var deleted = last.Deleted!;
        long[] before = [.. deleted.Items.Select(item => item.Entry.Id)];
        _running.History.Restore(deleted);
        // They have other numbers now, and one of them may have been edited before.
        for (int i = 0; i < _deleted.Count; i++)
            if (_deleted[i].Former is { } older && Array.IndexOf(before, older.Id) is >= 0 and var at)
                _deleted[i] = (null, older with { Id = deleted.Items[at].Entry.Id });
        Refresh(select: deleted.Items[0].Entry.Id);
        SayBack();
    }

    private void SayBack()
    {
        _sayDeleted = false;
        _note = Parts.T("It is back") + (_deleted.Count == 0 ? "" : "  ·  " + Parts.T("{0} brings back more", HotkeyFormatter.Shown("Ctrl+Z")));
        ShowStatus();
    }

    /// <summary>What was deleted should be gone, also from memory.</summary>
    private void ForgetDeleted()
    {
        _forget.Stop();
        _deleted.Clear();
    }

    /// <summary>The line at the bottom says how to bring it back. Not anymore after the window was closed.</summary>
    private bool _sayDeleted;

    private void PinSelected()
    {
        var ids = Chosen;
        bool pin = ids.Any(id => _running.History.Find(id)?.IsPinned == false);
        _marked.Clear();
        foreach (long id in ids)
            _running.History.SetPinned(id, pin);
        Refresh();
    }

    private void EditSelected()
    {
        if (Selected is { Kind: ClipKind.Image or ClipKind.Files } other)
        {
            _note = Parts.T(other.Kind == ClipKind.Image ? "A picture can't be changed here" : "A file can't be changed here");
            ShowStatus();
            return;
        }

        if (Selected is { } entry && entry.Kind is not (ClipKind.Image or ClipKind.Files) && _running.History.Load(entry.Id)?.Text is { } text && !IsTooLong(text))
            OpenEditor(new EditWindow(_running, entry, text, _target));
    }

    private void SaveAsSnippet()
    {
        if (Selected is { } entry && _running.History.Load(entry.Id)?.Text is { Length: > 0 } text && !IsTooLong(text))
            OpenEditor(new EditWindow(_running, entry.IsSnippet ? entry : null, text, _target, isSnippet: true));
    }

    /// <summary>The editor would take many seconds to show it, and more for each letter.</summary>
    private bool IsTooLong(string text)
    {
        if (text.Length <= EditWindow.MostLetters)
            return false;
        _note = Parts.T("Too long to edit here. The menu can save it as a file.");
        ShowStatus();
        return true;
    }

    private void NewSnippet() => OpenEditor(new EditWindow(_running, null, "", _target, isSnippet: true));

    private void OpenEditor(EditWindow editor)
    {
        Dismiss();
        editor.Show();
        editor.Activate();
    }

    /// <summary>The menu that is open now. It goes when the window goes.</summary>
    private ContextMenu? _menu;

    private void OpenMenu(ContextMenu menu, UIElement? below)
    {
        _holds++;
        _menu = menu;
        menu.Closed += (_, _) =>
        {
            _holds--;
            if (_menu == menu)
                _menu = null;
            _search.Focus();
        };
        menu.PlacementTarget = below ?? this;
        menu.Placement = below is null ? PlacementMode.MousePoint : PlacementMode.Bottom;
        Parts.Read(menu);
        menu.IsOpen = true;
    }

    private ContextMenu MenuFor(ClipEntry entry)
    {
        var menu = Parts.Menu();
        string? K(string keys) => HotkeyFormatter.Shown(keys);
        bool hasText = entry.Kind is not (ClipKind.Image or ClipKind.Files);
        if (_marked.Count > 1)
        {
            FillForSeveral(menu);
            return menu;
        }

        menu.Items.Add(Parts.Item("Paste", () => PasteSelected(EnterDoes.Paste), _running.Settings.Current.Enter == EnterDoes.Paste ? K("Enter") : null));
        if (hasText || entry.Kind == ClipKind.Files)
            menu.Items.Add(Parts.Item(entry.Kind == ClipKind.Files ? "Paste the path" : "Paste as plain text", () => PasteSelected(EnterDoes.PastePlain), OtherWay() == EnterDoes.PastePlain ? K("Shift+Enter") : K("Enter")));
        if (entry is { Kind: ClipKind.Image, PictureText: { Length: > 0 } words })
            menu.Items.Add(Parts.Item("Paste the text in it", () => Finish(() => _running.Pasting.PasteText(words, _target))));
        if (hasText)
            AddChanges(menu, entry);
        menu.Items.Add(Parts.Item("Copy", () => PasteSelected(EnterDoes.Copy), K("Ctrl+C")));
        if (entry.Kind == ClipKind.Link && LinkOf(entry) is not null)
            menu.Items.Add(Parts.Item("Open the link", OpenSelected, K("Ctrl+O")));
        if (entry.Kind == ClipKind.Files && Folder(entry) is not null)
            menu.Items.Add(Parts.Item("Open the folder", OpenSelected, K("Ctrl+O")));

        menu.Items.Add(new Separator());
        if (entry.IsSensitive)
            menu.Items.Add(Parts.Item("Show what is hidden", () =>
            {
                if (!_running.Settings.Current.ShowPreview)
                    TogglePreview();
                _preview.Reveal();
            }));
        if (!entry.IsSnippet)
            menu.Items.Add(Parts.Item(entry.IsPinned ? "Unpin" : "Pin", PinSelected, K("Ctrl+P")));
        if (entry is { IsPinned: true, IsSnippet: false } && (_onTop > 1 || _filter == PickerFilter.Pinned))
        {
            void Move(int by)
            {
                _running.History.MovePinned(entry.Id, by);
                Refresh();
            }

            menu.Items.Add(Parts.Item("Move up", () => Move(-1), K("Alt+Up")));
            menu.Items.Add(Parts.Item("Move down", () => Move(1), K("Alt+Down")));
        }

        menu.Items.Add(GroupMenu(entry));
        if (hasText)
            menu.Items.Add(Parts.Item("Edit", EditSelected, K("Ctrl+E")));
        if (hasText && !entry.IsSnippet)
            menu.Items.Add(Parts.Item("Save as snippet", SaveAsSnippet, K("Ctrl+S")));
        if (_search.Text.Trim().Length > 0 || _filter != PickerFilter.All || IsFiltered)
            menu.Items.Add(Parts.Item("Show in the whole list", ShowAmongOthers, K("Ctrl+G")));
        menu.Items.Add(MoreFor(entry, hasText));

        menu.Items.Add(new Separator());
        menu.Items.Add(Parts.Item("Delete", DeleteSelected, Parts.IsMac ? "⌘⌫" : "Del"));
        return menu;
    }

    /// <summary>What is needed now and then. The menu itself stays short.</summary>
    private MenuItem MoreFor(ClipEntry entry, bool hasText)
    {
        var more = Parts.Item("More");
        if (!entry.IsSnippet)
            more.Items.Add(Parts.Item("Give it a name", NameSelected, "F2"));
        if (_running.Paster.CanPaste)
            more.Items.Add(Parts.Item("Paste and stay open", () => PasteSelected(staysOpen: true), HotkeyFormatter.Shown("Alt+Enter")));
        if (hasText && _running.Paster.CanType)
            more.Items.Add(Parts.Item("Paste by typing", TypeSelected));
        if (entry.Kind != ClipKind.Files)
            more.Items.Add(Parts.Item("Save as a file...", SaveAsFile));
        // A snippet by its name, because that says more than a number.
        string command = Commands.CommandLine.Quote("paste", Commands.Call.NameOf(entry));
        more.Items.Add(Parts.Item("Copy as a terminal command", () => Finish(() => _running.Keeper.Clipboard.Write(ClipContent.FromText(command)) ? PasteResult.OnlyCopied : PasteResult.Failed, copies: true)));
        if (!entry.IsSnippet && Commands.CommandLine.PageOf(_running.History, entry.Id) is { } page)
            more.Items.Add(Parts.Item("Open the page it is from", () =>
            {
                Dismiss();
                AppInfo.Open(page);
            }));
        if (entry is { IsSnippet: false, SourceApp: { Length: > 0 } app })
        {
            more.Items.Add(new Separator());
            more.Items.Add(Parts.Item(Parts.T("Never keep copies from {0}", EntryLook.AppName(app)), () => LeaveOut(app), isTranslated: true));
        }

        return more;
    }

    /// <summary>Several are marked.</summary>
    private void FillForSeveral(ContextMenu menu)
    {
        var usual = _running.Settings.Current.JoinWith;
        var entries = _marked.Select(_running.History.Find).OfType<ClipEntry>().ToArray();
        menu.Items.Add(Parts.Item("Paste", () => PasteSelected(), HotkeyFormatter.Shown("Enter")));
        if (entries.All(entry => entry.Kind is not (ClipKind.Image or ClipKind.Files)))
        {
            var together = Parts.Item("Put between them");
            foreach (var (join, name) in Joins)
            {
                var item = Parts.Item(name, () => PasteSelected(join: join));
                item.IsChecked = join == usual;
                together.Items.Add(item);
            }

            menu.Items.Add(together);
        }

        menu.Items.Add(Parts.Item("Paste one after the other", PasteInTurn));
        menu.Items.Add(Parts.Item("Copy", () => PasteSelected(EnterDoes.Copy), HotkeyFormatter.Shown("Ctrl+C")));
        menu.Items.Add(new Separator());
        menu.Items.Add(Parts.Item(entries.All(entry => entry.IsPinned) ? "Unpin" : "Pin", PinSelected, HotkeyFormatter.Shown("Ctrl+P")));
        if (Selected is { } selected)
            menu.Items.Add(GroupMenu(selected));
        menu.Items.Add(new Separator());
        menu.Items.Add(Parts.Item("Delete", DeleteSelected, Parts.IsMac ? "⌘⌫" : "Del"));
    }

    internal static readonly (JoinWith Join, string Name)[] Joins =
        [(JoinWith.Line, "A new line"), (JoinWith.EmptyLine, "An empty line"), (JoinWith.Space, "A space"), (JoinWith.Comma, "A comma"), (JoinWith.Tab, "A tab"), (JoinWith.Nothing, "Nothing")];

    /// <summary>Only those that would change this text. The copy itself stays as it is.</summary>
    private void AddChanges(ContextMenu menu, ClipEntry entry)
    {
        if (_running.History.Load(entry.Id)?.Text is not { } text || text.Length > 2_000_000)
            return;
        var some = Transforms.All.Where(change => change.Changes(text)).ToArray();
        if (some.Length == 0)
            return;
        var more = Parts.Item("Change and paste");
        foreach (var change in some)
            more.Items.Add(Parts.Item(change.Name, () => Finish(() => _running.Pasting.PasteText(change.Apply(text) ?? text, _target, entry.IsSensitive))));
        menu.Items.Add(more);
    }

    private MenuItem GroupMenu(ClipEntry entry)
    {
        var menu = Parts.Item("Group");
        void Set(string? group)
        {
            foreach (long id in Chosen)
                _running.History.SetGroup(id, group);
            _marked.Clear();
            Refresh();
        }

        foreach (var group in _running.History.Groups)
        {
            var item = Parts.Item(group, () => Set(group), isTranslated: true);
            item.IsChecked = string.Equals(group, entry.Group, StringComparison.CurrentCultureIgnoreCase);
            menu.Items.Add(item);
        }

        if (menu.Items.Count > 0)
            menu.Items.Add(new Separator());
        menu.Items.Add(Parts.Item("New group...", () =>
        {
            _holds++;
            var name = AskWindow.Ask(this, "New group", "Name", "");
            _holds--;
            if (name is { Length: > 0 })
                Set(name);
            Activate();
            _search.Focus();
        }));
        if (entry.Group is not null)
            menu.Items.Add(Parts.Item("Take out of the group", () => Set(null)));
        return menu;
    }

    private void LeaveOut(string app)
    {
        _holds++;
        bool yes = Confirm.Ask(this, Parts.T("Never keep copies from {0}?", EntryLook.AppName(app)), "The ones that are here are deleted. You can change this in the privacy settings.", "Never keep", "Cancel");
        _holds--;
        if (yes)
        {
            _running.Settings.Change(all =>
            {
                if (!all.LeftOutApps.Contains(app, StringComparer.OrdinalIgnoreCase))
                    all.LeftOutApps.Add(app);
            });
            _running.History.DeleteFrom(app);
        }

        Activate();
        Refresh();
        _search.Focus();
    }

    /// <summary>Only web addresses, and nothing else that a program could be started with.</summary>
    internal static string? LinkOf(ClipEntry entry) => TextRules.WebAddress(entry.Text);

    private static string? Folder(ClipEntry entry)
    {
        var first = entry.Text.Split('\n', 2)[0].Trim();
        return Path.IsPathRooted(first) && Path.GetDirectoryName(first) is { Length: > 0 } folder && Directory.Exists(folder) ? folder : null;
    }
}
