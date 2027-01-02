using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using PaletteEditor.Core;

namespace PaletteEditor;

public static class Ui
{
    /// <summary>The Documents folder. CPE_DOCUMENTS puts another folder in its place, so tests stay away from the real files.</summary>
    public static readonly string Documents = Environment.GetEnvironmentVariable("CPE_DOCUMENTS") is { Length: > 0 } d ? d : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public static readonly Version Version = Updates.Parse(typeof(Ui).Assembly.GetName().Version!.ToString())!;
    public static Color Media(uint c) => Color.FromRgb(ColorMath.R(c), ColorMath.G(c), ColorMath.B(c));
    public static Brush Brush(uint c) { var b = new SolidColorBrush(Media(c)); b.Freeze(); return b; }
    public static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    /// <summary>A strip that previews a palette.</summary>
    public static DrawingBrush Strip(IReadOnlyList<ColorEntry> colors, int perRow = int.MaxValue)
    {
        var g = new DrawingGroup();
        int cols = Math.Max(1, Math.Min(perRow, colors.Count));
        using (var dc = g.Open())
            for (int i = 0; i < colors.Count; i++) dc.DrawRectangle(Brush(colors[i].Argb), null, new Rect(i % cols, i / cols, 1.02, 1.02));
        var b = new DrawingBrush(g) { Stretch = Stretch.Fill };
        b.Freeze();
        return b;
    }

    public static T? Up<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    public static T? Down<T>(DependencyObject d) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if ((c as T ?? Down<T>(c)) is { } hit) return hit;
        }
        return null;
    }
}

/// <summary>A row in the color list.</summary>
public sealed class Row(ColorEntry c, int index, int? savedIndex, (bool Preset, bool Macro) ple) : INotifyPropertyChanged
{
    public ColorEntry Color { get; private set; } = c;
    public int Index { get; private set; } = index;
    private int? _saved = savedIndex;
    private (bool Preset, bool Macro) _ple = ple;
    public event PropertyChangedEventHandler? PropertyChanged;

    public int Number => Index + 1;
    public string Name => Color.Name;
    public string Hex => ColorMath.Hex(Color.Argb);
    public string RgbText => $"{ColorMath.R(Color.Argb)}, {ColorMath.G(Color.Argb)}, {ColorMath.B(Color.Argb)}";
    public Brush Fill => Ui.Brush(Color.Argb);
    public Brush OnFill => ColorMath.IsLight(Color.Argb) ? Brushes.Black : Brushes.White;
    public string Moved => _saved is { } s && s != Index ? $"was {s + 1}" : "";
    public string InPle => _ple.Preset ? "✓" : "";
    public string InMacro => _ple.Macro ? "✓" : "";
    private string PleText => _ple.Preset ? _ple.Macro ? "PLE preset, in the macro" : "PLE preset, not in the macro" : "";
    public string MovedArrow => Moved == "" ? "" : "⇅";
    public string Tip => $"{Number}. {Name}\n{Hex}   RGB {RgbText}{(Moved == "" ? "" : $"\nPosition {_saved + 1} in the saved file")}{(PleText == "" ? "" : "\n" + PleText)}";

    public void Update(ColorEntry c, int index, int? saved, (bool Preset, bool Macro) ple)
    {
        if (ReferenceEquals(c, Color) && index == Index && saved == _saved && ple == _ple) return;
        Color = c; Index = index; _saved = saved; _ple = ple;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
    public override string ToString() => $"{Number}. {Name} {Hex}{(PleText == "" ? "" : ", " + PleText)}";
}

/// <summary>An entry in the palette list on the left.</summary>
public sealed class PaletteRow(Palette p, bool changed, bool factory)
{
    public Palette Palette => p;
    public string Title => p.Name;
    public Visibility Badge => p.IsActive ? Visibility.Visible : Visibility.Collapsed;
    public Brush Edge => p.IsActive ? Ui.Res("Live") : Brushes.Transparent;
    public FontWeight Weight => p.IsActive ? FontWeights.SemiBold : FontWeights.Normal;
    public string Sub => (p.IsBuiltIn ? $"Cubase's own set, {(factory ? "factory colors" : "edited")} · " : "") + $"{p.Colors.Count} color{(p.Colors.Count == 1 ? "" : "s")}{(changed ? " · changed" : "")}";
    public string Group => p.IsLibrary ? "Archive" : "Cubase palettes";
    public Brush Strip => Ui.Strip(p.Colors);
    public override string ToString() => $"{Title}, {(p.IsActive ? "Active in Cubase, " : "")}{Sub}";
}

/// <summary>Line that shows where dragged colors will land.</summary>
public sealed class DropLine(UIElement host) : Adorner(host)
{
    private Point _a, _b;
    public void Set(Point a, Point b) { _a = a; _b = b; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc) => dc.DrawLine(new Pen(Ui.Res("Warn"), 3), _a, _b);
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) => null;
}

/// <summary>ListBox whose plain click leaves the mouse free for dragging, while Shift+click still extends from the clicked row.</summary>
public sealed class ColorList : ListBox
{
    public void SelectOnly(object item)
    {
        SelectedItems.Clear();
        SelectedItem = item;
        AnchorItem = item;
        (ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus();
    }
}
