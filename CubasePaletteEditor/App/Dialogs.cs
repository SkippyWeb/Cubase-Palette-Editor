using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Small message window with buttons that say what they do. Result is the index of the chosen button, or -1.</summary>
public sealed class Ask : Window
{
    private int _result = -1;
    private readonly StackPanel _body = new() { Margin = new Thickness(24, 20, 24, 16) };

    private Ask(Window owner, string title, string text, UIElement? extra, string[] buttons, int cancel, int def = 0)
    {
        Paper.Use(this); // messages are light, like Help and About
        Owner = owner; Title = title; Width = 540; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        _body.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        _body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        if (extra != null) _body.Children.Add(extra);
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int n = i;
            var b = new Button { Content = buttons[i], Margin = new Thickness(8, 0, 0, 0), MinWidth = 84, IsDefault = i == def, IsCancel = i == cancel };
            b.Click += (_, _) => { _result = n; DialogResult = n != cancel; };
            row.Children.Add(b);
        }
        _body.Children.Add(row);
        Content = _body;
    }

    /// <summary>The last button is the one that cancels.</summary>
    public static int Show(Window owner, string title, string text, params string[] buttons) => Show(owner, title, text, null, buttons);
    public static int Show(Window owner, string title, string text, UIElement? extra, params string[] buttons)
    {
        var d = new Ask(owner, title, text, extra, buttons, buttons.Length - 1);
        d.ShowDialog();
        return d._result == buttons.Length - 1 ? -1 : d._result;
    }

    /// <summary>A message with OK and one optional extra action. True when the extra action was chosen.</summary>
    public static bool Info(Window owner, string title, string text, string action)
    {
        var d = new Ask(owner, title, text, null, [action, "OK"], 1, 1);
        d.ShowDialog();
        return d._result == 0;
    }

    public static string? Input(Window owner, string title, string text, string value, string ok)
    {
        var box = new TextBox { Text = value, Margin = new Thickness(0, 12, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        var d = new Ask(owner, title, text, box, [ok, "Cancel"], 1);
        d.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        d.ShowDialog();
        return d._result == 0 ? box.Text.Trim() : null;
    }
}

public enum Target { Preset, Library, Replace }

/// <summary>Start a palette from scratch, from a predefined one, or from an existing one.</summary>
public sealed class NewPaletteWindow : Window
{
    private sealed record Source(string Title, string Description, Func<int, List<ColorEntry>> Build, bool Sized, string Group)
    {
        public List<ColorEntry> Sample { get; } = Build(64);
        public Brush Strip => Ui.Strip(Sample, 64);
        public override string ToString() => $"{Title}. {Description}";
    }

    private readonly ListBox _list = new() { MinHeight = 200, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _size = new() { Width = 170 };
    private readonly TextBox _name = new() { Width = 260 };
    private readonly RadioButton _toPreset = new() { Content = "A new color set in Cubase 16 (RAMPresets.xml)" };
    private readonly RadioButton _toLib = new() { Content = "My library (only in this app, to copy colors from)" };
    private readonly RadioButton _toReplace = new() { Content = "Replace the colors of an existing palette:" };
    private readonly ComboBox _which = new() { Width = 330, Margin = new Thickness(28, 4, 0, 0) };
    private readonly CheckBox _keep = new() { Content = "Only recolor: keep names, positions and \"-----\" divider rows", IsChecked = true, Margin = new Thickness(28, 6, 0, 0) };
    private readonly System.Windows.Shapes.Rectangle _preview = new() { Height = 120, RadiusX = 6, RadiusY = 6, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _info = new() { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly Button _ok = new() { Content = "Create palette", IsDefault = true, MinWidth = 130 };
    private readonly IReadOnlyList<Palette> _palettes;
    private string _autoName = "";

    public Target Target => _toReplace.IsChecked == true ? Target.Replace : _toPreset.IsChecked == true ? Target.Preset : Target.Library;
    public Palette? ReplaceWhat => (_which.SelectedItem as ComboBoxItem)?.Tag as Palette;
    public bool KeepNames => _keep.IsChecked == true;
    public string PaletteName => _name.Text.Trim();
    public List<ColorEntry> Colors { get; private set; } = [];

    public NewPaletteWindow(Window owner, IReadOnlyList<Palette> palettes, IReadOnlyList<ColorEntry> factory, bool hasPresets, Palette? current, bool duplicate)
    {
        _palettes = palettes;
        Paper.Use(this);
        Owner = owner; Title = duplicate ? "Duplicate palette" : "New palette"; Width = 900; Height = 720; MinWidth = 820; MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;

        var src = new List<Source> { new("From scratch", "Empty; add your own colors", _ => [], false, "Start") };
        src.AddRange(Predefined.All.Select(p => new Source(p.Name, p.Description, p.Build, !p.Fixed, "Predefined palettes")));
        if (factory.Count > 0) src.Add(new("Cubase factory colors", $"The {factory.Count} default colors stored in your file", _ => factory.Select(c => c.Copy()).ToList(), false, "Predefined palettes"));
        src.AddRange(palettes.Select(p => new Source("Copy of " + p.Name, $"{p.Colors.Count} colors, with names", _ => p.Colors.Select(c => c.Copy()).ToList(), false, "Your palettes")));

        var view = new System.Windows.Data.ListCollectionView(src);
        view.GroupDescriptions!.Add(new System.Windows.Data.PropertyGroupDescription(nameof(Source.Group)));
        _list.ItemsSource = view;
        _list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <StackPanel Margin="0,3"><TextBlock Text="{Binding Title}" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
              <TextBlock Text="{Binding Description}" Opacity="0.72" FontSize="12" TextTrimming="CharacterEllipsis"/>
              <Rectangle Height="12" RadiusX="3" RadiusY="3" Margin="0,4,0,0" Fill="{Binding Strip}"/></StackPanel>
            </DataTemplate>
            """);
        _list.GroupStyle.Add((GroupStyle)System.Windows.Markup.XamlReader.Parse("""
            <GroupStyle xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><GroupStyle.HeaderTemplate><DataTemplate>
            <TextBlock Text="{Binding Name}" Margin="10,12,0,4" FontSize="12" Opacity="0.72"/></DataTemplate></GroupStyle.HeaderTemplate></GroupStyle>
            """));
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        System.Windows.Automation.AutomationProperties.SetName(_list, "Start from");
        System.Windows.Automation.AutomationProperties.SetName(_name, "Palette name");
        System.Windows.Automation.AutomationProperties.SetName(_size, "Number of colors");
        System.Windows.Automation.AutomationProperties.SetName(_which, "Palette to replace");

        foreach (var p in palettes) _which.Items.Add(new ComboBoxItem { Content = p.DisplayName, Tag = p, IsSelected = p.Key == current?.Key });
        if (_which.SelectedIndex < 0) _which.SelectedIndex = 0;
        foreach (int n in new[] { 16, 32, 64, 128 }) _size.Items.Add(new ComboBoxItem { Content = $"{n} colors", Tag = n });
        _size.Items.Add(new ComboBoxItem { Content = "Match existing", Tag = 0 });
        _size.SelectedIndex = 2;

        _toPreset.IsEnabled = hasPresets;
        if (!hasPresets) _toPreset.Content = "A new color set in Cubase 16 (open Defaults.xml from the Cubase 16 folder)";
        _toReplace.IsEnabled = palettes.Count > 0;
        (hasPresets ? _toPreset : _toLib).IsChecked = true;

        var right = new StackPanel { Margin = new Thickness(24, 0, 0, 0) };
        void Head(string t) => right.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 6) });
        right.Children.Add(new TextBlock { Text = "Preview", FontWeight = FontWeights.SemiBold });
        right.Children.Add(_preview); right.Children.Add(_info);
        Head("Size"); right.Children.Add(_size); _size.HorizontalAlignment = HorizontalAlignment.Left;
        Head("Where should it go?");
        foreach (UIElement u in new UIElement[] { _toPreset, _toLib, _toReplace, _which, _keep }) right.Children.Add(u);
        _which.HorizontalAlignment = HorizontalAlignment.Left;
        Head("Name"); right.Children.Add(_name); _name.HorizontalAlignment = HorizontalAlignment.Left;

        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0) };
        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        foot.Children.Add(_ok); foot.Children.Add(cancel);
        var g = new Grid { Margin = new Thickness(20) };
        g.ColumnDefinitions.Add(new() { Width = new GridLength(340) }); g.ColumnDefinitions.Add(new());
        g.RowDefinitions.Add(new()); g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var scroll = new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1); Grid.SetRow(foot, 1); Grid.SetColumnSpan(foot, 2);
        g.Children.Add(_list); g.Children.Add(scroll); g.Children.Add(foot);
        Content = g;

        _list.SelectionChanged += (_, _) => Refresh();
        _size.SelectionChanged += (_, _) => Refresh();
        _which.SelectionChanged += (_, _) => { _toReplace.IsChecked = true; Refresh(); };
        foreach (var r in new[] { _toPreset, _toLib, _toReplace }) r.Checked += (_, _) => Refresh();
        _keep.Click += (_, _) => Refresh();
        _name.TextChanged += (_, _) => Validate();
        _ok.Click += (_, _) => DialogResult = true;
        _list.SelectedItem = duplicate && palettes.ToList().FindIndex(p => p.Key == current?.Key) is >= 0 and var at ? src[src.Count - palettes.Count + at] : src[1];
        _list.ScrollIntoView(_list.SelectedItem);
        Refresh();
    }

    private void Refresh()
    {
        if (_list.SelectedItem is not Source s) return;
        bool replace = Target == Target.Replace;
        _which.Visibility = _keep.Visibility = replace ? Visibility.Visible : Visibility.Collapsed;
        _size.IsEnabled = s.Sized; _name.IsEnabled = !replace;
        int n = (int)((ComboBoxItem)_size.SelectedItem).Tag;
        if (n == 0) n = Math.Max(1, ReplaceWhat?.Colors.Count(c => !(replace && KeepNames && c.IsDivider)) ?? 64);
        Colors = s.Build(n);
        _preview.Fill = Colors.Count == 0 ? Paper.Line : Ui.Strip(Colors, Colors.Count > 40 ? 16 : 8);
        _info.Text = $"{s.Title}: {Colors.Count} colors.";
        if (replace && ReplaceWhat is { } w)
        {
            int have = w.Colors.Count, real = w.Colors.Count(c => !c.IsDivider);
            _info.Text += KeepNames
                ? $" {Math.Min(Colors.Count, real)} of the {real} colors in \"{w.DisplayName}\" get a new color; names and positions stay."
                : $" All {have} colors and names in \"{w.DisplayName}\" are replaced, so tracks that use them can get a different color.";
        }
        string suggestion = s.Title == "From scratch" ? "New palette" : s.Title;
        if (_name.Text == _autoName)
        {
            string free = suggestion;
            for (int i = 2; _palettes.Any(p => p.Name == free); i++) free = $"{suggestion} {i}";
            _name.Text = _autoName = free;
        }
        _ok.Content = replace ? "Replace colors" : "Create palette";
        Validate();
    }

    private void Validate()
    {
        bool taken = Target != Target.Replace && _palettes.Any(p => p.Name == PaletteName && p.IsPreset == (Target == Target.Preset));
        _ok.IsEnabled = Target == Target.Replace ? Colors.Count > 0 : PaletteName.Length > 0 && !taken;
        _name.ToolTip = taken ? "There is already a palette with this name" : null;
    }
}
