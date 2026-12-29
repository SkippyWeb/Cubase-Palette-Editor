using System.Collections.Immutable;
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
    private bool Matches(ColorEntry c) => Filter == "" || c.Name.Contains(Filter, StringComparison.CurrentCultureIgnoreCase);

    private void OnFilter(object s, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        Quiet(ShowRows);
        ShowEmpty(Cur);
        ShowEditor();
    }

    private void OnFilterClear(object s, RoutedEventArgs e)
    {
        FilterBox.Text = "";
        if (Act.SelectedItem != null) Act.ScrollIntoView(Act.SelectedItem);
    }

    private void OnFilterKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { OnFilterClear(s, e); e.Handled = true; }
        else if (e.Key is Key.Enter or Key.Down && _rows.Count > 0) { Act.SelectOnly(_rows[0]); e.Handled = true; }
    }

    private List<ColorEntry> Filtered => Filter == "" || Cur is not { } p ? [] : p.Colors.Where(Matches).ToList();
    private void OnCopyFiltered(object s, RoutedEventArgs e) => CopyColors(Filtered);
    private void OnFilteredToNew(object s, RoutedEventArgs e) => ToNewPalette(Filtered, "filtered");

    private void OnDeleteFiltered(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p || Filter == "" || _rows.Count == 0) return;
        var gone = p.Colors.Where(Matches).ToList();
        if (gone.Count == 0) return;
        var next = Ops.Delete(p.Colors, gone.Select(c => c.Id).ToHashSet());
        int moved = p.IsLibrary ? 0 : Ops.Shifts(p.Colors, next).Count;
        string text = $"All colors with \"{Filter}\" in their name are deleted from \"{p.DisplayName}\"."
            + (moved > 0 ? $"\n\n{Count(moved, "remaining color")} will move to another position. Tracks in existing projects that use these colors can get a different color." : "");
        if (Ask.Show(this, $"Delete {Count(gone.Count, "filtered color")}?", text, Preview(gone.Select(c => (c, $"{p.Colors.IndexOf(c) + 1}. {c.Name}")).ToList()), "Delete", "Cancel") < 0) return;
        FilterBox.Text = "";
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
        FilterBox.Text = "";
        Ed.Apply(list.Add(n));
        GoTo(n.Key);
        PalList.ScrollIntoView(PalList.SelectedItem);
        Status.Text = $"{(d.Move ? "Moved" : "Copied")} {Count(sel.Count, "color")} from \"{p.Name}\" to \"{n.Name}\".";
    }

    /// <summary>From the library to Cubase, or the other way round.</summary>
    private void OnMovePalette(object s, RoutedEventArgs e)
    {
        if (Cur is not { } p || !(p.IsLibrary ? _ws.PresetsPath != null : p.CanDelete)) return;
        string to = p.IsLibrary ? "Cubase track colors" : "My library", name = p.Name;
        bool Taken(string n) => Ed.Palettes.Any(o => o.Key != p.Key && o.IsLibrary != p.IsLibrary && o.Name == n);
        while (Taken(name))
        {
            string free = name;
            for (int i = 2; Taken(free); i++) free = $"{p.Name} {i}";
            if (Ask.Input(this, "This name is taken", $"{to} already has a palette called \"{name}\". Choose another name for the palette that you move.", free, "Move") is not { } t) return;
            if (CubaseXml.Clean(t) is { Length: > 0 } clean) name = clean;
        }
        FilterBox.Text = "";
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
            Ask.Show(this, "This name is taken", $"Cubase already has a color set called \"{p.Name}\". Rename this library palette first.", "OK", "Close");
            return;
        }
        string text = c16
            ? $"\"{p.Name}\" becomes the active color set in Cubase, instead of \"{old.Name}\"."
              + (old.IsPreset ? $" \"{old.Name}\" stays in the list." : $" The colors now in \"{old.Name}\" are replaced; the backup keeps them.")
              + (p.IsLibrary ? " A copy is added to your Cubase color sets; the library keeps its own." : "")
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
        FilterBox.Text = "";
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
    }

    private void OnOptions(object s, RoutedEventArgs e)
    {
        var d = new OptionsWindow(this, _options, _ws.DefaultBackupRoot);
        if (d.ShowDialog() != true || !Try(() => d.Result.Save(OptionsFile), "The options could not be saved")) return;
        UseOptions(d.Result);
        Status.Text = "Options saved.";
    }

    private HelpWindow? _help;
    private void OnHelp(object s, RoutedEventArgs e)
    {
        if (_help == null) { _help = new HelpWindow { Owner = this }; _help.Closed += (_, _) => _help = null; _help.Show(); }
        else _help.Activate();
    }
    private void OnAbout(object s, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}
