using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>The opened files, backup location, the look of new dividers, and the settings for PLE presets. Nothing changes until Save options is clicked.</summary>
public sealed class OptionsWindow : Window
{
    private readonly string _default; // the folder next to the opened Defaults.xml; empty when no file is open
    private readonly Button _useDefault = new() { Content = "Use default folder", Margin = new(8, 0, 0, 0) };
    private readonly TextBox _folder = new(), _text = new() { MaxLength = 60 }, _hex = new() { Width = 110 };
    private readonly ColorPicker _picker = new() { Height = 130 };
    private readonly Border _swatch = new() { Width = 76, Height = 22, CornerRadius = new(4), BorderThickness = new(1), BorderBrush = Paper.Line };
    private readonly TextBlock _sample = new() { Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, _error = new() { Foreground = Paper.Warn, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _ok = new() { Content = "Save options", IsDefault = true, MinWidth = 120 };
    private readonly CheckBox _updates = new() { Content = "Tell me when there is a new version", MinHeight = 0 };
    private readonly KindList _kinds = new(" by default", 4);
    private readonly TextBlock _count = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 8) };
    private readonly List<(Button Button, Func<TrackRule, TrackRule> Change)> _resets = [];
    private readonly List<TrackRule> _before;
    private uint _color;
    private bool _busy;

    public Options Result { get; private set; }
    /// <summary>The settings of all colors, with the resets applied.</summary>
    public List<TrackRule> Rules { get; private set; }
    public bool RulesChanged => !Rules.SequenceEqual(_before);

    public OptionsWindow(Window owner, Options now, string? defaultFolder, IEnumerable<TrackRule> rules, string? defaultsPath, string? presetsPath)
    {
        _default = defaultFolder ?? "";
        Result = now; _color = now.DividerColor; _before = rules.ToList(); Rules = _before;
        Paper.Use(this);
        Background = Paper.Side;
        Owner = owner; Title = "Options"; Width = 1080; SizeToContent = SizeToContent.Height; MaxHeight = SystemParameters.WorkArea.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetName(_folder, "Backup folder"); AutomationProperties.SetName(_text, "Divider text"); AutomationProperties.SetName(_hex, "Divider hex color"); AutomationProperties.SetName(_picker, "Color field");

        static TextBlock Note(string t) => new() { Text = t, Foreground = Paper.Dim, TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new(0, 8, 0, 0) };
        static TextBlock Sub(string t, double top) => new() { Text = t, FontWeight = FontWeights.SemiBold, Margin = new(0, top, 0, 6) };
        static Border Card(string title, StackPanel body)
        {
            var all = new StackPanel();
            all.Children.Add(new Border { Background = Paper.Line, CornerRadius = new(7, 7, 0, 0), Padding = new(16, 8, 16, 9), Child = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold } });
            body.Margin = new(16, 14, 16, 16); all.Children.Add(body);
            return new Border { Background = Paper.Back, BorderBrush = Paper.Line, BorderThickness = new(1), CornerRadius = new(8), Child = all };
        }

        var files = new StackPanel();
        string? home = Path.GetDirectoryName(defaultsPath);
        var openHome = new Button { Content = "Open folder", Margin = new(8, 0, 0, 0), IsEnabled = home != null }; DockPanel.SetDock(openHome, Dock.Right);
        openHome.Click += (_, _) => OpenFolder(home!);
        var location = new TextBox { Text = home ?? "No file open", IsReadOnly = true, Background = Paper.Side, ToolTip = home };
        AutomationProperties.SetName(location, "Location of the Cubase files"); AutomationProperties.SetName(openHome, "Open the folder with the Cubase files");
        var fileRow = new DockPanel(); fileRow.Children.Add(openHome); fileRow.Children.Add(location); files.Children.Add(fileRow);
        files.Children.Add(Note(home == null ? "Click Open in the main window to open your Cubase palettes." : "Open now: " + Path.GetFileName(defaultsPath) + (presetsPath == null ? "" : " and " + Path.GetRelativePath(home, presetsPath)) + ". To open another Cubase version, click Open in the main window."));

