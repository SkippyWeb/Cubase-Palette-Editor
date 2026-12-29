using System.Text.Json;

namespace PaletteEditor.Core;

/// <summary>
/// The kinds of track that the Project Logical Editor can tell apart: its list Media Type (without Scale Event, which is not a track), plus folders.
/// That list has no Instrument: Cubase counts instrument tracks as MIDI. The names are stored in the file of the user.
/// </summary>
[Flags]
public enum Kinds
{
    None = 0, Audio = 1, Midi = 2, Group = 4, Fx = 8, Folder = 16,
    Vca = 32, Marker = 64, Chord = 128, Tempo = 256, Video = 512, Arranger = 1024, Signature = 2048, Transpose = 4096, Automation = 8192, Device = 16384,
    All = 32767, Other = All - 31, // Other: one tick box in an earlier version
    Standard = Audio | Midi,
}

/// <summary>Which tracks should get a color. It belongs to the name of the color, because Cubase looks the color up by name, so it counts for every palette with that name.</summary>
public sealed record TrackRule(string Color, bool Enabled, string Keywords, Kinds Apply = Kinds.Standard, bool InMacro = true)
{
    public IReadOnlyList<string> Words => Keywords.Split(',').Select(w => CubaseXml.Clean(w).Trim()).Where(w => w != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    /// <summary>Complete enough to make a preset of.</summary>
    public bool IsReady => Enabled && Words.Count > 0 && Apply != Kinds.None;
    /// <summary>What a color without a rule of its own shows.</summary>
    public static TrackRule For(string color, Kinds apply = Kinds.Standard) => new(color, false, color.Trim(), apply);
    public bool Matches(string track) => Words.Any(w => track.Contains(w, StringComparison.OrdinalIgnoreCase));
    public bool Overlaps(TrackRule o) => (Apply & o.Apply) != 0;
}

/// <summary>All rules and the name of the macro, kept in a file of the app itself.</summary>
public sealed class RuleBook(string path)
{
    public const string DefaultMacro = "CPE Color Tracks";
    private sealed record Stored(string? Color, bool Enabled, string? Keywords, string? Apply, bool? InMacro);
    private sealed record Book(string? MacroName, List<Stored>? Rules);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Dictionary<string, TrackRule> _rules = new(StringComparer.Ordinal);
    private string _macroName = DefaultMacro;
    public IEnumerable<TrackRule> All => _rules.Values;
    public bool IsDirty { get; private set; }
    /// <summary>From the options, for colors that have no rule yet.</summary>
    public Kinds DefaultKinds { get; set; } = Kinds.Standard;

    /// <summary>The name the user chose. Empty means: no macro.</summary>
    public string MacroName { get => _macroName; set { if (value != _macroName) { _macroName = value; IsDirty = true; } } }

    public TrackRule? Find(string color) => _rules.GetValueOrDefault(color);
    public TrackRule Get(string color) => Find(color) ?? TrackRule.For(color, DefaultKinds);

    public void Set(TrackRule r)
    {
        if (r == Get(r.Color)) return;
        _rules[r.Color] = r; IsDirty = true;
    }

    /// <summary>The new name gets the same rule. The old one stays, for other palettes and for undo.</summary>
    public void Renamed(string from, string to)
    {
        if (from == to || to.Trim() == "" || Find(from) is not { } r || Find(to) != null) return;
        Set(r with { Color = to, Keywords = r.Keywords.Trim() == from.Trim() ? to.Trim() : r.Keywords });
    }

    /// <summary>The first test version of 1.2 had a single choice, under other names.</summary>
    public static Kinds ReadKinds(string? s) => s switch
    {
        "Tracks" => Kinds.Audio | Kinds.Midi | Kinds.Other,
        "GroupChannels" => Kinds.Group,
        "FxChannels" => Kinds.Fx,
        "FolderChannels" => Kinds.Folder,
        _ => Enum.TryParse<Kinds>(s, out var k) ? k & Kinds.All : Kinds.Standard,
    };

    /// <summary>A damaged file is put aside instead of overwritten. Returns where it went, or null when all is well.</summary>
    public string? Load()
    {
        _rules.Clear(); _macroName = DefaultMacro; IsDirty = false;
        if (!File.Exists(path)) return null;
        try
        {
            string text = File.ReadAllText(path);
            var b = text.TrimStart().StartsWith('[') ? new Book(null, JsonSerializer.Deserialize<List<Stored>>(text)) : JsonSerializer.Deserialize<Book>(text);
            foreach (var r in b?.Rules ?? [])
                if (r is { Color: not null, Keywords: not null }) _rules[r.Color] = new(r.Color, r.Enabled, r.Keywords, ReadKinds(r.Apply), r.InMacro ?? true);
            _macroName = b?.MacroName ?? DefaultMacro;
            return null;
        }
        catch (JsonException)
        {
            _rules.Clear();
            File.Copy(path, path + ".damaged", true);
            return path + ".damaged";
        }
    }

    public void Save()
    {
        if (!IsDirty) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var rules = _rules.Values.OrderBy(r => r.Color, StringComparer.Ordinal).Select(r => new Stored(r.Color, r.Enabled, r.Keywords, r.Apply.ToString(), r.InMacro)).ToList();
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new Book(MacroName, rules), Json));
        File.Move(path + ".tmp", path, true);
        IsDirty = false;
    }
}
