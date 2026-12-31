using System.IO;
using System.Windows;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>The panel below the color values: keywords for the preset of the selected color. Kept apart from the palettes, so Save and Undo have nothing to do with it.</summary>
public partial class MainWindow
{
    private readonly RuleBook _book = new(Path.Combine(Home, "TrackRules.json"));
    private string? _ruleColor;                 // the color the panel shows
    private (long Id, string Name)? _renaming;  // the color in the name box, with its name before typing

    private void InitRules()
    {
        RuleKind.Changed += OnRuleKind;
        NameBox.GotKeyboardFocus += (_, _) => { if (_renaming == null && SelectedRows() is [var r]) _renaming = (r.Color.Id, r.Name); };
        NameBox.LostKeyboardFocus += (_, _) => EndRename();
        RuleWords.GotKeyboardFocus += (_, _) => RuleWords.SelectAll();
        RuleWords.LostKeyboardFocus += (_, _) => { SaveRules(); ShowRule(); };
        Loaded += (_, _) =>
        {
            string? aside = null;
            if (Try(() => aside = _book.Load(), "The keywords for PLE presets could not be read") && aside != null)
                Ask.Show(this, "The keywords for PLE presets are damaged", $"The app starts without keywords. The damaged file is kept as:\n{aside}", "OK", "Close");
            RulesChanged();
        };
    }

    private bool SaveRules() => Try(_book.Save, "The keywords for PLE presets could not be saved");

    /// <summary>The keywords go along with a new name, but only once the name is complete.</summary>
    private void EndRename()
    {
        if (_renaming is not { } was) return;
        _renaming = null;
        if (Ed.Palettes.SelectMany(p => p.Colors).FirstOrDefault(c => c.Id == was.Id) is { } c && c.Name != was.Name && !c.IsDivider) { _book.Renamed(was.Name, c.Name); SaveRules(); }
        RulesChanged();
    }

    /// <summary>What the columns PLE and Macro show.</summary>
    private (bool Preset, bool Macro) Ple(ColorEntry c) => !c.IsDivider && _book.Find(c.Name) is { Enabled: true } r ? (true, r.InMacro) : default;

    private void RulesChanged()
    {
        Quiet(ShowRows);
        ShowEmpty(Cur);
        ShowEditor();
    }

    private void ShowRule()
    {
        bool busy = _busy; _busy = true;
        var c = SelectedRows() is [var r] && !r.Color.IsDivider && r.Name.Trim() != "" ? r.Color : null;
        string? name = c == null ? null : _renaming is { } x && x.Id == c.Id ? x.Name : c.Name;
        bool other = name != _ruleColor;
        _ruleColor = name;
        RulePanel.IsEnabled = name != null;
        var rule = name == null ? null : _book.Get(name);
        RuleOn.IsChecked = rule?.Enabled == true;
        if (other || !RuleWords.IsKeyboardFocused) RuleWords.Text = rule?.Keywords ?? "";
        RuleKind.Value = rule?.Apply ?? Kinds.None;
        RuleMacro.IsChecked = rule is { Enabled: true, InMacro: true };
        RuleMacro.IsEnabled = rule?.Enabled == true;
        _busy = busy;
    }

    private void StoreRule()
    {
        if (_busy || _ruleColor == null) return;
        _book.Set(new TrackRule(_ruleColor, RuleOn.IsChecked == true, RuleWords.Text, RuleKind.Value, _book.Get(_ruleColor) is { Enabled: false } off ? off.InMacro : RuleMacro.IsChecked == true)); // while the preset is off, the box is empty
    }
    private void OnRuleWords(object s, TextChangedEventArgs e) => StoreRule();
    private void OnRuleOn(object s, RoutedEventArgs e)
    {
        if (_busy || _ruleColor == null) return;
        StoreRule(); SaveRules();
        _ruleChanged = SelectedRows() is [var r] ? r.Color.Id : null;
        RulesChanged();
    }
    private void OnRuleKind() { if (_busy || _ruleColor == null) return; StoreRule(); SaveRules(); }

    private void OnPle(object s, RoutedEventArgs e)
    {
        EndRename();
        var colors = new[] { Cur, _ws.Default }.OfType<Palette>().Concat(Ed.Palettes).SelectMany(p => p.Colors).Where(c => !c.IsDivider && c.Name.Trim() != "").ToList();
        // Tests use their own folder instead of the real settings of all versions.
        _ws.VersionsRoot = Environment.GetEnvironmentVariable("CPE_DOCUMENTS") is { Length: > 0 } ? Path.GetDirectoryName(Path.GetDirectoryName(_ws.DefaultsPath)) : SettingsRoot;
        new PleWindow(this, _book, colors, _ws, RunningCubase, () => RunningNames().FirstOrDefault()).ShowDialog();
        SaveRules();
        RulesChanged();
    }
}
