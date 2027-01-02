using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PaletteEditor.Core;
using Path = System.IO.Path;

namespace PaletteEditor;

public partial class MainWindow : Window
{
    private static readonly string Home = Path.Combine(Ui.Documents, "Cubase Palette Editor");
    private static readonly string LastFile = Path.Combine(Home, "last-file.txt");
    private static readonly string OptionsFile = Path.Combine(Home, "Options.json");
    private Options _options = new();
    private readonly Updates _updates = new(Path.Combine(Home, "Updates.json"));
    private readonly Workspace _ws = new(Path.Combine(Home, "Library.json"));
    private readonly ColorPicker _picker = new();
    private readonly ObservableCollection<Row> _rows = [];
    private Guid _current;
    private bool _busy;           // true while the code, not the user, fills in controls
    private bool _skipShiftWarning;
    private int _stroke;          // every picker drag is its own undo step
    private Hsv _hsv;             // kept apart from RGB so the hue survives greys and blacks

    private Editor Ed => _ws.Editor;
    /// <summary>The list that holds the selection; in the side-by-side view this can be the second one.</summary>
    private ColorList Act = null!;
    private Palette? Cur => Ed.Find(_current);

    public MainWindow(string? file)
    {
        InitializeComponent();
        Title = "Cubase Palette Editor V" + Updates.Text(Ui.Version);
        UseOptions(PaletteEditor.Core.Options.Load(OptionsFile));
        PickerHost.Content = _picker;
        PreviewMouseMove += OnListMove; PreviewMouseLeftButtonUp += OnListUp; // window-wide, so fast drags out of the list count too
        System.Windows.Automation.AutomationProperties.SetName(_picker, "Color field");
        Act = ListA;
        InitRules();
        ListA.ItemsSource = ListB.ItemsSource = _rows;
        _picker.DragStarted += () => _stroke++;
        _picker.Picked += () => { _hsv = _picker.Value; SetColor(ColorMath.FromHsv(_hsv), "pick" + _stroke, null); };
        Ed.Changed += Refresh;
        foreach (var box in new[] { RBox, GBox, BBox, HBox, SBox, VBox, HexBox, NameBox })
        {
            box.GotKeyboardFocus += (_, _) => { Ed.EndMerge(); box.SelectAll(); };
            box.LostKeyboardFocus += (_, _) => { if (box == NameBox) Quiet(ShowRows); ShowEditor(); }; // drops half-typed input
        }
        // Deferred, so a dialog that just closed first finishes its work.
        Activated += (_, _) => Dispatcher.BeginInvoke(CheckDisk, DispatcherPriority.ApplicationIdle);
        Loaded += (_, _) =>
        {
            string? f = file ?? (File.Exists(LastFile) ? File.ReadAllText(LastFile).Trim() : null);
            if (f != null && File.Exists(f)) Open(f); else Try(_ws.OpenLibraryOnly, "Your archive could not be read");
            CheckUpdates();
        };
    }

    // ---------- open and save ----------

    private bool Try(Action a, string title)
    {
        try { a(); return true; }
        catch (Exception x) when (x is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or System.Xml.XmlException or ArgumentException or System.Text.Json.JsonException)
        {
            Ask.Show(this, title, x.Message, "OK", "Close");
            return false;
        }
    }

    private void Open(string path)
    {
        if (!Try(() => _ws.Open(path), "This file could not be opened")) { if (Ed.Palettes.Count == 0) Try(_ws.OpenLibraryOnly, "Your archive could not be read"); return; }
        _current = Ed.Palettes[0].Key;
        Try(() => { Directory.CreateDirectory(Home); File.WriteAllText(LastFile, _ws.DefaultsPath!); }, "The last used file could not be remembered");
        string? note = null;
        if (_ws.DefaultSetOutOfSync) note = "Event Colors in Defaults.xml holds colors that are in none of your Cubase 16 color sets, so it is listed separately. Set as Default brings both in step.";
        else if (_ws.PresetsPath == null && !Regex.IsMatch(_ws.DefaultsPath!, @"(Cubase|Nuendo)[^\\]* (\d|1[0-5])(_64)?( [^\\]*)?\\[^\\]*$", RegexOptions.IgnoreCase))
            note = "Only Defaults.xml is open. Cubase 16 keeps its color sets in a second file, Presets\\RAMPresets.xml. For Cubase 16, use Open and pick your Cubase 16 folder so both files stay in step.";
        NoticeText.Text = note ?? ""; Notice.Visibility = note == null ? Visibility.Collapsed : Visibility.Visible;
        Refresh();
        if (_rows.Count > 0) Act.SelectedIndex = 0;
    }

