using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Add a number of colors at once: identical, shades of one color, or a gradient between two.</summary>
public sealed class SeriesWindow : Window
{
    private readonly TextBox _count = new() { Text = "8", Width = 80 }, _name = new() { Text = "Color", Width = 230 }, _hex = new() { Width = 110 };
    private readonly RadioButton _same = new() { Content = "Identical: all the same color" }, _shades = new() { Content = "Slightly different: shades from dark to light", IsChecked = true }, _grad = new() { Content = "Gradient from one color to another" };
    private readonly Slider _spread = new() { Minimum = 0, Maximum = 1, Value = 0.4, Width = 200, SmallChange = 0.05, LargeChange = 0.2 };
    private readonly CheckBox _number = new() { Content = "Number the names (Color 1, Color 2, …)", IsChecked = true };
    private readonly RadioButton _end = new() { Content = "At the end (nothing shifts)", IsChecked = true, GroupName = "where" }, _above = new() { GroupName = "where" };
    private readonly RadioButton _pickFrom = new() { GroupName = "pick", Content = "Color", IsChecked = true }, _pickTo = new() { GroupName = "pick", Content = "End color" };
    private readonly Border _swFrom = new() { Width = 34, Height = 20, CornerRadius = new(4), Margin = new(8, 0, 20, 0) }, _swTo = new() { Width = 34, Height = 20, CornerRadius = new(4), Margin = new(8, 0, 0, 0) };
    private readonly StackPanel _toRow = new() { Orientation = Orientation.Horizontal }, _spreadRow = new() { Orientation = Orientation.Horizontal, Margin = new(28, 2, 0, 0) };
    private readonly ColorPicker _picker = new() { Height = 200 };
    private readonly System.Windows.Shapes.Rectangle _preview = new() { Height = 44, RadiusX = 5, RadiusY = 5 };
    private readonly TextBlock _info = new() { Margin = new(0, 6, 0, 0) };
    private readonly Button _ok = new() { Content = "Add colors", IsDefault = true, MinWidth = 120 };
    private uint _from, _to;
    private bool _busy;

    public bool Above => _above.IsChecked == true;
    private int N => int.TryParse(_count.Text, out int n) && n is >= 1 and <= 256 ? n : 0;

    public SeriesWindow(Window owner, uint color, Row? selected)
    {
        Paper.Use(this);
        Owner = owner; Title = "Add several colors"; Width = 800; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        _from = color | 0xFF000000;
        var h = ColorMath.ToHsv(_from);
        _to = ColorMath.FromHsv(new((h.H + 60) % 360, h.S, Math.Max(h.V, 0.6)));
        _above.Content = selected == null ? "Above the selected color (nothing selected)" : $"Above \"{selected.Name}\" (position {selected.Number})";
        _above.IsEnabled = selected != null;
        AutomationProperties.SetName(_count, "Number of colors"); AutomationProperties.SetName(_name, "Name"); AutomationProperties.SetName(_hex, "Hex color");
        AutomationProperties.SetName(_spread, "Difference"); AutomationProperties.SetName(_picker, "Color field");

        var left = new StackPanel();
        void Head(Panel to, string t, double top = 18) => to.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Margin = new(0, top, 0, 6) });
        Head(left, "How many? (1 to 256)", 0); left.Children.Add(_count);
        Head(left, "What kind?"); left.Children.Add(_same); left.Children.Add(_shades);
        _spreadRow.Children.Add(new TextBlock { Text = "Difference", Margin = new(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }); _spreadRow.Children.Add(_spread);
        left.Children.Add(_spreadRow); left.Children.Add(_grad);
        Head(left, "Name"); left.Children.Add(_name); left.Children.Add(_number);
        Head(left, "Where?"); left.Children.Add(_end); left.Children.Add(_above);
        foreach (var c in new FrameworkElement[] { _count, _name }) c.HorizontalAlignment = HorizontalAlignment.Left;

        var right = new StackPanel();
        var pick = new WrapPanel { Margin = new(0, 0, 0, 10) };
        pick.Children.Add(_pickFrom); pick.Children.Add(_swFrom);
        _toRow.Children.Add(_pickTo); _toRow.Children.Add(_swTo); pick.Children.Add(_toRow);
        _swFrom.VerticalAlignment = _swTo.VerticalAlignment = VerticalAlignment.Center;
        _pickFrom.MinWidth = _pickTo.MinWidth = 0;
        right.Children.Add(pick); right.Children.Add(_picker);
        var hexRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 10, 0, 0) };
        hexRow.Children.Add(new TextBlock { Text = "Hex", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) }); hexRow.Children.Add(_hex);
        right.Children.Add(hexRow);
        Head(right, "Preview"); right.Children.Add(_preview); right.Children.Add(_info);

        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        foot.Children.Add(_ok); foot.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new(8, 0, 0, 0) });
        var g = new Grid { Margin = new(24) };
        g.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new() { Width = new GridLength(340) });
        g.RowDefinitions.Add(new()); g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        Grid.SetColumn(right, 1); Grid.SetRow(foot, 1); Grid.SetColumnSpan(foot, 2);
        g.Children.Add(left); g.Children.Add(right); g.Children.Add(foot);
        Content = g;

        _picker.Picked += () => Set(ColorMath.FromHsv(_picker.Value), false);
        _hex.TextChanged += (_, _) => { if (!_busy && _hex.Text.Trim().TrimStart('#').Length == 6 && ColorMath.TryParseHex(_hex.Text, out var c)) Set(c, true); };
        _count.TextChanged += (_, _) => Refresh(); _name.TextChanged += (_, _) => Refresh(); _spread.ValueChanged += (_, _) => Refresh();
        foreach (var r in new[] { _same, _shades, _grad }) r.Checked += (_, _) => { if (_grad.IsChecked != true) _pickFrom.IsChecked = true; Refresh(); };
        foreach (var r in new[] { _pickFrom, _pickTo }) r.Checked += (_, _) => ShowColor();
        _ok.Click += (_, _) => DialogResult = true;
        Loaded += (_, _) => { _count.Focus(); _count.SelectAll(); };
        ShowColor(); Refresh();
    }

    private void Set(uint c, bool movePicker)
    {
        if (_pickTo.IsChecked == true) _to = c; else _from = c;
        if (movePicker) _picker.Show(ColorMath.ToHsv(c));
        else { _busy = true; _hex.Text = ColorMath.Hex(c); _busy = false; }
        Refresh();
    }

    private void ShowColor()
    {
        uint c = _pickTo.IsChecked == true ? _to : _from;
        _picker.Show(ColorMath.ToHsv(c));
        _busy = true; _hex.Text = ColorMath.Hex(c); _busy = false;
    }

    public List<ColorEntry> Build()
    {
        var colors = _same.IsChecked == true ? Enumerable.Repeat(_from, N).ToList() : _grad.IsChecked == true ? Ops.Gradient(_from, _to, N) : Ops.Shades(_from, N, _spread.Value);
        string name = _name.Text.Trim() is { Length: > 0 } t ? CubaseXml.Clean(t) : "Color";
        return colors.Select((c, i) => ColorEntry.New(c, _number.IsChecked == true ? $"{name} {i + 1}" : name)).ToList();
    }

    private void Refresh()
    {
        _spreadRow.Visibility = _shades.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        _toRow.Visibility = _grad.IsChecked == true ? Visibility.Visible : Visibility.Hidden;
        _pickFrom.Content = _grad.IsChecked == true ? "Start color" : "Color";
        _swFrom.Background = Ui.Brush(_from); _swTo.Background = Ui.Brush(_to);
        _ok.IsEnabled = N > 0;
        if (N == 0) { _preview.Fill = Paper.Line; _info.Text = "Enter a whole number from 1 to 256."; return; }
        var l = Build();
        _preview.Fill = Ui.Strip(l);
        _info.Text = l.Count == 1 ? l[0].Name : $"{l[0].Name}  to  {l[^1].Name}";
    }
}

