using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using OddClipboard.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddClipboard.UI;

/// <summary>One rule for new copies, with a place to try it before it is saved.</summary>
internal sealed class RuleWindow : BareWindow
{
    private static readonly (RuleDoes Does, string Name)[] Ways = [(RuleDoes.Skip, "Don't keep it"), (RuleDoes.Replace, "Replace what was found"), (RuleDoes.Change, "Change it"), (RuleDoes.Group, "Put it in a group")];

    private readonly TextBox _find, _with, _try;
    private readonly Wpf.Ui.Controls.ToggleSwitch _pattern;
    private readonly ComboBox _app = new() { MinWidth = 160, HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch }, _way = new() { MinWidth = 160, HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch }, _change = new() { MinWidth = 160, HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch };
    private readonly List<string> _apps = [""], _changes = [Rules.Plain];
    private readonly TextBlock _result = Parts.Line("", Sizes.SmallText, "TextFillColorSecondaryBrush", wraps: true), _withLabel, _said;
    private CopyRule? _saved;

    internal RuleWindow(Running running, CopyRule rule)
    {
        Title = Parts.T("Rule");
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = UiChrome.UiFontFamily;
        OddSnapWindowChrome.Apply(this);
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        var words = new StackPanel();
        TextBlock Label(string text)
        {
            var label = Parts.Line(Parts.T(text));
            label.Margin = new Thickness(0, 16, 0, 6);
            words.Children.Add(label);
            return label;
        }

        TextBox Field(string name, string value)
        {
            var box = new TextBox { Text = value, Height = Sizes.ControlHeight, FontSize = Sizes.Text, MaxLength = 1000, Padding = new Thickness(12, 4, 12, 4), VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, Parts.T(name));
            box.TextChanged += (_, _) => Try();
            words.Children.Add(box);
            return box;
        }

        void Add(ComboBox box, string name)
        {
            AutomationProperties.SetName(box, Parts.T(name));
            words.Children.Add(box);
        }

        var heading = Parts.Line(Title, Sizes.Subtitle, wraps: true);
        heading.FontWeight = FontWeights.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        words.Children.Add(heading);
        Label("When a copy has this in it");
        _find = Field("When a copy has this in it", rule.Find);
        _find.PlaceholderText = Parts.T("Anything");
        _pattern = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = rule.IsPattern, OffContent = Parts.T("Off"), OnContent = Parts.T("On"), LabelPosition = "Left".ToLabelPosition() };
        AutomationProperties.SetName(_pattern, Parts.T("Regular expression"));
        var line = Parts.Line(Parts.T("Regular expression"));
        line.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(_pattern, Dock.Right);
        words.Children.Add(new DockPanel { Margin = new Thickness(0, 8, 0, 0), Children = { _pattern, line } });

        Label("And comes from");
        _app.Items.Add(new ComboBoxItem { Content = Parts.T("Any app") });
        foreach (var app in running.History.Entries.Select(entry => entry.SourceApp).OfType<string>().Append(rule.App).Where(app => app.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(EntryLook.AppName, StringComparer.CurrentCultureIgnoreCase))
        {
            _apps.Add(app);
            _app.Items.Add(new ComboBoxItem { Content = EntryLook.AppName(app) });
        }

        _app.SelectedIndex = Math.Max(0, _apps.FindIndex(app => app.Equals(rule.App, StringComparison.OrdinalIgnoreCase)));
        Add(_app, "And comes from");

        Label("Then");
        foreach (var (_, name) in Ways)
            _way.Items.Add(new ComboBoxItem { Content = Parts.T(name) });
        _way.SelectedIndex = Array.FindIndex(Ways, way => way.Does == rule.Does);
        Add(_way, "Then");
        _withLabel = Label("With");
        _with = Field("With", rule.Does == RuleDoes.Change ? "" : rule.With);
        _change.Items.Add(new ComboBoxItem { Content = Parts.T("Remove fonts and colors") });
        foreach (var change in Transforms.All)
        {
            _changes.Add(change.Id);
            _change.Items.Add(new ComboBoxItem { Content = Parts.T(change.Name) });
        }

        _change.SelectedIndex = Math.Max(0, _changes.IndexOf(rule.With));
        Add(_change, "With");

        Label("Try it");
        _try = Field("Try it", "");
        _try.PlaceholderText = Parts.T("Write something that you could copy");
        _result.Margin = new Thickness(0, 6, 0, 0);
        _result.MinHeight = 18;
        AutomationProperties.SetLiveSetting(_result, AutomationLiveSetting.Polite);
        words.Children.Add(_result);
        _said = Parts.Line("", Sizes.SmallText, "SystemFillColorCautionBrush", wraps: true);
        _said.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_said, AutomationLiveSetting.Polite);
        words.Children.Add(_said);

