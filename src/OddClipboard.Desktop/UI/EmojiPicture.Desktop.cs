using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace OddClipboard.UI;

/// <summary>Linux and macOS draw emoji in color themselves.</summary>
internal static class EmojiPicture
{
    /// <summary>Adds a text, bold or not, to a block.</summary>
    public static void Add(TextBlock block, string text, FontWeight? weight = null) => block.Inlines.Add(weight is { } heavy ? new Run(text) { FontWeight = heavy } : new Run(text));
}
