using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using OddSnap.Toolkit;

namespace OddClipboard.UI;

internal sealed partial class PickerWindow
{
    partial void DressForSystem()
    {
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6) });
        // On a Mac a panel that comes over the work of others is glass, like Spotlight. Only the rows lie on it.
        if (Desktop.Current.Glass == GlassKind.None)
            return;
        Background = System.Windows.Media.Brushes.Transparent;
        _content.SetResourceReference(Border.BackgroundProperty, "PanelBackgroundBrush");
        // What you read in peace is not on glass.
        _preview.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
    }
}
