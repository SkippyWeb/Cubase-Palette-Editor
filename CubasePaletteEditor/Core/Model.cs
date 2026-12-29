using System.Collections.Immutable;

namespace PaletteEditor.Core;

/// <summary>One color. Id follows the color around inside the app so position shifts can be detected; it is never written to a file.</summary>
public sealed record ColorEntry(long Id, uint Argb, string Name, string Extra = "")
{
    private static long _next;
    public static ColorEntry New(uint argb, string name, string extra = "") => new(Interlocked.Increment(ref _next), argb, name, extra);
    public ColorEntry Copy() => New(Argb, Name, Extra);
    public bool SameContent(ColorEntry o) => Argb == o.Argb && Name == o.Name;
    /// <summary>Rows such as "--------" that only serve as visual separators in Cubase's color list.</summary>
    public const string DefaultDividerText = "---------------";
    public const uint DefaultDividerColor = 0xFF000000;
    /// <summary>What new dividers look like; set from the options.</summary>
    public static (string Text, uint Argb) DividerStyle { get; set; } = (DefaultDividerText, DefaultDividerColor);
    public static ColorEntry Divider() => New(DividerStyle.Argb, DividerStyle.Text);
    /// <summary>Dashes in any color, or exactly what the options say a divider looks like.</summary>
    public bool IsDivider => Name.Trim().Length >= 3 && Name.Trim().All(ch => ch is '-' or '_' or '=') || (Name, Argb) == DividerStyle;
}

/// <summary>
/// SetKey: which UColorSet in Defaults.xml holds it. PresetKey: which color set in RAMPresets.xml holds it (its name when loaded).
/// Both are filled for the default set, which Cubase 16 stores in both files. Neither: it lives in the app's own library, or is new.
/// </summary>
public sealed record Palette(Guid Key, string Name, ImmutableList<ColorEntry> Colors, string? SetKey = null, string? PresetKey = null, bool IsPreset = false)
{
    public bool IsLibrary => SetKey == null && !IsPreset;
    public bool CanRename => IsLibrary || (IsPreset && PresetKey != "Default");
    public bool CanDelete => IsLibrary || (IsPreset && SetKey == null && PresetKey != "Default");
    /// <summary>The set Cubase 16 ships with. It is named "Default", which does not mean that it is the active one.</summary>
    public bool IsBuiltIn => IsPreset && PresetKey == "Default";
    public bool IsActive => IsPreset && SetKey != null;
    /// <summary>For titles and messages. Never use this as the name of something new.</summary>
    public string DisplayName => IsActive ? $"{Name} (active in Cubase)" : Name;
    /// <summary>Same content and same role, so nothing to save.</summary>
    public bool SameAs(Palette o) => Name == o.Name && SetKey == o.SetKey && IsPreset == o.IsPreset && SameColors(o.Colors);
    public bool SameColors(IReadOnlyList<ColorEntry> o) => Colors.Count == o.Count && Colors.Zip(o).All(p => p.First.SameContent(p.Second));
}

public sealed record Shift(ColorEntry Color, int From, int To);

/// <summary>Pure list operations. Indices are zero-based.</summary>
public static class Ops
{
    public static ImmutableList<ColorEntry> Insert(ImmutableList<ColorEntry> l, int at, IEnumerable<ColorEntry> add) =>
        l.InsertRange(Math.Clamp(at, 0, l.Count), add);

    public static ImmutableList<ColorEntry> Delete(ImmutableList<ColorEntry> l, ISet<long> ids) => l.RemoveAll(c => ids.Contains(c.Id));

    /// <summary>Moves the colors, kept in list order, so they land in front of what is now at index <paramref name="before"/>.</summary>
    public static ImmutableList<ColorEntry> Move(ImmutableList<ColorEntry> l, ISet<long> ids, int before)
    {
        before = Math.Clamp(before, 0, l.Count);
        var moving = l.Where(c => ids.Contains(c.Id)).ToList();
        int at = before - l.Take(before).Count(c => ids.Contains(c.Id));
        return l.RemoveAll(c => ids.Contains(c.Id)).InsertRange(at, moving);
    }

    /// <summary>Overwrites colors in place, so nothing shifts. Colors past the end are appended.</summary>
    public static ImmutableList<ColorEntry> PasteOver(ImmutableList<ColorEntry> l, int at, IReadOnlyList<ColorEntry> src, bool withNames = true)
    {
        var b = l.ToBuilder();
        for (int i = 0; i < src.Count; i++)
        {
            if (at + i < b.Count) b[at + i] = b[at + i] with { Argb = src[i].Argb, Name = withNames ? src[i].Name : b[at + i].Name };
            else b.Add(src[i].Copy());
        }
        return b.ToImmutable();
    }

    /// <summary>Gives existing colors a new color and leaves their names alone. One color goes to every chosen row; several go from the first chosen row on, up to the end of the list.</summary>
    public static ImmutableList<ColorEntry> PasteColors(ImmutableList<ColorEntry> l, ISet<long> ids, IReadOnlyList<ColorEntry> src)
    {
        int at = l.FindIndex(c => ids.Contains(c.Id));
        if (at < 0 || src.Count == 0) return l;
        return src.Count == 1
            ? l.Select(c => ids.Contains(c.Id) ? c with { Argb = src[0].Argb } : c).ToImmutableList()
            : PasteOver(l, at, src.Take(l.Count - at).ToList(), false);
    }

