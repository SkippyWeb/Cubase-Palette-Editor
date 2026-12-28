using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Backup location, and the look of new dividers.</summary>
public sealed class OptionsWindow : Window
{
    private readonly string _default; // the folder next to the opened Defaults.xml; empty when no file is open
    private readonly Button _useDefault = new() { Content = "Use default folder", Margin = new(8, 0, 0, 0) };
    private readonly TextBox _folder = new(), _text = new() { MaxLength = 60 }, _hex = new() { Width = 110 };
    private readonly ColorPicker _picker = new() { Height = 170 };
    private readonly Border _swatch = new() { Width = 76, Height = 22, CornerRadius = new(4), BorderThickness = new(1), BorderBrush = Ui.Res("Line") };
    private readonly TextBlock _sample = new() { Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }, _error = new() { Foreground = Ui.Res("Warn"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 14, 0, 0) };
    private readonly Button _ok = new() { Content = "Save options", IsDefault = true, MinWidth = 120 };
    private uint _color;
    private bool _busy;

    public Options Result { get; private set; }

    public OptionsWindow(Window owner, Options now, string? defaultFolder)
    {
        _default = defaultFolder ?? "";
        Result = now; _color = now.DividerColor;
        Owner = owner; Title = "Options"; Width = 780; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetName(_folder, "Backup folder"); AutomationProperties.SetName(_text, "Divider text"); AutomationProperties.SetName(_hex, "Divider hex color"); AutomationProperties.SetName(_picker, "Color field");

        var s = new StackPanel { Margin = new(24, 20, 24, 20) };
        void Head(string t, double top) => s.Children.Add(new TextBlock { Text = t, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new(0, top, 0, 6) });
        void Note(string t) => s.Children.Add(new TextBlock { Text = t, Foreground = Ui.Res("Dim"), TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new(0, 6, 0, 0) });

        Head("Backup folder", 0);
        var browse = new Button { Content = "Browse…", Margin = new(8, 0, 0, 0) }; DockPanel.SetDock(browse, Dock.Right); DockPanel.SetDock(_useDefault, Dock.Right);
        var row = new DockPanel(); row.Children.Add(_useDefault); row.Children.Add(browse); row.Children.Add(_folder); s.Children.Add(row);
        Note("Every save first puts a copy of the old files here. After a change, existing backups stay where they are.");

        Head("Section dividers", 24);
        s.Children.Add(new TextBlock { Text = "Text", Margin = new(0, 0, 0, 3) }); s.Children.Add(_text);
        s.Children.Add(new TextBlock { Text = "Color", Margin = new(0, 12, 0, 6) }); s.Children.Add(_picker);
        var hexRow = new DockPanel { Margin = new(0, 10, 0, 0) };
        var reset = new Button { Content = "Back to black and dashes" }; DockPanel.SetDock(reset, Dock.Right);
        hexRow.Children.Add(reset);
        hexRow.Children.Add(new TextBlock { Text = "Hex", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) });
        _hex.HorizontalAlignment = HorizontalAlignment.Left; hexRow.Children.Add(_hex); s.Children.Add(hexRow);
        var preview = new DockPanel { Margin = new(0, 14, 0, 0) };
        preview.Children.Add(new TextBlock { Text = "Preview", Width = 70, VerticalAlignment = VerticalAlignment.Center }); preview.Children.Add(_swatch); preview.Children.Add(_sample);
        s.Children.Add(preview);
        Note("Used by Insert divider from now on. Dividers already in your palettes do not change.");

        s.Children.Add(_error);
        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 16, 0, 0) };
        foot.Children.Add(_ok); foot.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, Margin = new(8, 0, 0, 0) });
        s.Children.Add(foot);
        Content = s;

        _folder.Text = now.BackupFolder ?? _default; _text.Text = now.DividerText;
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
        string? e = _text.Text.Trim() == "" ? "Enter a text for the dividers." : Folder == "" && !IsDefault ? "Choose a folder for the backups." : null;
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
        Result = new Options(folder, CubaseXml.Clean(_text.Text.Trim()), _color);
        DialogResult = true;
    }
}