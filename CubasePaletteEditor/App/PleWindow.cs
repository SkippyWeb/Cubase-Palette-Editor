using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>All colors that get a Project Logical Editor preset, with their keywords, the name of the macro, and the button that makes them.</summary>
public sealed class PleWindow : Window
{
    public static readonly string PresetRoot = Path.Combine(Ui.Documents, "Steinberg", "Cubase", "User Presets", "Project Logical Editor");
    public static readonly string Folder = Path.Combine(PresetRoot, "CPE");
    private static readonly GridLength[] Widths = [new(34), new(40), new(180), new(1, GridUnitType.Star), new(80)];

    private readonly RuleBook _book;
    private readonly Workspace _ws;
    private readonly Func<(string Name, bool Sure)?> _running;
    private readonly IReadOnlySet<string> _known;
    private readonly List<string> _order;
    private readonly HashSet<string> _macros = []; // the names of the macros that Cubase has now
    private readonly List<(string Color, TextBlock Note)> _notes = [];
    private readonly TextBox _macro = new() { Width = 300, MaxLength = 80 }, _try = new() { Width = 300 };
    private readonly TextBlock _macroInfo = new() { Foreground = Paper.Dim, Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _tried = new() { Margin = new(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { Foreground = Paper.Dim, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _make = new() { IsDefault = true, MinWidth = 130 };

    /// <summary>Colors: every named color in the open palettes, in the order in which to show them.</summary>
    public PleWindow(Window owner, RuleBook book, IReadOnlyList<ColorEntry> colors, Workspace ws, Func<(string Name, bool Sure)?> running)
    {
        Paper.Use(this);
        _book = book; _ws = ws; _running = running; _known = colors.Select(c => c.Name).ToHashSet();
        Owner = owner; Title = "PLE presets"; Width = 980; Height = 700; MinWidth = 920; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;

        var top = new StackPanel { Margin = new(0, 0, 0, 8) };
        top.Children.Add(new TextBlock { Text = "Presets for the Project Logical Editor", FontSize = 18, FontWeight = FontWeights.SemiBold });
        top.Children.Add(new TextBlock { Text = "Each preset gives its color to the tracks that have one of the keywords in their name. The macro runs the presets one after the other.", Foreground = Paper.Dim, TextWrapping = TextWrapping.Wrap, LineHeight = 19, Margin = new(0, 6, 0, 0) });

        var rows = new StackPanel();
        var on = book.All.Where(r => r.Enabled).ToDictionary(r => r.Color);
        _order = colors.Select(c => c.Name).Distinct().Where(on.ContainsKey).Concat(on.Keys.Where(k => !_known.Contains(k)).Order()).ToList();
        if (_order.Count == 0)
            rows.Children.Add(new TextBlock { Text = "No color has a preset yet.\n\nClose this window, select a color, and turn on \"Create a PLE preset\" on the right. Then enter the keywords for the track names.", Foreground = Paper.Dim, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new(4, 30, 4, 0) });
        else
        {
            var head = Line();
            Put(head, 2, new TextBlock { Text = "Color", Foreground = Paper.Dim }); Put(head, 3, new TextBlock { Text = "Track name contains, and track types", Foreground = Paper.Dim }); Put(head, 4, new TextBlock { Text = "In macro", Foreground = Paper.Dim });
            top.Children.Add(head); head.Margin = new(0, 16, 16, 0);
            foreach (var c in _order) rows.Children.Add(RuleRow(c, colors.FirstOrDefault(x => x.Name == c)));
        }

        DockPanel Row(string label, TextBox box, TextBlock info, double gap)
        {
            var d = new DockPanel { Margin = new(0, gap, 0, 0) };
            AutomationProperties.SetName(box, label);
            d.Children.Add(new TextBlock { Text = label, Width = 120, VerticalAlignment = VerticalAlignment.Center }); d.Children.Add(box); d.Children.Add(info);
            return d;
        }
        _macro.Text = book.MacroName;
        ReadMacroNames();
        var bottom = new StackPanel();
        bottom.Children.Add(Row("Macro name", _macro, _macroInfo, 12)); bottom.Children.Add(Row("Try a track name", _try, _tried, 8));
        var foot = new DockPanel { Margin = new(0, 16, 0, 0) };
        var close = new Button { Content = "Close", IsCancel = true, MinWidth = 90, Margin = new(8, 0, 0, 0) };
        DockPanel.SetDock(close, Dock.Right); DockPanel.SetDock(_make, Dock.Right);
        foot.Children.Add(close); foot.Children.Add(_make); foot.Children.Add(_count);
        bottom.Children.Add(foot);

        var all = new DockPanel { Margin = new(24, 20, 24, 20) };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
        all.Children.Add(top); all.Children.Add(bottom);
        all.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Visible });
        Content = all;

        _macro.TextChanged += (_, _) => { _book.MacroName = CubaseXml.Clean(_macro.Text).Trim(); Check(); };
        _try.TextChanged += (_, _) => Check();
        _make.Click += (_, _) => Make();
        Check();
    }

    private void ReadMacroNames()
    {
        try { _macros.Clear(); _macros.UnionWith(_ws.ReadMacros().Select(m => m.Name)); }
        catch (Exception x) when (Expected(x)) { } // Make tells what is wrong
    }

    private static Grid Line()
    {
        var g = new Grid();
        foreach (var w in Widths) g.ColumnDefinitions.Add(new() { Width = w });
        for (int i = 0; i < 4; i++) g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        return g;
    }
    private static void Put(Grid g, int column, UIElement u, int row = 0) { Grid.SetColumn(u, column); Grid.SetRow(u, row); g.Children.Add(u); }

    private Border RuleRow(string color, ColorEntry? look)
    {
        var g = Line();
        var r = _book.Get(color);
        var on = new CheckBox { IsChecked = r.Enabled, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        var words = new TextBox { Text = r.Keywords, Margin = new(0, 0, 10, 0) };
        var kinds = new KindList(", " + color, 5) { Value = r.Apply, Margin = new(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        var kindsText = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        var kindsBtn = new Button { Content = kindsText, Margin = new(0, 6, 10, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = "Click to choose the track types" };
        void ShowKinds() { string t = (kinds.Visibility == Visibility.Visible ? "▴  " : "▾  ") + (r.Apply == Kinds.None ? "No track type" : KindList.Text(r.Apply)); kindsText.Text = t; AutomationProperties.SetName(kindsBtn, "Track types for " + color); }
        kindsBtn.Click += (_, _) => { kinds.Visibility = kinds.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; ShowKinds(); };
        var macro = new CheckBox { IsChecked = r.InMacro, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 0, 0) };
        AutomationProperties.SetName(on, "Preset for " + color); AutomationProperties.SetName(words, "Keywords for " + color); AutomationProperties.SetName(macro, "In macro, " + color);
        Put(g, 0, on);
        Put(g, 1, new Border { Width = 26, Height = 22, CornerRadius = new(4), BorderThickness = new(1), BorderBrush = Paper.Line, Background = look == null ? null : Ui.Brush(look.Argb), HorizontalAlignment = HorizontalAlignment.Left });
        Put(g, 2, new TextBlock { Text = color, ToolTip = color, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(0, 0, 10, 0) });
        Put(g, 3, words); Put(g, 4, macro); Put(g, 3, kindsBtn, 1); Grid.SetColumnSpan(kinds, 2); Put(g, 3, kinds, 2);
        var note = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        Grid.SetColumnSpan(note, 2); Put(g, 3, note, 3);
        _notes.Add((color, note));

        void Store() { r = new TrackRule(color, on.IsChecked == true, words.Text, kinds.Value, macro.IsChecked == true); _book.Set(r); ShowKinds(); Check(); }
        foreach (var b in new[] { on, macro }) { b.Checked += (_, _) => Store(); b.Unchecked += (_, _) => Store(); }
        words.TextChanged += (_, _) => Store(); kinds.Changed += Store;
        ShowKinds();
        return new Border { Child = g, BorderBrush = Paper.Line, BorderThickness = new(0, 1, 0, 0), Padding = new(0, 10, 0, 10), Margin = new(0, 0, 16, 0) };
    }

    private List<TrackRule> Ready() => _order.Select(_book.Get).Where(r => r.IsReady && _known.Contains(r.Color)).ToList();
    private static List<TrackRule> InMacro(IEnumerable<TrackRule> ready) => PlePresets.MacroOrder(ready.Where(r => r.InMacro).ToList());

    private void Check()
    {
        var ready = Ready();
        var macro = InMacro(ready);
        bool hasMacro = _book.MacroName != "" && macro.Count > 0;
        foreach (var (color, note) in _notes)
        {
            var r = _book.Get(color);
            string? wrong = !r.Enabled ? "Off. A preset that was made for this color is removed, unless another macro uses it."
                : !_known.Contains(color) ? "This color is in none of the open palettes, so its preset is not made or changed."
                : r.Words.Count == 0 ? "Enter at least one keyword."
                : r.Apply == Kinds.None ? "Choose at least one track type." : null;
            bool warn = wrong != null;
            if (wrong == null)
            {
                int at = macro.FindIndex(x => x.Color == color);
                wrong = string.Join("\n", PlePresets.Clashes(r, ready).Select(c =>
                {
                    if (c.Mutual) { warn = true; return $"\"{c.Word}\" also matches {c.Other.Color}. Use other keywords for one of them."; }
                    int other = macro.FindIndex(x => x.Color == c.Other.Color);
                    if (hasMacro && other >= 0 && at > other) return $"\"{c.Word}\" also matches \"{c.OtherWord}\" of {c.Other.Color}. The macro runs {color} later, so those tracks get {color}.";
                    warn = true;
                    return $"\"{c.Word}\" also matches \"{c.OtherWord}\" of {c.Other.Color}. Run {color} after {c.Other.Color}.";
                }));
            }
            note.Text = wrong; note.Foreground = warn ? Paper.Warn : Paper.Dim; note.Visibility = wrong == "" ? Visibility.Collapsed : Visibility.Visible;
        }

        bool can = _ws.KeyCommandsPath != null;
        _macroInfo.Text = !can ? "To make a macro, open Defaults.xml from the settings folder of Cubase."
            : _book.MacroName == "" ? "Without a name, no macro is made."
            : macro.Count == 0 ? "No preset is ticked for the macro."
            : (_macros.Contains(_book.MacroName) ? "Updates this macro" : "Adds a new macro") + $" with {macro.Count} preset{(macro.Count == 1 ? "" : "s")}. Other macros stay.";
        _macroInfo.Foreground = can && hasMacro ? Paper.Dim : Paper.Warn;
        _macro.IsEnabled = can;

        string name = _try.Text.Trim();
        var hits = name == "" ? [] : ready.Where(r => r.Matches(name)).ToList();
        string end = "";
        if (hits.Any(h => hits.Any(o => o != h && o.Overlaps(h))))
            end = can && hasMacro && hits.All(macro.Contains) ? $". The macro runs {macro.Last(hits.Contains).Color} last, and the last one decides." : ". The preset that runs last decides the color.";
        _tried.Text = name == "" ? "" : hits.Count == 0 ? "No preset matches this name." : string.Join(", ", hits.Select(h => $"{h.Color} ({KindList.Text(h.Apply)})")) + end;
        _tried.Foreground = hits.Count == 1 ? Paper.Ink : Paper.Warn;
        _count.Text = $"{ready.Count} preset{(ready.Count == 1 ? "" : "s")} to create";
        _make.Content = can && hasMacro ? "Create presets and macro" : "Create presets";
        _make.IsEnabled = _notes.Count > 0;
    }

    private static bool Expected(Exception x) => x is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException;

    private void Make()
    {
        var all = _book.All.ToList();
        var names = PlePresets.FileNames(all.Select(r => r.Color));
        var steps = InMacro(Ready()).Select(r => names[r.Color]).ToList();
        PlePresets.Result r;
        try
        {
            _book.Save();
            if (_ws.KeyCommandsPath != null) _ws.MacroChanges(_book.MacroName, steps); // a name that cannot be used stops here, before anything is written
            if (!Directory.Exists(Path.GetDirectoryName(Path.GetDirectoryName(PresetRoot))))
                throw new IOException($"The folder of Cubase was not found:\n{Path.GetDirectoryName(Path.GetDirectoryName(PresetRoot))}\n\nStart Cubase once and try again.");
            // A preset that is taken out can still be a step of another macro.
            var inUse = _ws.ReadMacros().Where(m => m.Name != _book.MacroName || steps.Count == 0).SelectMany(m => m.Steps).ToHashSet();
            r = PlePresets.Write(Folder, all, _known, inUse);
        }
        catch (Exception x) when (Expected(x)) { Ask.Show(this, "The presets could not be made", x.Message, "OK", "Close"); return; }

        static string List(IReadOnlyList<string> l) => string.Join(", ", l.Take(8).Select(n => n.Replace(' ', '\u00A0'))) + (l.Count > 8 ? $" and {l.Count - 8} more" : "");
        var t = new List<string>();
        if (r.New.Count > 0) t.Add($"New: {List(r.New)}.");
        if (r.Updated.Count > 0) t.Add($"Changed: {List(r.Updated)}.");
        if (r.Unchanged > 0) t.Add($"Already up to date: {r.Unchanged}.");
        if (r.Removed.Count > 0) t.Add($"Removed: {List(r.Removed)}. If another version of Cubase has a macro with them, remove them there too.");
        if (r.Kept.Count > 0) t.Add($"Switched off, but not removed because another macro uses them: {List(r.Kept)}.");
        if (r.NotOurs.Count > 0) t.Add($"Not replaced, because these presets were not made by this app: {List(r.NotOurs)}.");
        if (t.Count == 0) t.Add("There was no preset to make or change.");
        if (_ws.KeyCommandsPath != null) t.Add(MakeMacro(steps.Except(r.NotOurs).ToList()));
        if (r.New.Count + r.Updated.Count > 0) t.Add("If Cubase is running, restart it to see the presets.");
        t.RemoveAll(x => x == "");
        if (!Directory.Exists(Folder)) Ask.Show(this, "PLE presets", string.Join("\n\n", t), "OK", "Close");
        else if (Ask.Info(this, "PLE presets", string.Join("\n\n", t), "Open folder"))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Folder) { UseShellExecute = true });
    }

    /// <summary>Returns what to tell the user.</summary>
    private string MakeMacro(IReadOnlyList<string> steps)
    {
        string name = _book.MacroName;
        if (name == "" || steps.Count == 0) return "";
        bool isNew = !_macros.Contains(name);
        try
        {
            if (_ws.MacroChanges(name, steps))
            {
                while (_running() is { } run)
                {
                    if (!run.Sure)
                    {
                        if (Ask.Show(this, $"{run.Name} is running", "The presets are ready. If this Cubase uses the opened files, it will overwrite the macro when it closes. In that case, close Cubase first.", "Continue anyway", "Skip the macro") < 0) return "The macro was not changed.";
                        break;
                    }
                    if (Ask.Show(this, $"Close {run.Name} for the macro", $"The presets are ready, but the macro is not. {run.Name} keeps its macros and key commands in memory and may write them back when it closes, so a macro that is added now could be lost.\n\nClose {run.Name}, wait a few seconds until it has really stopped, and then click Try again.", "Try again", "Skip the macro") < 0)
                        return $"The macro was not changed. To do that later, close {run.Name} and click the button again.";
                }
                string? backup = _ws.SaveMacro(name, steps);
                ReadMacroNames(); Check();
                string kept = backup == null ? "" : $" A backup of your key commands is in:\n{backup}";
                return $"The macro \"{name}\" was {(isNew ? "added" : "updated")} and runs {steps.Count} preset{(steps.Count == 1 ? "" : "s")}.{kept}";
            }
            return $"The macro \"{name}\" was already up to date.";
        }
        catch (Exception x) when (Expected(x)) { return $"The macro could not be made. {x.Message}"; }
    }
}