        var save = WindowParts.Answer("Save", () =>
        {
            var made = Made();
            if (Rules.ProblemOf(made) is { } problem)
            {
                _said.Text = Parts.T(problem);
                _said.Visibility = Visibility.Visible;
                return;
            }

            _saved = made;
            _saved.IsOff = rule.IsOff;
            Close();
        }, does: true);
        save.IsDefault = true;
        var layout = new StackPanel { Children = { new Border { Padding = WindowParts.Edge, Child = new ScrollViewer { MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = words } }, WindowParts.Footer(null, WindowParts.Answer("Cancel", Close, cancels: true), save) } };
        Content = layout;
        Parts.Read(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        foreach (var box in (ComboBox[])[_app, _way, _change])
            box.SelectionChanged += (_, _) => Try();
        _pattern.Checked += (_, _) => Try();
        _pattern.Unchecked += (_, _) => Try();
        Try();
        Loaded += (_, _) => _find.Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || _app.IsDropDownOpen || _way.IsDropDownOpen || _change.IsDropDownOpen)
                return;
            e.Handled = true;
            Close();
        };
    }

    private CopyRule Made()
    {
        var does = Ways[Math.Max(0, _way.SelectedIndex)].Does;
        return new CopyRule
        {
            Find = _find.Text, IsPattern = _pattern.IsChecked == true, App = _apps[Math.Max(0, _app.SelectedIndex)], Does = does,
            With = does switch { RuleDoes.Skip => "", RuleDoes.Change => _changes[Math.Max(0, _change.SelectedIndex)], _ => _with.Text }
        };
    }

    private void Try()
    {
        if (_try is null || _said is null)
            return; // it is still being made
        var rule = Made();
        _change.Visibility = rule.Does == RuleDoes.Change ? Visibility.Visible : Visibility.Collapsed;
        _with.Visibility = rule.Does is RuleDoes.Replace or RuleDoes.Group ? Visibility.Visible : Visibility.Collapsed;
        _withLabel.Visibility = rule.Does == RuleDoes.Skip ? Visibility.Collapsed : Visibility.Visible;
        _withLabel.Text = Parts.T(rule.Does == RuleDoes.Group ? "Group" : rule.Does == RuleDoes.Change ? "How" : "With");
        _said.Visibility = Visibility.Collapsed;
        if (_try.Text.Length == 0 || Rules.ProblemOf(rule) is not null)
        {
            _result.Text = "";
            return;
        }

        string? app = rule.App.Length > 0 ? rule.App : null;
        var (kept, group) = Rules.Apply([rule], ClipContent.FromText(_try.Text), _try.Text, app);
        _result.Text = !Rules.Fits(rule, _try.Text, app) ? Parts.T("The rule doesn't fit, so it is kept as it is.") : kept is null ? Parts.T("It isn't kept.") : group is not null ? Parts.T("It is kept in {0}.", group) : Parts.T("It becomes: {0}", TextRules.OneLine(kept.Text ?? "", 200));
    }

    /// <summary>Null when it was cancelled.</summary>
    public static CopyRule? Ask(Window owner, Running running, CopyRule rule)
    {
        var window = new RuleWindow(running, rule) { Owner = owner };
        window.ShowDialog();
        return window._saved;
    }

    /// <summary>What a rule does, in one sentence.</summary>
    public static (string Title, string About) Describe(CopyRule rule)
    {
        string when = rule.Find.Length > 0 ? rule.IsPattern ? $"/{rule.Find}/" : $"\u201C{TextRules.OneLine(rule.Find, 60)}\u201D" : Parts.T("Everything");
        if (rule.App.Length > 0)
            when = Parts.T("{0} from {1}", when, EntryLook.AppName(rule.App));
        return (when, rule.Does switch
        {
            RuleDoes.Skip => Parts.T("Isn't kept"),
            RuleDoes.Replace => rule.With.Length == 0 ? Parts.T("Is taken out") : Parts.T("Becomes {0}", TextRules.OneLine(rule.With, 60)),
            RuleDoes.Group => Parts.T("Goes into {0}", rule.With),
            _ => Parts.T(rule.With == Rules.Plain ? "Remove fonts and colors" : Transforms.Find(rule.With)?.Name ?? rule.With)
        });
    }
}
