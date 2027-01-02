using System.Collections.Immutable;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Filter, dividers, adding several colors, and the actions on whole palettes.</summary>
public partial class MainWindow
{
    // ---------- filter ----------

    private string Filter => FilterBox.Text.Trim();
    private bool RuleFilter => FilterPle.SelectedIndex > 0 || FilterMacro.SelectedIndex > 0;
    private bool Filtering => Filter != "" || RuleFilter;
    private long? _ruleChanged; // the color whose preset was last ticked on or off in the panel

    private bool Matches(ColorEntry c)
    {
        if (Filter != "" && !c.Name.Contains(Filter, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (!RuleFilter) return true;
        if (c.IsDivider || c.Name.Trim() == "") return false; // these cannot have a preset
        var (preset, macro) = Ple(c);
        return (FilterPle.SelectedIndex <= 0 || preset == (FilterPle.SelectedIndex == 1)) && (FilterMacro.SelectedIndex <= 0 || macro == (FilterMacro.SelectedIndex == 1));
    }

    /// <summary>What the filter asks for, to use after "a color that".</summary>
    private string FilterText => string.Join(" and ", new[]
    {
        Filter == "" ? "" : $"has \"{Filter}\" in its name",
        FilterPle.SelectedIndex switch { 1 => "has a PLE preset", 2 => "has no PLE preset", _ => "" },
        FilterMacro.SelectedIndex switch { 1 => "is in the macro", 2 => "is not in the macro", _ => "" },
    }.Where(t => t != ""));

    private void ClearFilter() { FilterPle.SelectedIndex = FilterMacro.SelectedIndex = 0; FilterBox.Text = ""; }
    private void OnFilterRule(object s, SelectionChangedEventArgs e) => FilterChanged();

    private void OnFilter(object s, TextChangedEventArgs e) => FilterChanged();
    private void FilterChanged()
    {
        if (!IsLoaded) return;
        _ruleChanged = null;
        Quiet(ShowRows);
        ShowEmpty(Cur);
        ShowEditor();
    }

    private void OnFilterClear(object s, RoutedEventArgs e)
    {
        ClearFilter();
        if (Act.SelectedItem != null) Act.ScrollIntoView(Act.SelectedItem);
    }

    private void OnFilterKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { OnFilterClear(s, e); e.Handled = true; }
        else if (e.Key is Key.Enter or Key.Down && _rows.Count > 0) { Act.SelectOnly(_rows[0]); e.Handled = true; }
    }

    private List<ColorEntry> Filtered => Filtering ? _rows.Select(r => r.Color).ToList() : []; // exactly what is on the screen
    private void OnCopyFiltered(object s, RoutedEventArgs e) => CopyColors(Filtered);
    private void OnFilteredToNew(object s, RoutedEventArgs e) => ToNewPalette(Filtered, "filtered");

    private void OnDeleteFiltered(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p) return;
        var gone = Filtered;
        if (gone.Count == 0) return;
        var next = Ops.Delete(p.Colors, gone.Select(c => c.Id).ToHashSet());
        int moved = p.IsLibrary ? 0 : Ops.Shifts(p.Colors, next).Count;
        string text = $"Every color that {FilterText} is deleted from \"{p.DisplayName}\"."
            + (moved > 0 ? $"\n\n{Count(moved, "remaining color")} will move to another position. Tracks in existing projects that use these colors can get a different color." : "");
        if (Ask.Show(this, $"Delete {Count(gone.Count, "filtered color")}?", text, Preview(gone.Select(c => (c, $"{p.Colors.IndexOf(c) + 1}. {c.Name}")).ToList()), "Delete", "Cancel") < 0) return;
        ClearFilter();
        Ed.SetColors(p.Key, next);
        Status.Text = $"Deleted {Count(gone.Count, "color")}. Undo brings them back.";
    }

    // ---------- adding ----------

    private void OnDivider(object s, RoutedEventArgs e)
    {
        if (Cur is { } p) Insert(p, SelectedRows() is [var r, ..] ? r.Index : p.Colors.Count, [ColorEntry.Divider()], "Inserting a divider here");
    }

