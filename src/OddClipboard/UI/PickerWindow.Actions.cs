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

    private void PasteSelected(EnterDoes? how = null)
    {
        IReadOnlyList<long> ids = _marked.Count > 0 ? [.. _marked] : Selected is { } entry ? [entry.Id] : [];
        if (ids.Count == 0)
            return;
        var does = how ?? _running.Settings.Current.Enter;
        Finish(() => _running.Pasting.Paste(ids, does, _target), copies: does == EnterDoes.Copy);
    }

    /// <summary>Goes away first, so that the program below is in front again when it should paste.</summary>
    private void Finish(Func<PasteResult> work, bool copies = false)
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
            });
        });
    }

    private void DeleteSelected()
    {
        IReadOnlyList<long> ids = _marked.Count > 0 ? [.. _marked] : Selected is { } entry ? [entry.Id] : [];
        if (ids.Count == 0)
            return;
        _marked.Clear();
        _deleted = _running.History.Delete(ids) is { Items.Count: > 0 } deleted ? deleted : null;
        Refresh();
    }

    private void Undo()
    {
        if (_deleted is not { } deleted)
            return;
        _deleted = null;
        _running.History.Restore(deleted);
        Refresh();
    }

    private void PinSelected()
    {
        if (Selected is not { } entry)
            return;
        IReadOnlyList<long> ids = _marked.Count > 0 ? [.. _marked] : [entry.Id];
        bool pin = !entry.IsPinned;
        _marked.Clear();
        foreach (long id in ids)
            _running.History.SetPinned(id, pin);
        Refresh();
    }

    private void EditSelected()
    {
        if (Selected is { } entry && entry.Kind is not (ClipKind.Image or ClipKind.Files) && _running.History.Load(entry.Id)?.Text is { } text)
            OpenEditor(new EditWindow(_running, entry, text, _target));
    }

    private void SaveAsSnippet()
    {
        if (Selected is { } entry && _running.History.Load(entry.Id)?.Text is { Length: > 0 } text)
            OpenEditor(new EditWindow(_running, entry.IsSnippet ? entry : null, text, _target, isSnippet: true));
    }

    private void OpenEditor(EditWindow editor)
    {
        Dismiss();
        editor.Show();
        editor.Activate();
    }

    private void OpenMenu(ContextMenu menu, UIElement? below)
    {
        _holds++;
        menu.Closed += (_, _) =>
        {
            _holds--;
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

        menu.Items.Add(Parts.Item("Paste", () => PasteSelected(EnterDoes.Paste), _running.Settings.Current.Enter == EnterDoes.Paste ? K("Enter") : null));
        if (hasText || entry.Kind == ClipKind.Files)
            menu.Items.Add(Parts.Item(entry.Kind == ClipKind.Files ? "Paste the path" : "Paste as plain text", () => PasteSelected(EnterDoes.PastePlain), OtherWay() == EnterDoes.PastePlain ? K("Shift+Enter") : K("Enter")));
        if (entry is { Kind: ClipKind.Image, PictureText: { Length: > 0 } words })
            menu.Items.Add(Parts.Item("Paste the text in it", () => Finish(() => _running.Pasting.PasteText(words, _target))));
        if (hasText)
            AddChanges(menu, entry);
        menu.Items.Add(Parts.Item("Copy", () => PasteSelected(EnterDoes.Copy), K("Ctrl+C")));
        // A snippet by its name, because that says more than a number.
        string command = Commands.CommandLine.Quote("paste", entry is { IsSnippet: true, Title: { Length: > 0 } title } ? title : entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        menu.Items.Add(Parts.Item("Copy as command", () => Finish(() => _running.Keeper.Clipboard.Write(ClipContent.FromText(command)) ? PasteResult.OnlyCopied : PasteResult.Failed, copies: true)));
        if (entry.Kind == ClipKind.Link && LinkOf(entry) is { } link)
            menu.Items.Add(Parts.Item("Open the link", () =>
            {
                Dismiss();
                AppInfo.Open(link);
            }));
        if (entry.Kind == ClipKind.Files && Folder(entry) is { } folder)
            menu.Items.Add(Parts.Item("Open the folder", () =>
            {
                Dismiss();
                AppInfo.Open(folder);
            }));

        menu.Items.Add(new Separator());
        if (!entry.IsSnippet)
            menu.Items.Add(Parts.Item(entry.IsPinned ? "Unpin" : "Pin", PinSelected, K("Ctrl+P")));
        menu.Items.Add(GroupMenu(entry));
        if (hasText)
            menu.Items.Add(Parts.Item("Edit", EditSelected, K("Ctrl+E")));
        if (hasText && !entry.IsSnippet)
            menu.Items.Add(Parts.Item("Save as snippet", SaveAsSnippet, K("Ctrl+S")));

        menu.Items.Add(new Separator());
        if (entry is { IsSnippet: false, SourceApp: { Length: > 0 } app })
            menu.Items.Add(Parts.Item(Parts.T("Never keep copies from {0}", EntryLook.AppName(app)), () => LeaveOut(app), isTranslated: true));
        menu.Items.Add(Parts.Item("Delete", DeleteSelected, OperatingSystem.IsMacOS() ? "⌘⌫" : "Del"));
        return menu;
    }

    /// <summary>Only those that would change this text. The copy itself stays as it is.</summary>
    private void AddChanges(ContextMenu menu, ClipEntry entry)
    {
        if (_running.History.Load(entry.Id)?.Text is not { } text || text.Length > 2_000_000)
            return;
        var some = Transforms.All.Where(change => change.Changes(text)).ToArray();
        if (some.Length == 0)
            return;
        var more = Parts.Item("Paste changed");
        foreach (var change in some)
            more.Items.Add(Parts.Item(change.Name, () => Finish(() => _running.Pasting.PasteText(change.Apply(text) ?? text, _target, entry.IsSensitive))));
        menu.Items.Add(more);
    }

    private MenuItem GroupMenu(ClipEntry entry)
    {
        var menu = Parts.Item("Group");
        void Set(string? group)
        {
            _running.History.SetGroup(entry.Id, group);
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
        bool yes = ThemedConfirmDialog.Confirm(this, Parts.T("Never keep copies from {0}?", EntryLook.AppName(app)), "The ones that are here are deleted. You can change this in the privacy settings.", "Never keep", "Cancel");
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
    internal static string? LinkOf(ClipEntry entry)
    {
        var text = entry.Text.Trim();
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var address) && (address.Scheme is "http" or "https") ? address.AbsoluteUri : null;
    }

    private static string? Folder(ClipEntry entry)
    {
        var first = entry.Text.Split('\n', 2)[0].Trim();
        return Path.IsPathRooted(first) && Path.GetDirectoryName(first) is { Length: > 0 } folder && Directory.Exists(folder) ? folder : null;
    }
}