    /// <summary>Recolors a list but leaves names, positions and divider rows alone.</summary>
    public static ImmutableList<ColorEntry> Recolor(ImmutableList<ColorEntry> l, IReadOnlyList<uint> colors)
    {
        int n = 0;
        return l.Select(c => c.IsDivider || n >= colors.Count ? c : c with { Argb = colors[n++] }).ToImmutableList();
    }

    /// <summary>Turns the chosen colors into an even gradient from the first to the last.</summary>
    public static ImmutableList<ColorEntry> Blend(ImmutableList<ColorEntry> l, ISet<long> ids)
    {
        var idx = Enumerable.Range(0, l.Count).Where(i => ids.Contains(l[i].Id) && !l[i].IsDivider).ToList();
        if (idx.Count < 3) return l;
        uint a = l[idx[0]].Argb, z = l[idx[^1]].Argb;
        var b = l.ToBuilder();
        for (int i = 1; i < idx.Count - 1; i++) b[idx[i]] = b[idx[i]] with { Argb = ColorMath.Mix(a, z, i / (double)(idx.Count - 1)) };
        return b.ToImmutable();
    }

    /// <summary>Even steps from one color to another.</summary>
    public static List<uint> Gradient(uint from, uint to, int count) =>
        Enumerable.Range(0, count).Select(i => count == 1 ? from : ColorMath.Mix(from, to, i / (double)(count - 1))).ToList();

    /// <summary>Shades of one color, dark to light. Spread 0..1 says how far they lie apart.</summary>
    public static List<uint> Shades(uint color, int count, double spread)
    {
        if (count == 1) return [color];
        var c = ColorMath.ToOklab(color);
        // Slide the range instead of cutting it off, so very dark and very light colors still give different shades.
        double half = 0.02 + 0.23 * Math.Clamp(spread, 0, 1), mid = Math.Clamp(c.L, 0.12 + half, 0.98 - half);
        return Enumerable.Range(0, count).Select(i => ColorMath.FromOklab(mid - half + 2 * half * i / (count - 1), c.A, c.B)).ToList();
    }

    /// <summary>Colors that exist in both lists but sit at another position.</summary>
    public static List<Shift> Shifts(IReadOnlyList<ColorEntry> before, IReadOnlyList<ColorEntry> after)
    {
        var old = new Dictionary<long, int>();
        for (int i = 0; i < before.Count; i++) old[before[i].Id] = i;
        var r = new List<Shift>();
        for (int i = 0; i < after.Count; i++)
            if (old.TryGetValue(after[i].Id, out int o) && o != i) r.Add(new Shift(after[i], o, i));
        return r;
    }
}

/// <summary>Everything that is being edited, with undo/redo.</summary>
public sealed class Editor
{
    private readonly Stack<ImmutableList<Palette>> _undo = new(), _redo = new();
    private string? _mergeKey;
    public ImmutableList<Palette> Palettes { get; private set; } = [];
    /// <summary>State at the last load or save.</summary>
    public ImmutableList<Palette> Saved { get; private set; } = [];
    public event Action? Changed;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool IsDirty => !ReferenceEquals(Palettes, Saved) && !Same(Palettes, Saved);

    private static bool Same(ImmutableList<Palette> a, ImmutableList<Palette> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Key == p.Second.Key && p.First.SameAs(p.Second));

    public void Load(IEnumerable<Palette> p)
    {
        Palettes = Saved = p.ToImmutableList();
        _undo.Clear(); _redo.Clear(); _mergeKey = null;
        Changed?.Invoke();
    }

    /// <summary>After saving, everything on screen is the new reference for shifts. Undo history starts over, since it refers to the old file.</summary>
    public void MarkSaved(IEnumerable<Palette> p) => Load(p);

    public Palette? Find(Guid key) => Palettes.Find(p => p.Key == key);
    public Palette? FindSaved(Guid key) => Saved.Find(p => p.Key == key);

    /// <summary>Edits sharing a merge key (dragging the picker, typing a name) become one undo step.</summary>
    public void Apply(ImmutableList<Palette> next, string? mergeKey = null)
    {
        if (ReferenceEquals(next, Palettes)) return;
        if (mergeKey == null || mergeKey != _mergeKey) _undo.Push(Palettes);
        _mergeKey = mergeKey;
        _redo.Clear();
        Palettes = next;
        Changed?.Invoke();
    }

    public void SetColors(Guid key, ImmutableList<ColorEntry> colors, string? mergeKey = null)
    {
        var p = Find(key);
        if (p == null || ReferenceEquals(p.Colors, colors)) return;
        Apply(Palettes.Replace(p, p with { Colors = colors }), mergeKey);
    }

    public void EndMerge() => _mergeKey = null;

    public void Undo() { if (CanUndo) Step(_undo, _redo); }
    public void Redo() { if (CanRedo) Step(_redo, _undo); }
    private void Step(Stack<ImmutableList<Palette>> from, Stack<ImmutableList<Palette>> to)
    {
        to.Push(Palettes);
        Palettes = from.Pop();
        _mergeKey = null;
        Changed?.Invoke();
    }
}
