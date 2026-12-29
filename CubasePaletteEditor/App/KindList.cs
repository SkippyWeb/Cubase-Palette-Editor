using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Tick boxes for the kinds of track that get the color. Several can be on.</summary>
public sealed class KindList : Grid
{
    private static readonly (Kinds Value, string Text, string Tip)[] All =
    [
        (Kinds.Audio, "Audio", "Audio tracks"),
        (Kinds.Midi, "Instrument/MIDI", "MIDI tracks and instrument tracks. The list Media Type in the Project Logical Editor has only MIDI for both, so Cubase cannot tell them apart."),
        (Kinds.Group, "Group", "Group tracks"),
        (Kinds.Fx, "FX", "FX tracks. Cubase calls this type Effect."),
        (Kinds.Folder, "Folder", "Folder tracks"),
        (Kinds.Vca, "VCA", "VCA faders"),
        (Kinds.Marker, "Marker", "Marker tracks"),
        (Kinds.Chord, "Chord", "The chord track"),
        (Kinds.Tempo, "Tempo", "The tempo track"),
        (Kinds.Video, "Video", "Video tracks"),
        (Kinds.Arranger, "Arranger", "The arranger track"),
        (Kinds.Signature, "Signature", "The signature track"),
        (Kinds.Transpose, "Transpose", "The transpose track"),
        (Kinds.Automation, "Automation", "What Cubase calls Automation in the list Media Type"),
        (Kinds.Device, "Device", "What Cubase calls Device in the list Media Type"),
    ];
    private readonly List<CheckBox> _boxes = [];
    private bool _busy;
    public event Action? Changed;

    public KindList() : this("", 3) { }

    /// <summary>The suffix tells the lists apart for screen readers.</summary>
    public KindList(string suffix, int columns)
    {
        int rows = (All.Length + columns - 1) / columns; // filled from top to bottom, then to the right
        for (int i = 0; i < columns; i++) ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        for (int i = 0; i < rows; i++) RowDefinitions.Add(new() { Height = GridLength.Auto });
        foreach (var k in All)
        {
            var b = new CheckBox { Content = k.Text, ToolTip = k.Tip, MinWidth = 0, MinHeight = 0, Padding = new(6, 2, 0, 2), VerticalContentAlignment = VerticalAlignment.Center, Margin = new(0, 0, columns > 3 ? 26 : 9, 0), FontSize = columns > 3 ? 13 : 12 };
            AutomationProperties.SetName(b, k.Text + suffix);
            RoutedEventHandler on = (_, _) => { if (!_busy) Changed?.Invoke(); };
            b.Checked += on; b.Unchecked += on;
            SetColumn(b, _boxes.Count / rows); SetRow(b, _boxes.Count % rows);
            _boxes.Add(b); Children.Add(b);
        }
    }

    public Kinds Value
    {
        get => All.Where((_, i) => _boxes[i].IsChecked == true).Aggregate(Kinds.None, (a, k) => a | k.Value);
        set { _busy = true; for (int i = 0; i < All.Length; i++) _boxes[i].IsChecked = value.HasFlag(All[i].Value); _busy = false; }
    }

    public static string Text(Kinds v) => v == Kinds.All ? "all tracks" : string.Join(", ", All.Where(k => v.HasFlag(k.Value)).Select(k => k.Text));
}