    private void OnSeries(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p) return;
        var sel = SelectedRows();
        var d = new SeriesWindow(this, sel.Count > 0 ? sel[0].Color.Argb : 0xFF5C8FD6, sel.Count > 0 ? sel[0] : null);
        if (d.ShowDialog() == true) Insert(p, d.Above && sel.Count > 0 ? sel[0].Index : p.Colors.Count, d.Build(), "Adding these colors here");
    }

    // ---------- whole palettes ----------

    private void OnToNewPalette(object s, RoutedEventArgs e)
    {
        ToNewPalette(SelectedRows().Select(r => r.Color).ToList(), "selected");
    }

    private void ToNewPalette(List<ColorEntry> sel, string what)
    {
        if (Cur is not { } p || sel.Count == 0) return;
        var d = new ToPaletteWindow(this, Ed.Palettes, sel, what, _ws.PresetsPath != null);
        if (d.ShowDialog() != true) return;
        var list = Ed.Palettes;
        if (d.Move)
        {
            var left = Ops.Delete(p.Colors, sel.Select(c => c.Id).ToHashSet());
            if (left.Count == 0) { Ask.Show(this, "A palette needs at least one color", $"Moving everything would leave \"{p.DisplayName}\" empty. Copy the colors instead, or leave one behind.", "OK", "Close"); return; }
            if (Confirm(p, left, "Moving these colors out") is not { } ok) return;
            list = list.Replace(p, p with { Colors = ok });
        }
        var n = new Palette(Guid.NewGuid(), CubaseXml.Clean(d.PaletteName), sel.Select(c => c.Copy()).ToImmutableList(), IsPreset: d.ToCubase);
        ClearFilter();
        Ed.Apply(list.Add(n));
        GoTo(n.Key);
        PalList.ScrollIntoView(PalList.SelectedItem);
        Status.Text = $"{(d.Move ? "Moved" : "Copied")} {Count(sel.Count, "color")} from \"{p.Name}\" to \"{n.Name}\".";
    }

    /// <summary>From the library to Cubase, or the other way round.</summary>
    private void OnMovePalette(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p || !(p.IsLibrary ? _ws.PresetsPath != null : p.CanDelete)) return;
        string to = p.IsLibrary ? "Cubase" : "the Archive", name = p.Name;
        bool Taken(string n) => Ed.Palettes.Any(o => o.Key != p.Key && o.IsLibrary != p.IsLibrary && o.Name == n);
        while (Taken(name))
        {
            string free = name;
            for (int i = 2; Taken(free); i++) free = $"{p.Name} {i}";
            if (Ask.Input(this, "This name is taken", $"{to} already has a palette called \"{name}\". Choose another name for the palette that you move.", free, "Move") is not { } t) return;
            if (CubaseXml.Clean(t) is { Length: > 0 } clean) name = clean;
        }
        ClearFilter();
        GoTo(_ws.MovePalette(p.Key, name));
        PalList.ScrollIntoView(PalList.SelectedItem);
        Status.Text = $"Moved \"{name}\" to {to}. Save to make it final.";
    }

    private void OnSetDefault(object s, RoutedEventArgs e)
    {
        if (Cur is not { SetKey: null } p || _ws.Default is not { } old) return;
        bool c16 = _ws.PresetsPath != null;
        if (c16 && p.IsLibrary && Ed.Palettes.Any(o => o.IsPreset && o.Name == p.Name))
        {
            Ask.Show(this, "This name is taken", $"Cubase already has a color set called \"{p.Name}\". Rename the palette in the Archive first.", "OK", "Close");
            return;
        }
        string text = c16
            ? $"\"{p.Name}\" becomes the active color set in Cubase, instead of \"{old.Name}\"."
              + (old.IsPreset ? $" \"{old.Name}\" stays in the list." : $" The colors now in \"{old.Name}\" are replaced; the backup keeps them.")
              + (p.IsLibrary ? " A copy is added to your Cubase color sets; the Archive keeps its own." : "")
            : $"The {Count(old.Colors.Count, "color")} in \"{old.Name}\" are replaced by those of \"{p.Name}\".";
        text += "\n\nTracks in existing projects can get a different color when another palette becomes active. Cubase tries to keep the same or a similar color, but does not always choose the right one. Save a copy of your project before you use it with the new palette.\n\nThe change takes effect when you save here and start Cubase again.";
        if (Ask.Show(this, $"Set \"{p.Name}\" as default?", text, "Set as default", "Cancel") < 0) return;
        GoTo(_ws.SetAsDefault(p.Key));
        Status.Text = $"\"{p.Name}\" is now the active palette. Save to pass it on to Cubase.";
    }

    private void OnFactoryReset(object s, RoutedEventArgs e)
    {
        if (Cur is not { } d || _ws.FactoryColors.Count == 0) return;
        var strip = new System.Windows.Shapes.Rectangle { Height = 22, RadiusX = 4, RadiusY = 4, Margin = new Thickness(0, 14, 0, 0), Fill = Ui.Strip(_ws.FactoryColors) };
        string effect = d.SetKey != null ? "This palette is active in Cubase, so tracks that use these colors can get a different color." : _ws.Default is { } active ? $"The active palette \"{active.Name}\" is not changed." : "";
        string text = $"The {Count(d.Colors.Count, "color")} in \"{d.Name}\", with their names, are replaced by the {_ws.FactoryColors.Count} standard Cubase colors. {effect}\n\nYou can undo this until you save. To keep the current colors, duplicate the palette first.";
        if (Ask.Show(this, $"Reset \"{d.Name}\" to the factory colors?", text, strip, "Factory reset", "Cancel") < 0) return;
        ClearFilter();
        _ws.FactoryReset(d.Key);
        GoTo(d.Key);
        Status.Text = $"\"{d.Name}\" has the standard Cubase colors again. Save to pass it on to Cubase.";
    }

    // ---------- options and help ----------

    private void UseOptions(Options o)
    {
        _options = o;
        _ws.BackupLocation = o.BackupFolder;
        ColorEntry.DividerStyle = (o.DividerText, o.DividerColor);
        _book.DefaultKinds = o.TrackKinds;
    }

    private void OnOptions(object s, RoutedEventArgs e)
    {
        var d = new OptionsWindow(this, _options, _ws.DefaultBackupRoot, _book.All, _ws.DefaultsPath, _ws.PresetsPath);
        if (d.ShowDialog() != true || !Try(() => d.Result.Save(OptionsFile), "The options could not be saved")) return;
        UseOptions(d.Result);
        foreach (var r in d.Rules) _book.Set(r);
        SaveRules();
        RulesChanged();
        CheckUpdates();
        Status.Text = d.RulesChanged ? "Options saved. To change the presets in Cubase as well, click PLE." : "Options saved.";
    }

    /// <summary>Shows a button at the top when GitHub has a newer version. Runs in the background and never complains.</summary>
    private async void CheckUpdates()
    {
        ShowUpdate();
        if (!_options.CheckUpdates) return;
        await Task.Run(_updates.Check);
        ShowUpdate();
    }

    private void ShowUpdate()
    {
        var v = _options.CheckUpdates ? _updates.Known : null;
        UpdateBtn.Visibility = v > Ui.Version ? Visibility.Visible : Visibility.Collapsed;
        if (v == null) return;
        UpdateText.Text = $"Version {Updates.Text(v)} available";
        System.Windows.Automation.AutomationProperties.SetName(UpdateBtn, UpdateText.Text);
        UpdateBtn.ToolTip = $"You have version {Updates.Text(Ui.Version)}. Click to open the download page.";
    }

    private void OnUpdate(object s, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(Updates.Page) { UseShellExecute = true });

    private HelpWindow? _help;
    private void OnHelp(object s, RoutedEventArgs e)
    {
        if (_help == null) { _help = new HelpWindow { Owner = this }; _help.Closed += (_, _) => _help = null; _help.Show(); }
        else _help.Activate();
    }
    private void OnAbout(object s, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}
