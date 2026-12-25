using System.Windows;
using System.Windows.Media;
using OddSnap.UI;
using Button = Wpf.Ui.Controls.Button;

namespace OddClipboard.UI;

/// <summary>OddSnap's question before something is lost, but Enter and the keyboard are on the button that keeps it.</summary>
internal static class Confirm
{
    public static bool Ask(Window owner, string title, string message, string yes, string no)
    {
        var dialog = ThemedConfirmDialog.Create(title, message, yes, no);
        if (owner.IsVisible)
            dialog.Owner = owner;
        else
            (dialog.Topmost, dialog.WindowStartupLocation) = (true, WindowStartupLocation.CenterScreen);
        dialog.Loaded += (_, _) =>
        {
            var buttons = Buttons(dialog).ToArray();
            if (buttons.FirstOrDefault(button => button.IsCancel) is not { } keeps)
                return;
            foreach (var button in buttons)
                button.IsDefault = button == keeps;
            keeps.Focus();
        };
        dialog.ShowDialog();
        return dialog.Confirmed;
    }

    private static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Button button)
                yield return button;
            else
                foreach (var inside in Buttons(child))
                    yield return inside;
        }
    }
}