        var backup = new StackPanel();
        var browse = new Button { Content = "Browse…", Margin = new(8, 0, 0, 0) }; DockPanel.SetDock(browse, Dock.Right); DockPanel.SetDock(_useDefault, Dock.Right);
        var row = new DockPanel(); row.Children.Add(_useDefault); row.Children.Add(browse); row.Children.Add(_folder); backup.Children.Add(row);
        backup.Children.Add(Note($"Every change to Cubase first puts a copy of the old files here: palettes in the subfolder {Workspace.PaletteBackups}, macros and key commands in the subfolder {Workspace.KeyBackups}, and presets that you clean up in the subfolder {Workspace.PleBackups}. Existing backups stay where they are."));

        var div = new StackPanel();
        div.Children.Add(new TextBlock { Text = "Text", Margin = new(0, 0, 0, 3) }); div.Children.Add(_text);
        div.Children.Add(new TextBlock { Text = "Color", Margin = new(0, 12, 0, 6) }); div.Children.Add(_picker);
        var hexRow = new DockPanel { Margin = new(0, 10, 0, 0) };
        var reset = new Button { Content = "Back to black and dashes" }; DockPanel.SetDock(reset, Dock.Right);
        hexRow.Children.Add(reset);
        hexRow.Children.Add(new TextBlock { Text = "Hex", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) });
        _hex.HorizontalAlignment = HorizontalAlignment.Left; hexRow.Children.Add(_hex); div.Children.Add(hexRow);
        var preview = new DockPanel { Margin = new(0, 14, 0, 0) };
        preview.Children.Add(new TextBlock { Text = "Preview", Width = 70, VerticalAlignment = VerticalAlignment.Center }); preview.Children.Add(_swatch); preview.Children.Add(_sample);
        div.Children.Add(preview);
        div.Children.Add(Note("Used by Insert divider from now on. Dividers already in your palettes do not change."));

        var ple = new StackPanel();
        ple.Children.Add(Sub("Track types ticked at first", 0)); ple.Children.Add(_kinds);
        ple.Children.Add(Note("For colors that have no preset settings yet."));
        ple.Children.Add(new Border { Height = 1, Background = Paper.Line, Margin = new(0, 14, 0, 0) });
        ple.Children.Add(Sub("Reset all colors, in all palettes", 14));
        ple.Children.Add(_count);
        void Reset(string text, string tip, Func<TrackRule, TrackRule> change)
        {
            var b = new Button { Content = text, ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 6) };
            ToolTipService.SetShowOnDisabled(b, true);
            b.Click += (_, _) => { Rules = Rules.Select(change).ToList(); Refresh(); };
            _resets.Add((b, change)); ple.Children.Add(b);
        }
        Reset("Turn off all PLE presets", "Unticks \"Create a PLE preset for this color\" for every color. Keywords and track types are kept.", r => r with { Enabled = false });
        Reset("Take all presets out of the macro", "Unticks \"Include this preset in the macro\" for every color", r => r with { InMacro = false });
        Reset("Put all presets in the macro", "Ticks \"Include this preset in the macro\" for every color that creates a PLE preset", r => r.Enabled ? r with { InMacro = true } : r);
        Reset("Use the track types ticked above for all colors", "Replaces \"Apply to these tracks\" of every color", r => _kinds.Value == Kinds.None ? r : r with { Apply = _kinds.Value });
        ple.Children.Add(Note("Your choice counts after you click Save options. To change the presets and the macro in Cubase as well, then click PLE and create them again."));

        var news = new StackPanel();
        news.Children.Add(_updates);
        news.Children.Add(Note("Once a day, CPE asks GitHub for the latest version number. No data about your palettes or Cubase is sent."));

        var grid = new Grid { Margin = new(20, 18, 20, 0) };
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new(14) }); grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        for (int i = 0; i < 4; i++) { grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new() { Height = new(i < 3 ? 14 : 0) }); }
        void Put(Border card, int r, int c, int span, int rows = 1) { Grid.SetRow(card, r); Grid.SetRowSpan(card, rows); Grid.SetColumn(card, c); Grid.SetColumnSpan(card, span); grid.Children.Add(card); }
        Put(Card("Cubase files", files), 0, 0, 3); Put(Card("Backups", backup), 2, 0, 3);
        Put(Card("Section dividers", div), 4, 0, 1); Put(Card("New versions", news), 6, 0, 1); Put(Card("PLE presets", ple), 4, 2, 1, 3);

        var foot = new DockPanel { Margin = new(20, 14, 20, 18) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new(8, 0, 0, 0) };
        DockPanel.SetDock(cancel, Dock.Right); DockPanel.SetDock(_ok, Dock.Right);
        foot.Children.Add(cancel); foot.Children.Add(_ok); foot.Children.Add(_error);
        var s = new DockPanel(); DockPanel.SetDock(foot, Dock.Bottom);
        s.Children.Add(foot); s.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = s;

        _folder.Text = now.BackupFolder ?? _default; _text.Text = now.DividerText; _kinds.Value = now.TrackKinds; _updates.IsChecked = now.CheckUpdates;
        _kinds.Changed += Refresh;
        _folder.TextChanged += (_, _) => Refresh();
        _useDefault.Click += (_, _) => _folder.Text = _default;
        browse.Click += (_, _) => Browse();
        _text.TextChanged += (_, _) => Refresh();
        _picker.Picked += () => Set(ColorMath.FromHsv(_picker.Value), false, true);
        _hex.TextChanged += (_, _) => { if (!_busy && _hex.Text.Trim().TrimStart('#').Length == 6 && ColorMath.TryParseHex(_hex.Text, out var c)) Set(c, true, false); };
        _hex.LostKeyboardFocus += (_, _) => Set(_color, false, true); // drops half-typed input
        reset.Click += (_, _) => { _text.Text = ColorEntry.DefaultDividerText; Set(ColorEntry.DefaultDividerColor, true, true); };
        _ok.Click += (_, _) => Accept();
        Set(_color, true, true);
    }

    private void OpenFolder(string path)
    {
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        else { _error.Text = "This folder cannot be found."; _error.Visibility = Visibility.Visible; }
    }

    private void Browse()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder for the backups" };
        if (Directory.Exists(_folder.Text)) d.InitialDirectory = _folder.Text;
        if (d.ShowDialog(this) == true) _folder.Text = d.FolderName;
    }

    private void Set(uint c, bool picker, bool hex)
    {
        _color = c;
        if (picker) _picker.Show(ColorMath.ToHsv(c));
        if (hex) { _busy = true; _hex.Text = ColorMath.Hex(c); _busy = false; }
        Refresh();
    }

    private string Folder => _folder.Text.Trim().Trim('"').TrimEnd('\\');
    private bool IsDefault => string.Equals(Folder, _default, StringComparison.OrdinalIgnoreCase);

    private void Refresh()
    {
        _useDefault.Visibility = IsDefault ? Visibility.Collapsed : Visibility.Visible;
        _folder.ToolTip = Folder == "" ? null : Folder;
        _swatch.Background = Ui.Brush(_color); _sample.Text = _text.Text.Trim();
        string? e = _text.Text.Trim() == "" ? "Enter a text for the dividers." : Folder == "" && !IsDefault ? "Choose a folder for the backups." : _kinds.Value == Kinds.None ? "Choose at least one track type." : null;
        int on = Rules.Count(r => r.Enabled), used = Rules.Count(r => r.Enabled && r.InMacro);
        _count.Text = (on == 1 ? "1 color creates a PLE preset" : $"{on} colors create a PLE preset") + $"; {used} in the macro." + (RulesChanged ? " Not saved yet." : "");
        _count.Foreground = RulesChanged ? Paper.Warn : Paper.Ink;
        foreach (var (b, change) in _resets) b.IsEnabled = Rules.Any(r => change(r) != r);
        _error.Text = e ?? ""; _error.Visibility = e == null ? Visibility.Collapsed : Visibility.Visible;
        _ok.IsEnabled = e == null;
    }

    private void Accept()
    {
        string? folder = IsDefault ? null : _folder.Text.Trim().Trim('"'); // null keeps following whichever Cubase version is open
        if (folder != null)
        {
            // Better to find out now than at the next save.
            try
            {
                if (!Path.IsPathFullyQualified(folder)) throw new IOException("Enter a full path, for example D:\\Backups.");
                Directory.CreateDirectory(folder);
                string probe = Path.Combine(folder, $"cpe-{Guid.NewGuid():N}.tmp");
                File.WriteAllText(probe, ""); File.Delete(probe);
            }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _error.Text = $"This folder cannot be used. {x.Message}"; _error.Visibility = Visibility.Visible;
                return;
            }
        }
        Result = new Options(folder, CubaseXml.Clean(_text.Text.Trim()), _color, _kinds.Value, _updates.IsChecked == true);
        DialogResult = true;
    }
}