/// <summary>Copy or move the selected or filtered colors to a new palette.</summary>
public sealed class ToPaletteWindow : Window
{
    private readonly RadioButton _copy = new() { Content = "Copy: they also stay where they are", IsChecked = true, GroupName = "how" }, _move = new() { Content = "Move: they are removed from the current palette", GroupName = "how" };
    private readonly RadioButton _cubase = new() { Content = "Cubase 16 color set", GroupName = "where" }, _lib = new() { Content = "My library (only in this app)", GroupName = "where" };
    private readonly TextBox _name = new();

    public bool Move => _move.IsChecked == true;
    public bool ToCubase => _cubase.IsChecked == true;
    public string PaletteName => _name.Text.Trim();

    public ToPaletteWindow(Window owner, IReadOnlyList<Palette> palettes, IReadOnlyList<ColorEntry> colors, string what, bool hasPresets)
    {
        Paper.Use(this);
        Owner = owner; Title = "To new palette"; Width = 500; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var s = new StackPanel { Margin = new(24, 20, 24, 20) };
        void Head(string t) => s.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.SemiBold, Margin = new(0, 16, 0, 6) });
        s.Children.Add(new TextBlock { Text = $"{colors.Count} {what} {(colors.Count == 1 ? "color" : "colors")}", FontSize = 18, FontWeight = FontWeights.SemiBold });
        s.Children.Add(new System.Windows.Shapes.Rectangle { Height = 20, RadiusX = 4, RadiusY = 4, Margin = new(0, 10, 0, 0), Fill = Ui.Strip(colors) });
        Head("Copy or move?"); s.Children.Add(_copy); s.Children.Add(_move);
        Head("Name of the new palette"); s.Children.Add(_name);
        AutomationProperties.SetName(_name, "Palette name");
        var note = new TextBlock { Foreground = Paper.Warn, Margin = new(0, 4, 0, 0) }; s.Children.Add(note);
        Head("Where should it go?"); s.Children.Add(_cubase); s.Children.Add(_lib);
        _cubase.IsEnabled = hasPresets; (hasPresets ? _cubase : _lib).IsChecked = true;
        var ok = new Button { Content = "Create palette", IsDefault = true, MinWidth = 130 };
        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        foot.Children.Add(ok); foot.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new(8, 0, 0, 0) });
        s.Children.Add(foot);
        Content = s;
        void Check()
        {
            bool taken = palettes.Any(p => p.Name == PaletteName && p.IsPreset == ToCubase);
            note.Text = taken ? "There is already a palette with this name." : "";
            ok.IsEnabled = PaletteName.Length > 0 && !taken;
        }
        _name.TextChanged += (_, _) => Check(); _cubase.Checked += (_, _) => Check(); _lib.Checked += (_, _) => Check();
        string free = "New palette";
        for (int i = 2; palettes.Any(p => p.Name == free); i++) free = $"New palette {i}";
        _name.Text = free;
        ok.Click += (_, _) => DialogResult = true;
        Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
    }
}