    /// <summary>Cubase rewrites its files when it closes. Show what is really there instead of an outdated picture.</summary>
    private void CheckDisk()
    {
        if (OwnedWindows.Cast<Window>().Any(w => w.IsVisible) || Mouse.LeftButton == MouseButtonState.Pressed) return;
        try { if (!_ws.ChangedOnDisk()) return; }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException) { return; } // being written right now; the next time will do
        string note = "Cubase, or another program, changed the palettes in its files after this app read them. ";
        if (Ed.IsDirty) note += "Your unsaved changes are still here. When you save, the app asks before it replaces the other version.";
        else
        {
            var was = Cur;
            Open(_ws.DefaultsPath!);
            if (was != null && Ed.Palettes.Find(p => p.Name == was.Name && p.IsLibrary == was.IsLibrary) is { } same) { _current = same.Key; Refresh(); if (_rows.Count > 0) Act.SelectedIndex = 0; }
            Status.Text = "";
            note += "You now see the palettes as they are in the files.";
        }
        NoticeText.Text = note; Notice.Visibility = Visibility.Visible;
    }

    /// <summary>The running Cubase or Nuendo that can overwrite the opened files. Sure is false when the files are not in a Cubase settings folder.</summary>
    private (string Name, bool Sure)? RunningCubase()
    {
        static (string, string) Id(string s) => (Regex.Match(s, "^[A-Za-z]+").Value.ToLowerInvariant(), Regex.Match(s, @"\d+$").Value);
        var names = RunningNames();
        if (names.Count == 0) return null;
        string folder = Path.GetFileName(Path.GetDirectoryName(_ws.DefaultsPath)) ?? "";
        if (!Regex.IsMatch(folder, @"^(Cubase|Nuendo)\b.*\d+_64$", RegexOptions.IgnoreCase)) return (names[0], false);
        return names.Find(n => Id(n) == Id(folder[..^3])) is { } same ? (same, true) : null; // another version has its own files
    }

    private static List<string> RunningNames() => Process.GetProcesses().Select(p => { using (p) return p.ProcessName; }).Where(n => Regex.IsMatch(n, @"^(Cubase|Nuendo)\s?\w*\s?\d+$", RegexOptions.IgnoreCase)).ToList();

    private static readonly string SettingsRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Steinberg");

    private static List<string> CubaseFolders()
    {
        string root = SettingsRoot;
        if (!Directory.Exists(root)) return [];
        static int Version(string d) => int.TryParse(Regex.Match(Path.GetFileName(d), @"\d+").Value, out int v) ? v : 0;
        return Directory.GetDirectories(root).Where(d => Workspace.IsVersion(Path.GetFileName(d)) && File.Exists(Path.Combine(d, "Defaults.xml")))
            .OrderByDescending(Version).ThenBy(d => d).ToList();
    }

    private void OnOpenMenu(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = OpenBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Item(string text, Action a) { var i = new MenuItem { Header = text.Replace("_", "__") }; i.Click += (_, _) => a(); m.Items.Add(i); }
        Item("Choose a file…   Ctrl+O", OpenDialog);
        var found = CubaseFolders();
        if (found.Count > 0) m.Items.Add(new Separator());
        foreach (var d in found) Item(Path.GetFileName(d).Replace("_64", ""), () => { if (MayDiscard()) Open(Path.Combine(d, "Defaults.xml")); });
        m.IsOpen = true;
    }

    private void OpenDialog()
    {
        if (!MayDiscard()) return;
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Cubase or Nuendo defaults|Defaults*.xml|XML files|*.xml", Title = "Open Defaults.xml" };
        if (d.ShowDialog(this) == true) Open(d.FileName);
    }

    private bool MayDiscard()
    {
        if (!Ed.IsDirty) return true;
        return Ask.Show(this, "Save your changes?", "You have changes that are not saved yet.", "Save", "Don't save", "Cancel") switch { 0 => Save(), 1 => true, _ => false };
    }

    private void OnSave(object s, RoutedEventArgs e) => Save();

    private bool Save()
    {
        if (!Ed.IsDirty) { Status.Text = "Nothing to save."; return true; }
        CommitFocus();
        bool files = _ws.CubaseChanged;
        if (files)
        {
            while (RunningCubase() is { } run)
            {
                if (!run.Sure)
                {
                    if (Ask.Show(this, $"{run.Name} is running", "If Cubase uses this file, it will overwrite what you save now when it closes. In that case, close Cubase first.", "Save anyway", "Cancel") < 0) return false;
                    break;
                }
                if (Ask.Show(this, $"Close {run.Name} first", $"Nothing has been saved yet. {run.Name} keeps its color sets in memory and writes them back when it closes, so anything saved now would be lost.\n\nClose {run.Name}, wait a few seconds until it has really stopped, and then click Try again. Your changes stay here.", "Try again", "Cancel") < 0) return false;
            }

            var lines = new List<string>();
            if (_ws.Default is { IsPreset: true } def && Ed.Saved.Find(p => p.SetKey != null) is { } was && was.Key != def.Key) lines.Add($"•  The active palette in Cubase changes from \"{was.Name}\" to \"{def.Name}\".");
            foreach (var p in Ed.Palettes.Where(p => !p.IsLibrary))
            {
                if (Ed.FindSaved(p.Key) is not { } old) continue;
                int moved = Ops.Shifts(old.Colors, p.Colors).Count, gone = old.Colors.Count(c => !p.Colors.Any(n => n.Id == c.Id));
                if (moved > 0 || gone > 0) lines.Add($"•  {p.DisplayName}: {string.Join(", ", new[] { moved > 0 ? $"{moved} colors at another position" : null, gone > 0 ? $"{gone} removed or replaced" : null }.Where(x => x != null))}");
                if (old.Colors.Count <= 128 && p.Colors.Count > 128 && _ws.PresetsPath == null) lines.Add($"•  {p.DisplayName}: {p.Colors.Count} colors. Cubase 15 and older normally have 128, so extra colors may not show there.");
            }
            if (lines.Count > 0 && Ask.Show(this, "Tracks may change color", "Tracks in existing projects can get a different color, because of these changes compared with the saved file:\n\n" + string.Join("\n", lines) + "\n\nCheck the track colors when you open an existing project.", "Back up and save", "Cancel") < 0) return false;
        }
        int at = Ed.Palettes.FindIndex(p => p.Key == _current);
        Workspace.SaveResult? r = null;
        bool ok = false;
        try { r = _ws.Save(); ok = true; }
        catch (PalettesChangedOnDiskException x)
        {
            if (Ask.Show(this, "The file changed in the meantime", x.Message + "\n\nSaving replaces those palettes with yours. The current file is backed up first.", "Back up and overwrite", "Cancel") < 0) return false;
            ok = Try(() => r = _ws.Save(true), "Not saved");
        }
        catch (Exception) { ok = Try(() => r = _ws.Save(), "Not saved"); }
        if (!ok) return false;
        _current = Ed.Palettes[Math.Max(0, at)].Key;
        Refresh();
        Status.Text = r!.BackupFolder == null ? "Archive saved." : $"Saved {string.Join(" and ", r.Written.Select(Path.GetFileName))}.";
        if (r.BackupFolder != null && Ask.Info(this, "Saved, and a backup was created", $"Your palettes are saved in {string.Join(" and ", r.Written.Select(Path.GetFileName))}.\n\nA backup directory with the previous version was created:\n{r.BackupFolder}", "Open backup folder"))
            Process.Start(new ProcessStartInfo(r.BackupFolder) { UseShellExecute = true });
        return true;
    }

    private void OnBackups(object s, RoutedEventArgs e)
    {
        string? dir = _ws.BackupRoot;
        if (!Directory.Exists(dir) && _ws.BackupLocation == null && _ws.DefaultsPath != null) dir = Path.Combine(Path.GetDirectoryName(_ws.DefaultsPath)!, Workspace.OldBackupName);
        if (Directory.Exists(dir)) Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        else Status.Text = _ws.BackupLocation == null ? "No backups yet. One is made every time you save." : $"No backups in {dir} yet. Older ones may be next to Defaults.xml.";
    }

    private void OnClosingWindow(object? s, CancelEventArgs e) { CommitFocus(); EndRename(); SaveRules(); e.Cancel = !MayDiscard(); }
    private void OnDismiss(object s, RoutedEventArgs e) => Notice.Visibility = Visibility.Collapsed;
    private void CommitFocus() => Ed.EndMerge();

    // ---------- showing the state ----------

    private void Refresh()
    {
        if (Ed.Find(_current) == null) _current = Ed.Palettes.FirstOrDefault()?.Key ?? default;
        _busy = true;
        var pr = Ed.Palettes.Select(p => new PaletteRow(p, Ed.FindSaved(p.Key) is not { } o || !o.SameAs(p), p.SameColors(_ws.FactoryColors))).ToList();
        var view = new ListCollectionView(pr.OrderBy(p => p.Palette.IsLibrary).ToList());
        view.GroupDescriptions!.Add(new PropertyGroupDescription(nameof(PaletteRow.Group)));
        PalList.ItemsSource = view;
        PalList.SelectedItem = pr.Find(p => p.Palette.Key == _current);
        ShowRows();
        _busy = false;

        var c = Cur;
        UnsavedText.Visibility = Ed.IsDirty ? Visibility.Visible : Visibility.Collapsed;
        OpenBtn.ToolTip = _ws.DefaultsPath == null ? "Open a Defaults.xml" : "Open another Defaults.xml. Open now:\n" + _ws.DefaultsPath;
        SaveBtn.IsEnabled = Ed.IsDirty; BackupBtn.IsEnabled = _ws.DefaultsPath != null; UndoBtn.IsEnabled = Ed.CanUndo; RedoBtn.IsEnabled = Ed.CanRedo;
        PalTitle.Text = c?.Name ?? ""; ActiveBadge.Visibility = c?.IsActive == true ? Visibility.Visible : Visibility.Collapsed;
        ShelfBtn.Content = c?.IsLibrary == true ? "Move to Cubase" : "Move to Archive";
        ShelfBtn.IsEnabled = c != null && (c.IsLibrary ? _ws.PresetsPath != null : c.CanDelete);
        ShelfBtn.ToolTip = c == null ? null
            : c.IsLibrary ? (_ws.PresetsPath != null ? "Move this palette from the Archive to the color sets of Cubase 16" : "Only Cubase 16 can hold more than one palette. Open the settings of Cubase 16 first.")
            : c.CanDelete ? "Take this palette out of Cubase and keep it in the Archive"
            : c.IsActive ? "This palette is active in Cubase. Set another palette as default first, or use Duplicate to put a copy in the Archive."
            : "Cubase needs this palette. Use Duplicate to put a copy in the Archive.";
        ColorTools.IsEnabled = DupBtn.IsEnabled = c != null;
        RenBtn.IsEnabled = c?.CanRename == true; DelPalBtn.IsEnabled = c?.CanDelete == true;
        DefBtn.IsEnabled = c is { SetKey: null, Colors.Count: > 0 } && _ws.Default != null; ResetBtn.IsEnabled = c != null && _ws.FactoryColors.Count > 0 && !c.SameColors(_ws.FactoryColors);
        DefBtn.ToolTip = c?.SetKey != null ? "This palette is active in Cubase already" : "Make this the active palette in Cubase";
        RenBtn.ToolTip = c?.CanRename == false ? "Cubase needs this palette under this name" : null;
        DelPalBtn.ToolTip = c?.CanDelete == false ? (c.SetKey != null && c.IsPreset ? "This palette is active in Cubase. Set another palette as default first." : "Cubase needs this palette; you can change its colors") : null;
        int moved = c == null || c.IsLibrary || Ed.FindSaved(c.Key) is not { } sv ? 0 : Ops.Shifts(sv.Colors, c.Colors).Count;
        ShiftText.Text = moved == 0 ? "" : $"⚠ {moved} colors are at another position than in the saved file";
        ShowEmpty(c);
        ShowEditor();
    }

    private void ShowRows()
    {
        var c = Cur;
        var saved = new Dictionary<long, int>();
        if (c is { IsLibrary: false } && Ed.FindSaved(c.Key) is { } s) for (int i = 0; i < s.Colors.Count; i++) saved[s.Colors[i].Id] = i;
        var now = c?.Colors ?? [];
        int? Was(ColorEntry e) => saved.TryGetValue(e.Id, out int i) ? i : null;
        var sel = SelectedIds();
        // A color being renamed stays visible until you leave the name box, even if it no longer matches. The same goes for a color whose preset is ticked on or off, until you select another one.
        var show = Enumerable.Range(0, now.Count).Where(i => Matches(now[i]) || (NameBox.IsKeyboardFocused || now[i].Id == _ruleChanged) && sel.Contains(now[i].Id)).ToList();
        FilterCount.Text = !Filtering ? "" : $"{show.Count} of {now.Count}";
        FilterClear.Visibility = FilterDelete.Visibility = FilterCopy.Visibility = FilterToNew.Visibility = !Filtering ? Visibility.Collapsed : Visibility.Visible;
        FilterDelete.IsEnabled = FilterCopy.IsEnabled = FilterToNew.IsEnabled = show.Count > 0;
        if (_rows.Count == show.Count && _rows.Zip(show).All(p => p.First.Color.Id == now[p.Second].Id))
        {
            for (int i = 0; i < show.Count; i++) _rows[i].Update(now[show[i]], show[i], Was(now[show[i]]), Ple(now[show[i]]));
            return;
        }
        var scroll = new[] { ListA, ListB }.Select(l => Ui.Down<ScrollViewer>(l)).Where(v => v != null).Select(v => (View: v!, Y: v!.VerticalOffset)).ToList();
        _rows.Clear();
        foreach (int i in show) _rows.Add(new Row(now[i], i, Was(now[i]), Ple(now[i])));
        Select(sel);
        ListA.UpdateLayout(); ListB.UpdateLayout();
        foreach (var (v, y) in scroll) v.ScrollToVerticalOffset(y);
    }

    private void ShowEmpty(Palette? c)
    {
        Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ListHead.Visibility = _rows.Count > 0 && AsList.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (Empty.Visibility != Visibility.Visible) return;
        EmptyButtons.Children.Clear();
        void B(string t, RoutedEventHandler h) { var b = new Button { Content = t, Margin = new Thickness(0, 0, 0, 8), MinWidth = 220 }; b.Click += h; EmptyButtons.Children.Add(b); }
        if (c == null)
        {
            EmptyTitle.Text = "Open your Cubase colors";
            EmptyText.Text = "Pick a Cubase version found on this computer, or choose a Defaults.xml yourself. A backup is made every time you save.";
            foreach (var d in CubaseFolders().Take(4)) B(Path.GetFileName(d).Replace("_64", ""), (_, _) => Open(Path.Combine(d, "Defaults.xml")));
            B("Choose a file…", (_, _) => OpenDialog());
        }
        else if (c.Colors.Count > 0)
        {
            EmptyTitle.Text = "No matching colors";
            EmptyText.Text = $"No color in this palette {FilterText}.";
            B("Clear the filter", OnFilterClear);
        }
        else
        {
            EmptyTitle.Text = "This palette is empty";
            EmptyText.Text = "Add a color, or copy colors in another palette and paste them here.";
            B("Add a color", OnAdd);
            B("Paste copied colors", OnPaste);
        }
    }

    private HashSet<long> SelectedIds() => Act.SelectedItems.Cast<Row>().Select(r => r.Color.Id).ToHashSet();
    private List<Row> SelectedRows() => Act.SelectedItems.Cast<Row>().OrderBy(r => r.Index).ToList();

    private void Select(IReadOnlySet<long> ids, bool reveal = false)
    {
        Act.SelectedItems.Clear();
        foreach (var r in _rows.Where(r => ids.Contains(r.Color.Id))) Act.SelectedItems.Add(r);
        if (!reveal || Act.SelectedItems.Count == 0) return;
        var first = SelectedRows()[0];
        Act.ScrollIntoView(first);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => 
        {
            (Act.ItemContainerGenerator.ContainerFromItem(first) as ListBoxItem)?.Focus();
            if (!SelectedIds().SetEquals(ids)) Select(ids); // focusing can shrink a multi-selection
        });
    }

    private void ShowEditor()
    {
        bool was = _busy; _busy = true;
        var sel = SelectedRows();
        bool any = sel.Count > 0;
        foreach (UIElement u in new UIElement[] { _picker, RBox, GBox, BBox, HBox, SBox, VBox, HexBox }) u.IsEnabled = any;
        _picker.Opacity = any ? 1 : 0.25;
        NameBox.IsEnabled = sel.Count == 1; BlendBtn.IsEnabled = sel.Count >= 3;
        foreach (var b in new[] { InsBtn, BelowBtn, DelBtn, UpBtn, DownBtn, MoveBtn, CutBtn, CopyBtn, OverBtn, ColorOnlyBtn, ToNewBtn }) b.IsEnabled = any;
        EditTitle.Text = sel.Count switch { 0 => "Select a color to edit it", 1 => $"Color {sel[0].Number}", _ => $"{sel.Count} colors selected. A new color applies to all of them." };
        if (!any)
        {
            foreach (var b in new[] { RBox, GBox, BBox, HBox, SBox, VBox, HexBox, NameBox }) b.Text = "";
            OldSwatch.Background = NewSwatch.Background = Ui.Res("Line"); OldText.Text = NewText.Text = "";
            _busy = was; ShowRule(); return;
        }
        uint c = sel[0].Color.Argb;
        if ((ColorMath.FromHsv(_hsv) & 0xFFFFFF) != (c & 0xFFFFFF))
        {
            var h = ColorMath.ToHsv(c);
            _hsv = h.S == 0 ? h with { H = _hsv.H } : h; // greys have no hue of their own
        }
        void Put(TextBox b, string t) { if (!b.IsKeyboardFocused && b.Text != t) b.Text = t; }
        Put(NameBox, sel.Count == 1 ? sel[0].Name : "");
        Put(RBox, ColorMath.R(c).ToString()); Put(GBox, ColorMath.G(c).ToString()); Put(BBox, ColorMath.B(c).ToString());
        string D(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.CurrentCulture);
        Put(HBox, D(_hsv.H)); Put(SBox, D(_hsv.S * 100)); Put(VBox, D(_hsv.V * 100)); Put(HexBox, ColorMath.Hex(c));
        _picker.Show(_hsv);
        uint? old = Cur is { } p ? Ed.FindSaved(p.Key)?.Colors.Find(x => x.Id == sel[0].Color.Id)?.Argb : null;
        OldSwatch.Background = Ui.Brush(old ?? c); NewSwatch.Background = Ui.Brush(c);
        OldText.Text = old == null ? "new color" : "saved"; NewText.Text = "now";
        OldText.Foreground = ColorMath.IsLight(old ?? c) ? Brushes.Black : Brushes.White; NewText.Foreground = ColorMath.IsLight(c) ? Brushes.Black : Brushes.White;
        _busy = was;
        ShowRule();
    }

    // ---------- editing a color ----------

    private void SetColor(uint rgb, string key, TextBox? from)
    {
        if (Cur is not { } p) return;
        var ids = SelectedIds();
        if (ids.Count == 0) return;
        var next = p.Colors;
        for (int i = 0; i < next.Count; i++)
        {
            uint v = next[i].Argb & 0xFF000000 | rgb & 0xFFFFFF;
            if (ids.Contains(next[i].Id) && next[i].Argb != v) next = next.SetItem(i, next[i] with { Argb = v });
        }
        if (ReferenceEquals(next, p.Colors)) ShowEditor(); else Ed.SetColors(p.Key, next, key + string.Join(',', ids.Take(3)));
    }

    private void OnRgb(object s, TextChangedEventArgs e)
    {
        if (_busy) return;
        if (byte.TryParse(RBox.Text, out var r) && byte.TryParse(GBox.Text, out var g) && byte.TryParse(BBox.Text, out var b)) SetColor(ColorMath.Rgb(r, g, b), "rgb", (TextBox)s);
        else Status.Text = "Red, green and blue are whole numbers from 0 to 255.";
    }

    private void OnHsv(object s, TextChangedEventArgs e)
    {
        if (_busy) return;
        static bool Num(TextBox b, double max, out double v) =>
            (double.TryParse(b.Text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out v) || double.TryParse(b.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)) && v >= 0 && v <= max;
        if (Num(HBox, 360, out var h) && Num(SBox, 100, out var sat) && Num(VBox, 100, out var v)) { _hsv = new(h, sat / 100, v / 100); SetColor(ColorMath.FromHsv(_hsv), "hsv", (TextBox)s); }
        else Status.Text = "Hue goes from 0 to 360; saturation and value from 0 to 100.";
    }

    private void OnHex(object s, TextChangedEventArgs e)
    {
        if (!_busy && HexBox.Text.Trim().TrimStart('#').Length == 6 && ColorMath.TryParseHex(HexBox.Text, out var c)) SetColor(c, "hex", HexBox);
    }

    private void OnName(object s, TextChangedEventArgs e)
    {
        if (_busy || Cur is not { } p || SelectedRows() is not [var r]) return;
        Ed.SetColors(p.Key, p.Colors.SetItem(r.Index, r.Color with { Name = CubaseXml.Clean(NameBox.Text) }), "name" + r.Color.Id);
    }

    /// <summary>Enter goes to the next color, so a whole list can be named without the mouse.</summary>
    private void OnNameKey(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || SelectedRows() is not [var r]) return;
        e.Handled = true;
        int at = _rows.IndexOf(r) + 1;
        if (at >= _rows.Count) return;
        long next = _rows[at].Color.Id; // by id: with a filter on, leaving the box can take the renamed row away
        Ed.EndMerge();
        Act.Focus();
        if (_rows.FirstOrDefault(x => x.Color.Id == next) is not { } n) return;
        Act.SelectOnly(n);
        Act.ScrollIntoView(n);
        NameBox.Focus(); NameBox.SelectAll();
    }

    private void OnRevert(object s, MouseButtonEventArgs e)
    {
        if (Cur is not { } p || Ed.FindSaved(p.Key) is not { } sv) return;
        var ids = SelectedIds();
        var old = sv.Colors.Where(c => ids.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Argb);
        if (p.Colors.Any(c => old.TryGetValue(c.Id, out var v) && v != c.Argb))
            Ed.SetColors(p.Key, p.Colors.Select(c => old.TryGetValue(c.Id, out var v) ? c with { Argb = v } : c).ToImmutableList());
    }

    private void OnBlend(object s, RoutedEventArgs e) { if (Cur is { } p) Ed.SetColors(p.Key, Ops.Blend(p.Colors, SelectedIds())); }

    // ---------- changing the list, with the shift warning ----------

    /// <summary>Asks before existing colors change position. Returns the list to use, or null when cancelled. With atEnd, offers that as the way to avoid it.</summary>
    private ImmutableList<ColorEntry>? Confirm(Palette p, ImmutableList<ColorEntry> next, string action, ImmutableList<ColorEntry>? atEnd = null)
    {
        var shifts = p.IsLibrary ? [] : Ops.Shifts(p.Colors, next);
        // Putting colors back where the saved file has them is always fine.
        if (shifts.Count > 0 && Ed.FindSaved(p.Key) is { } sv && Ops.Shifts(sv.Colors, next).Count == 0) shifts.Clear();
        if (shifts.Count == 0 || _skipShiftWarning) return next;
        var box = Preview(shifts.Select(x => (x.Color, $"{x.Color.Name}:  {x.From + 1} → {x.To + 1}")).ToList());
        var skip = new CheckBox { Content = "Don't warn again until I restart the app", Margin = new Thickness(0, 14, 0, 0) };
        box.Children.Add(skip);
        string text = $"{action} changes the position of {Count(shifts.Count, "existing color")}. Tracks in existing projects that use these colors can get a different color.";
        string[] buttons = atEnd != null ? ["Shift colors", "Add to end instead", "Cancel"] : ["Shift colors", "Cancel"];
        int a = Ask.Show(this, "Colors will shift position", text, box, buttons);
        if (a < 0) return null;
        if (skip.IsChecked == true) _skipShiftWarning = true;
        return a == 1 ? atEnd : next;
    }

    private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    /// <summary>The first few colors of a longer list, for in a message.</summary>
    private static StackPanel Preview(List<(ColorEntry Color, string Text)> items)
    {
        var box = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (c, text) in items.Take(6))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            line.Children.Add(new Border { Width = 34, Height = 16, CornerRadius = new CornerRadius(3), Background = Ui.Brush(c.Argb) });
            line.Children.Add(new TextBlock { Text = text, Margin = new Thickness(10, 0, 0, 0) });
            box.Children.Add(line);
        }
        if (items.Count > 6) box.Children.Add(new TextBlock { Text = $"and {items.Count - 6} more", Foreground = Paper.Dim, Margin = new Thickness(0, 4, 0, 0) });
        return box;
    }

    private bool Change(Palette p, ImmutableList<ColorEntry> next, IReadOnlySet<long>? select, string action, ImmutableList<ColorEntry>? atEnd = null, ColorList? into = null)
    {
        if (Confirm(p, next, action, atEnd) is not { } result) return false;
        Ed.SetColors(p.Key, result);
        if (select == null || p.Key != _current) return true;
        // Never leave someone looking for a color that the filter hides.
        if (result.Any(c => select.Contains(c.Id) && !Matches(c))) ClearFilter();
        if (into != null) Activate(into);
        Select(select, true);
        return true;
    }

    private bool Insert(Palette p, int at, List<ColorEntry> colors, string action, ColorList? into = null)
    {
        if (colors.Count == 0) return false;
        return Change(p, Ops.Insert(p.Colors, at, colors), colors.Select(c => c.Id).ToHashSet(), action, Ops.Insert(p.Colors, p.Colors.Count, colors), into);
    }

    private ColorEntry Fresh(Palette p) => ColorEntry.New(SelectedRows() is [var r, ..] ? r.Color.Argb | 0xFF000000 : 0xFF5C8FD6, $"Color {p.Colors.Count + 1}");

    private void OnAdd(object s, RoutedEventArgs e) { if (Cur is { } p) Insert(p, p.Colors.Count, [Fresh(p)], "Adding"); }
    private void OnInsert(object s, RoutedEventArgs e) { if (Cur is { } p && SelectedRows() is [var r, ..]) Insert(p, r.Index, [Fresh(p)], "Inserting a color here"); }

    private void OnInsertBelow(object s, RoutedEventArgs e) { if (Cur is { } p && SelectedRows() is [.., var r]) Insert(p, r.Index + 1, [Fresh(p)], "Inserting a color here"); }

    private bool Delete(string action)
    {
        if (Cur is not { } p || SelectedRows() is not { Count: > 0 } sel) return false;
        var next = Ops.Delete(p.Colors, SelectedIds());
        if (!Change(p, next, null, action)) return false;
        if (next.Count > 0) Select(new HashSet<long> { next[Math.Min(sel[0].Index, next.Count - 1)].Id }, true);
        return true;
    }
    private void OnDelete(object s, RoutedEventArgs e) => Delete(SelectedIds().Count == 1 ? "Deleting this color" : "Deleting these colors");

    private void Move(int before, ColorList? into = null)
    {
        if (Cur is not { } p) return;
        var ids = SelectedIds();
        var next = Ops.Move(p.Colors, ids, before);
        if (!next.Select(c => c.Id).SequenceEqual(p.Colors.Select(c => c.Id))) Change(p, next, ids, "This move", null, into);
    }
    private void OnUp(object s, RoutedEventArgs e) { if (SelectedRows() is [var r, ..]) Move(r.Index - 1); }
    private void OnDown(object s, RoutedEventArgs e) { if (SelectedRows() is [.., var r]) Move(r.Index + 2); }

    private void OnMoveTo(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p || SelectedRows() is not { Count: > 0 } sel) return;
        string what = sel.Count == 1 ? $"\"{sel[0].Name}\"" : $"These {sel.Count} colors";
        if (Ask.Input(this, "Move to position", $"{what} will start at this position (1 to {p.Colors.Count - sel.Count + 1}).", sel[0].Number.ToString(), "Move") is not { } t) return;
        if (!int.TryParse(t, out int n) || n < 1) { Status.Text = "That is not a valid position."; return; }
        // The number counts in the finished list, so look it up among the colors that stay.
        var ids = SelectedIds();
        var stay = Enumerable.Range(0, p.Colors.Count).Where(i => !ids.Contains(p.Colors[i].Id)).ToList();
        Move(n - 1 < stay.Count ? stay[n - 1] : p.Colors.Count);
    }

    private bool CopyColors() => CopyColors(SelectedRows().Select(r => r.Color).ToList());
    private bool CopyColors(List<ColorEntry> sel)
    {
        if (sel.Count == 0) return false;
        try { Clipboard.SetDataObject(ColorText.Format(sel), true); }
        catch (System.Runtime.InteropServices.COMException) { Status.Text = "The clipboard is in use by another program. Try again."; return false; }
        Status.Text = $"Copied {sel.Count} {(sel.Count == 1 ? "color" : "colors")}. You can paste in any palette.";
        return true;
    }
    private void OnCopy(object s, RoutedEventArgs e) => CopyColors();
    private void OnCut(object s, RoutedEventArgs e) { if (CopyColors()) Delete("Cutting"); }

    private List<ColorEntry> FromClipboard()
    {
        List<ColorEntry> l = [];
        try { l = ColorText.Parse(Clipboard.GetText()); } catch (System.Runtime.InteropServices.COMException) { }
        if (l.Count == 0) Status.Text = "There are no colors on the clipboard. Copy one or more colors first.";
        return l;
    }
    private void OnPaste(object s, RoutedEventArgs e) { if (Cur is { } p) Insert(p, SelectedRows() is [.., var r] ? r.Index + 1 : p.Colors.Count, FromClipboard(), "Pasting here"); }
    private void OnPasteOver(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p || SelectedRows() is not [var r, ..] || FromClipboard() is not { Count: > 0 } src) return;
        Ed.SetColors(p.Key, Ops.PasteOver(p.Colors, r.Index, src));
        Status.Text = $"Replaced {src.Count} {(src.Count == 1 ? "color" : "colors")} from position {r.Number}. Nothing shifted.";
    }

    private void OnPasteColor(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p || SelectedRows() is not [var r, ..] sel || FromClipboard() is not { Count: > 0 } src) return;
        int n = src.Count == 1 ? sel.Count : Math.Min(src.Count, p.Colors.Count - r.Index);
        Ed.SetColors(p.Key, Ops.PasteColors(p.Colors, SelectedIds(), src));
        Status.Text = $"Gave {Count(n, "row")} a copied color, from position {r.Number}. The names did not change."
            + (n < src.Count ? $" {Count(src.Count - n, "copied color")} did not fit before the end of the palette." : "");
    }

    // ---------- palettes ----------

    private void OnPaletteSelected(object s, SelectionChangedEventArgs e)
    {
        if (_busy || PalList.SelectedItem is not PaletteRow r) return;
        GoTo(r.Palette.Key);
    }

    private void GoTo(Guid key)
    {
        _current = key;
        Ed.EndMerge();
        Refresh();
        if (_rows.Count > 0) { Select(new HashSet<long> { _rows[0].Color.Id }); Act.ScrollIntoView(_rows[0]); }
    }

    private void OnNew(object s, RoutedEventArgs e) => NewPalette(false);
    private void OnDuplicate(object s, RoutedEventArgs e) => NewPalette(true);

    private void NewPalette(bool duplicate)
    {
        var d = new NewPaletteWindow(this, Ed.Palettes, _ws.FactoryColors, _ws.PresetsPath != null, Cur, duplicate);
        if (d.ShowDialog() != true) return;
        if (d.Target == Target.Replace)
        {
            var p = d.ReplaceWhat!;
            Ed.SetColors(p.Key, d.KeepNames ? Ops.Recolor(p.Colors, d.Colors.Select(c => c.Argb).ToList()) : d.Colors.ToImmutableList());
            GoTo(p.Key);
            return;
        }
        var n = new Palette(Guid.NewGuid(), CubaseXml.Clean(d.PaletteName), d.Colors.ToImmutableList(), IsPreset: d.Target == Target.Preset);
        Ed.Apply(Ed.Palettes.Add(n));
        GoTo(n.Key);
        PalList.ScrollIntoView(PalList.SelectedItem);
    }

    private void OnRename(object s, RoutedEventArgs e)
    {
        if (Cur is not { CanRename: true } p || Ask.Input(this, "Rename palette", "New name:", p.Name, "Rename") is not { Length: > 0 } t || t == p.Name) return;
        if (Ed.Palettes.Any(o => o.Key != p.Key && o.IsPreset == p.IsPreset && o.Name == t)) { Status.Text = $"There is already a palette called \"{t}\"."; return; }
        Ed.Apply(Ed.Palettes.Replace(p, p with { Name = CubaseXml.Clean(t) }));
    }

    private void OnDeletePalette(object s, RoutedEventArgs e)
    {
        if (Cur is not { CanDelete: true } p) return;
        if (Ask.Show(this, $"Delete \"{p.Name}\"?", $"All {p.Colors.Count} colors in this palette are removed. You can undo this until you save.", "Delete", "Cancel") == 0) Ed.Apply(Ed.Palettes.Remove(p));
    }

    // ---------- mouse: select, drag and drop ----------

    private const string DragFormat = "PaletteEditor.Colors";
    private Point _downAt;
    private Row? _downRow;
    private bool _downOnSelected, _downToggles, _downAdded;
    private DropLine? _line;

    private static Row? RowAt(object source) => (Ui.Up<ListBoxItem>(source as DependencyObject))?.DataContext as Row;

    private void OnListDown(object s, MouseButtonEventArgs e)
    {
        _downRow = RowAt(e.OriginalSource);
        if (_downRow != null) Activate((ColorList)s);
        _downAt = e.GetPosition(Act);
        // Pressing on an existing multi-selection must not collapse it, or a set could never be dragged.
        _downOnSelected = _downRow != null && Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1 && Act.SelectedItems.Count > 1 && Act.SelectedItems.Contains(_downRow);
        if (_downOnSelected) { e.Handled = true; (Act.ItemContainerGenerator.ContainerFromItem(_downRow) as ListBoxItem)?.Focus(); }
        // Ctrl adds a row at once but removes one only on release, so that Ctrl+drag can copy the selection.
        else if (_downRow != null && Keyboard.Modifiers == ModifierKeys.Control && e.ClickCount == 1)
        {
            e.Handled = true;
            _downToggles = Act.SelectedItems.Contains(_downRow);
            _downAdded = !_downToggles;
            if (_downAdded) Act.SelectedItems.Add(_downRow);
            (Act.ItemContainerGenerator.ContainerFromItem(_downRow) as ListBoxItem)?.Focus();
        }
        // Built-in handling would turn a drag from here into drag-selecting, so select the row directly.
        else if (_downRow != null && Keyboard.Modifiers == ModifierKeys.None && e.ClickCount == 1) { e.Handled = true; Act.SelectOnly(_downRow); }
    }

    private void OnListUp(object s, MouseButtonEventArgs e)
    {
        if (_downOnSelected && _downRow != null) Act.SelectOnly(_downRow);
        if (_downToggles && _downRow != null) Act.SelectedItems.Remove(_downRow);
        _downRow = null; _downOnSelected = _downToggles = _downAdded = false;
    }

    private void OnListMove(object s, MouseEventArgs e)
    {
        if (_downRow == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { _downRow = null; _downOnSelected = _downToggles = _downAdded = false; return; }
        var d = e.GetPosition(Act) - _downAt;
        if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
        if (!Act.SelectedItems.Contains(_downRow)) return;
        // Ctrl+drag from an unselected row copies just that row, not also rows selected elsewhere, perhaps out of view.
        if (_downAdded) Act.SelectOnly(_downRow);
        _downRow = null; _downOnSelected = _downToggles = _downAdded = false;
        Act.ReleaseMouseCapture();
        DragDrop.DoDragDrop(Act, new DataObject(DragFormat, _current.ToString()), DragDropEffects.Move | DragDropEffects.Copy);
        ClearLine();
    }

    private void OnListDouble(object s, MouseButtonEventArgs e) { if (RowAt(e.OriginalSource) != null) { NameBox.Focus(); NameBox.SelectAll(); } }

    /// <summary>Position in the list where a drop at this point lands, and the marker line for it.</summary>
    private (int Index, Point A, Point B) DropAt(ColorList list, Point pt)
    {
        bool grid = AsGrid.IsChecked == true;
        (int, Point, Point) best = (Cur?.Colors.Count ?? 0, new(0, 0), new(0, 0));
        double bestDist = double.MaxValue;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (list.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem it) continue;
            var r = it.TransformToAncestor(list).TransformBounds(new Rect(it.RenderSize));
            double dx = grid ? Math.Max(0, Math.Max(r.Left - pt.X, pt.X - r.Right)) : 0, dy = Math.Max(0, Math.Max(r.Top - pt.Y, pt.Y - r.Bottom));
            double dist = dx + dy * 4;
            if (dist >= bestDist) continue;
            bestDist = dist;
            bool after = grid ? pt.X > r.Left + r.Width / 2 : pt.Y > r.Top + r.Height / 2;
            best = grid ? (_rows[i].Index + (after ? 1 : 0), new(after ? r.Right : r.Left, r.Top), new(after ? r.Right : r.Left, r.Bottom))
                        : (_rows[i].Index + (after ? 1 : 0), new(r.Left, after ? r.Bottom : r.Top), new(r.Right, after ? r.Bottom : r.Top));
        }
        return best;
    }

    private void OnListDragOver(object s, DragEventArgs e)
    {
        e.Handled = true;
        if (!e.Data.GetDataPresent(DragFormat)) { e.Effects = DragDropEffects.None; return; }
        e.Effects = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) ? DragDropEffects.Copy : DragDropEffects.Move;
        var list = (ColorList)s;
        var pt = e.GetPosition(list);
        var sv = Ui.Down<ScrollViewer>(list);
        if (pt.Y < 28) sv?.LineUp(); else if (pt.Y > list.ActualHeight - 28) sv?.LineDown();
        var (_, a, b) = DropAt(list, pt);
        if (_line == null) { _line = new DropLine(list); AdornerLayer.GetAdornerLayer(list)?.Add(_line); }
        _line.Set(a, b);
    }
    private void OnListDragLeave(object s, DragEventArgs e) => ClearLine();
    private void ClearLine() { if (_line != null) AdornerLayer.GetAdornerLayer(_line.AdornedElement)?.Remove(_line); _line = null; }

    private void OnListDrop(object s, DragEventArgs e)
    {
        ClearLine();
        e.Handled = true;
        if (!e.Data.GetDataPresent(DragFormat) || Cur is not { } p) return;
        var into = (ColorList)s;
        int at = DropAt(into, e.GetPosition(into)).Index;
        bool copy = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey);
        var colors = SelectedRows().Select(r => r.Color.Copy()).ToList();
        // Let the drag finish first: a warning window must not open inside it.
        Dispatcher.BeginInvoke(() => { if (copy) Insert(p, at, colors, "Copying here", into); else Move(at, into); });
    }

    private void OnPalDragOver(object s, DragEventArgs e)
    {
        e.Handled = true;
        var row = Ui.Up<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as PaletteRow;
        e.Effects = e.Data.GetDataPresent(DragFormat) && row != null && row.Palette.Key != _current ? DragDropEffects.Copy : DragDropEffects.None;
        if (row != null && e.Effects != 0) Status.Text = $"Drop to copy the colors to the end of \"{row.Title}\".";
    }

    private void OnPalDrop(object s, DragEventArgs e)
    {
        e.Handled = true;
        if (!e.Data.GetDataPresent(DragFormat) || Ui.Up<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is not PaletteRow row || row.Palette.Key == _current) return;
        var colors = SelectedRows().Select(r => r.Color.Copy()).ToList();
        Ed.SetColors(row.Palette.Key, row.Palette.Colors.AddRange(colors));
        Status.Text = $"Copied {colors.Count} {(colors.Count == 1 ? "color" : "colors")} to the end of \"{row.Title}\".";
    }

    // ---------- other ----------

    private void OnSelection(object s, SelectionChangedEventArgs e)
    {
        if (_busy) return;
        if (((ColorList)s).SelectedItems.Count > 0) Activate((ColorList)s);
        Ed.EndMerge(); ShowEditor();
        if (_ruleChanged is { } id && !SelectedIds().Contains(id)) { _ruleChanged = null; if (RuleFilter) Dispatcher.BeginInvoke(RulesChanged); }
    }

    /// <summary>Makes a list the one the buttons and the editor work on. Only one list has a selection at a time.</summary>
    private void Activate(ColorList l)
    {
        if (l == Act) return;
        var old = Act;
        Act = l;
        Quiet(() => old.SelectedItems.Clear());
    }

    private void Quiet(Action a) { bool was = _busy; _busy = true; a(); _busy = was; }

    private void OnView(object s, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        bool g = AsGrid.IsChecked == true, twin = AsTwin.IsChecked == true;
        var ids = SelectedIds();
        Activate(ListA);
        ListA.ItemTemplate = ListB.ItemTemplate = (DataTemplate)Resources[g ? "GridTpl" : twin ? "TwinTpl" : "ListTpl"];
        ListA.ItemsPanel = (ItemsPanelTemplate)Resources[g ? "GridPanel" : "ListPanel"];
        TwinCol.Width = new GridLength(twin ? 1 : 0, twin ? GridUnitType.Star : GridUnitType.Pixel);
        ListB.Visibility = twin ? Visibility.Visible : Visibility.Collapsed;
        ShowEmpty(Cur);
        Select(ids);
        if (ListA.SelectedItem != null) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ListA.ScrollIntoView(ListA.SelectedItem));
    }

    private void OnUndo(object s, RoutedEventArgs e) { Status.Text = ""; Ed.Undo(); }
    private void OnRedo(object s, RoutedEventArgs e) { Status.Text = ""; Ed.Redo(); }

    private void OnKey(object s, KeyEventArgs e)
    {
        var none = new RoutedEventArgs();
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool inList = ListA.IsKeyboardFocusWithin || ListB.IsKeyboardFocusWithin;
        Action? a = (Keyboard.Modifiers, key) switch
        {
            (ModifierKeys.Control, Key.S) => () => Save(),
            (ModifierKeys.Control, Key.O) => OpenDialog,
            (ModifierKeys.Control, Key.F) => () => { FilterBox.Focus(); FilterBox.SelectAll(); },
            (ModifierKeys.None, Key.F1) => () => OnHelp(this, none),
            (ModifierKeys.Control, Key.Z) => () => OnUndo(this, none),
            (ModifierKeys.Control, Key.Y) or (ModifierKeys.Control | ModifierKeys.Shift, Key.Z) => () => OnRedo(this, none),
            (ModifierKeys.Control, Key.C) when inList => () => OnCopy(this, none),
            (ModifierKeys.Control, Key.X) when inList => () => OnCut(this, none),
            (ModifierKeys.Control, Key.V) when inList || Cur?.Colors.Count == 0 => () => OnPaste(this, none),
            (ModifierKeys.Control | ModifierKeys.Shift, Key.V) when inList => () => OnPasteOver(this, none),
            (ModifierKeys.Control | ModifierKeys.Alt, Key.V) when inList => () => OnPasteColor(this, none),
            (ModifierKeys.Shift, Key.Insert) when inList => () => OnInsertBelow(this, none),
            (ModifierKeys.None, Key.Delete) when inList => () => OnDelete(this, none),
            (ModifierKeys.None, Key.Insert) when inList => () => OnInsert(this, none),
            (ModifierKeys.None, Key.F2) when inList => () => { NameBox.Focus(); NameBox.SelectAll(); },
            (ModifierKeys.Alt, Key.Up) when inList => () => OnUp(this, none),
            (ModifierKeys.Alt, Key.Down) when inList => () => OnDown(this, none),
            _ => null,
        };
        if (a == null) return;
        e.Handled = true;
        a();
    }
}
