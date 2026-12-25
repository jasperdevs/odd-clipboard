using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using TextBox = System.Windows.Controls.TextBox;

namespace OddClipboard.UI;

/// <summary>A box that shows a shortcut, and records a new one when it is clicked. As in OddSnap.</summary>
internal static partial class ShortcutBox
{
    /// <summary>On Windows, lets the box get shortcuts that Windows has something else for.</summary>
    static partial void Attach(TextBox box);

    /// <param name="said">What to tell the user about it, or empty.</param>
    public static TextBox Create(string name, Func<(uint Modifiers, uint Key)> get, Action<uint, uint> set, Action<string> said, string empty = "None")
    {
        var box = new TextBox();
        box.SetResourceReference(FrameworkElement.StyleProperty, "HotkeyBox");
        box.FlowDirection = System.Windows.FlowDirection.LeftToRight;
        AutomationProperties.SetName(box, Parts.T(name));
        AutomationProperties.SetHelpText(box, Parts.T("Press the keys you want. Delete removes the shortcut."));
        bool isRecording = false;
        void Show()
        {
            isRecording = false;
            var (modifiers, key) = get();
            box.Text = key == 0 ? Parts.T(empty) : HotkeyFormatter.Format(modifiers, key);
        }

        void Stop()
        {
            Show();
            Keyboard.ClearFocus();
        }

        Attach(box);
        Show();
        box.GotFocus += (_, _) =>
        {
            isRecording = true;
            box.Text = Parts.T("Press keys...");
        };
        box.LostFocus += (_, _) => Show();
        box.PreviewKeyDown += (_, e) =>
        {
            if (!isRecording || HotkeyFormatter.IsTab(e))
                return;
            e.Handled = true;
            var pressed = HotkeyFormatter.NormalizeKey(e);
            var held = HotkeyFormatter.GetActiveModifiers();
            if (pressed == Key.Escape && held == 0)
            {
                Stop();
                return;
            }

            if (pressed is Key.Delete or Key.Back && held == 0)
            {
                set(0, 0);
                said("");
                Stop();
                return;
            }

            var (modifiers, key) = HotkeyFormatter.Parse(e);
            if (key == 0)
                return;
            // Shift with a letter is a capital letter, not a shortcut.
            if (HotkeyFormatter.IsUnsafeModifierlessGlobalHotkey(modifiers, key) || modifiers == Shortcuts.Shift && !HotkeyFormatter.IsModifierlessFunctionKey(0, key))
            {
                said(Parts.T(OperatingSystem.IsMacOS() ? "Use ⌘, ⌥, or ⌃ with this key." : "Use Ctrl, Alt, or the Windows key with this key."));
                Stop();
                return;
            }

            said("");
            set(modifiers, key);
            Stop();
        };
        return box;
    }
}
