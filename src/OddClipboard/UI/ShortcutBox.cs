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

    /// <summary>On Windows, the keyboard stays about there after a shortcut was recorded, so that Tab goes on from that place.</summary>
    static partial void StayNear(TextBox box);

    /// <summary>What to say when these keys can't be taken. Null when they can.</summary>
    /// <param name="own">The property with the keys of this box, or empty for a snippet.</param>
    public static string? ProblemOf(Settings settings, string own, uint modifiers, uint key) => Commands.KeyNames.ProblemOf(settings, own, modifiers, key) switch
    {
        Commands.KeyProblem.InEveryApp => Parts.T("{0} already does something in every app. Choose another one.", HotkeyFormatter.Format(modifiers, key)),
        Commands.KeyProblem.UsedHere => Parts.T("OddClipboard already uses {0}. Choose another one.", HotkeyFormatter.Format(modifiers, key)),
        _ => null
    };

    /// <param name="problem">Says why these keys can't be taken, or null.</param>
    /// <param name="said">What to tell the user about it, or empty.</param>
    /// <param name="then">Where the keyboard goes when a shortcut was taken.</param>
    public static TextBox Create(string name, Func<(uint Modifiers, uint Key)> get, Action<uint, uint> set, Func<uint, uint, string?> problem, Action<string> said, string empty = "None", Action? then = null)
    {
        var box = new TextBox();
        box.SetResourceReference(FrameworkElement.StyleProperty, "HotkeyBox");
        box.FlowDirection = System.Windows.FlowDirection.LeftToRight;
        AutomationProperties.SetName(box, Parts.T(name));
        AutomationProperties.SetHelpText(box, Parts.T("Press the keys you want. Delete removes the shortcut."));
        box.ToolTip = Parts.T("Press the keys you want. Delete removes the shortcut.");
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
            StayNear(box);
            if (box.IsKeyboardFocused)
                Keyboard.ClearFocus();
        }

        Attach(box);
        Show();
        box.GotFocus += (_, _) =>
        {
            isRecording = true;
            said("");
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
                said(Parts.T(Parts.IsMac ? "Use ⌘, ⌥, or ⌃ with this key." : "Use Ctrl, Alt, or the Windows key with this key."));
                Stop();
                return;
            }

            if (problem(modifiers, key) is { } sentence)
            {
                Stop();
                said(sentence);
                return;
            }

            said("");
            set(modifiers, key);
            Stop();
            if (get() == (modifiers, key))
                then?.Invoke();
        };
        return box;
    }
}
