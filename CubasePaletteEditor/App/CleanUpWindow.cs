using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Shows which presets are used by a macro, and removes the ones the user ticks. Only presets that nothing uses can be ticked.</summary>
public sealed class CleanUpWindow : Window
{
    private readonly Workspace _ws;
    private readonly string _folder;
    private readonly IReadOnlySet<string> _separate;
    private readonly StackPanel _rows = new();
    private readonly List<(CheckBox Box, PlePresets.Set Set)> _free = [];
    private readonly TextBlock _count = new() { Foreground = Paper.Dim, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Button _remove = new() { Content = "Remove ticked presets", MinWidth = 150 };

    /// <summary>Separate: presets that the user makes on purpose without a macro.</summary>
    public CleanUpWindow(Window owner, Workspace ws, string folder, IReadOnlySet<string> separate)
    {
        Paper.Use(this);
        _ws = ws; _folder = folder; _separate = separate;
        Owner = owner; Title = "Clean up presets"; Width = 860; Height = 600; MinWidth = 720; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;

        var top = new StackPanel { Margin = new(0, 0, 0, 12) };
        top.Children.Add(new TextBlock { Text = "Which presets are still used?", FontSize = 18, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = "The presets of one macro have the same code at the end of their name. Tick the ones you want to remove. Presets that a macro or a key command uses cannot be removed here. This list looks at all Cubase versions on this computer, and shows only presets made by this app.", Foreground = Paper.Dim, TextWrapping = TextWrapping.Wrap, LineHeight = 19, Margin = new(0, 6, 0, 0) });

        var close = new Button { Content = "Close", IsCancel = true, MinWidth = 90, Margin = new(8, 0, 0, 0) };
        var foot = new DockPanel { Margin = new(0, 16, 0, 0) };
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(_remove, Dock.Right);
        foot.Children.Add(close); foot.Children.Add(_remove); foot.Children.Add(_count);
        var all = new DockPanel { Margin = new(24, 20, 24, 20) };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        all.Children.Add(top); all.Children.Add(foot);
        all.Children.Add(new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = all;
        _remove.Click += (_, _) => Remove();
        Fill();
    }

    private List<PlePresets.Set> Read()
    {
        var uses = _ws.ReadAllUses();
        if (uses.Unreadable.Count > 0) throw new IOException($"The macros in this file could not be read, so it is not certain which presets are used:\n{string.Join("\n", uses.Unreadable)}\n\nNothing was changed.");
        return _ws.PresetSets(_folder, uses);
    }

    private void Fill()
    {
        var sets = Read();
        _rows.Children.Clear(); _free.Clear();
        foreach (var s in sets)
        {
            if (s.Code != null || s.UsedBy.Count > 0) { _rows.Children.Add(SetRow(s)); continue; }
            foreach (bool own in new[] { false, true })
                if (s.Presets.Where(p => _separate.Contains(p) == own).ToList() is { Count: > 0 } part) _rows.Children.Add(SetRow(s with { Presets = part }, own));
        }
        if (sets.Count == 0) _rows.Children.Add(new TextBlock { Text = "There are no presets made by this app.", Foreground = Paper.Dim, Margin = new(0, 20, 0, 0) });
        Check();
    }

    private Border SetRow(PlePresets.Set s, bool separate = false)
    {
        var g = new Grid();
        foreach (var w in new GridLength[] { new(34), new(130), new(1, GridUnitType.Star) }) g.ColumnDefinitions.Add(new() { Width = w });
        void Put(int column, UIElement u) { Grid.SetColumn(u, column); g.Children.Add(u); }
        string code = s.Code ?? "No code", number = $"{s.Presets.Count} preset{(s.Presets.Count == 1 ? "" : "s")}";
        bool used = s.UsedBy.Count > 0;
        if (!used)
        {
            var box = new CheckBox { MinWidth = 0, VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(box, $"Remove {(separate ? "separate" : code)}, {number}");
            box.Checked += (_, _) => Check(); box.Unchecked += (_, _) => Check();
            Put(0, box); _free.Add((box, s));
        }
        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = code, FontWeight = FontWeights.SemiBold });
        left.Children.Add(new TextBlock { Text = number, Foreground = Paper.Dim, Margin = new(0, 4, 0, 0) });
        var right = new StackPanel();
        right.Children.Add(new TextBlock { Text = used ? "Used by: " + string.Join(", ", s.UsedBy) : separate ? "Separate presets: you chose to make these without a macro" : "Not used by a macro", Foreground = used || separate ? Paper.Ink : Paper.Warn, TextWrapping = TextWrapping.Wrap });
        right.Children.Add(new TextBlock { Text = string.Join(", ", s.Presets.Select(n => Short(n).Replace(' ', '\u00A0'))), Foreground = Paper.Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0) });
        Put(1, left); Put(2, right);
        return new Border { Child = g, BorderBrush = Paper.Line, BorderThickness = new(0, 1, 0, 0), Padding = new(0, 10, 0, 10), Margin = new(0, 0, 12, 0) };

        string Short(string n) => s.Code == null ? n : n[..^(s.Code.Length + 3)];
    }

    private List<string> Ticked() => _free.Where(f => f.Box.IsChecked == true).SelectMany(f => f.Set.Presets).ToList();

    private void Check()
    {
        int n = Ticked().Count, free = _free.Sum(f => f.Set.Presets.Count);
        _count.Text = free == 0 ? "All presets are in use." : $"{n} of {free} unused preset{(free == 1 ? "" : "s")} ticked";
        if (_rows.Children.Count == 1 && _rows.Children[0] is TextBlock) _count.Text = "";
        _remove.IsEnabled = n > 0;
    }

    private void Remove()
    {
        var names = Ticked();
        string what = $"{names.Count} preset{(names.Count == 1 ? "" : "s")}";
        if (Ask.Show(this, $"Remove {what}?", "They disappear from the Project Logical Editor in all Cubase versions. A copy goes to the backup folder first, so you can put them back.", $"Remove {what}", "Cancel") < 0) return;
        try
        {
            // Look again: a macro may have been added since the list was made.
            var free = Read().Where(s => s.UsedBy.Count == 0).SelectMany(s => s.Presets).ToHashSet();
            if (!names.All(free.Contains)) { Fill(); Ask.Show(this, "The presets have changed", "Nothing was removed. The list now shows the current presets, so tick them again.", "OK", "Close"); return; }
            string dir = _ws.RemovePresets(_folder, names);
            Fill();
            if (Ask.Info(this, $"{char.ToUpper(what[0])}{what[1..]} removed", $"A backup is in:\n{dir}\n\nTo put presets back, copy them from there to:\n{_folder}", "Open backup folder"))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException) { Ask.Show(this, "The presets could not be removed", x.Message, "OK", "Close"); }
    }
}
