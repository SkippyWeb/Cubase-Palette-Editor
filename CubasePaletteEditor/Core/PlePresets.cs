using System.Text;
using System.Text.RegularExpressions;

namespace PaletteEditor.Core;

/// <summary>
/// Presets for the Project Logical Editor of Cubase: "if the track name contains one of these words, set this color".
/// A preset file holds the same thing twice, as XML and as a binary block; both are written here.
/// </summary>
public static class PlePresets
{
    /// <summary>Comment inside every preset. Only files with this comment are ever replaced or deleted.</summary>
    public const string Mark = "Made by Cubase Palette Editor";
    public const string Prefix = "CPE ";

    // Codes as Cubase writes them.
    private const int Open = 101, Close = 102, And = 103, Or = 104, Equal = 200, Unequal = 201, Contains = 210;
    private const int Folder = 0, Track = 1, Group = 11;
    /// <summary>The numbers of the list Media Type, read from Cubase 16.</summary>
    private static readonly (Kinds Kind, int Code)[] MediaTypes =
    [
        (Kinds.Audio, 0), (Kinds.Midi, 1), (Kinds.Automation, 2), (Kinds.Marker, 3), (Kinds.Transpose, 4), (Kinds.Arranger, 5), (Kinds.Tempo, 6),
        (Kinds.Signature, 7), (Kinds.Chord, 8), (Kinds.Video, 10), (Kinds.Group, Group), (Kinds.Fx, 12), (Kinds.Device, 13), (Kinds.Vca, 14),
    ];

    private abstract record Part;
    private sealed record Token(int Code) : Part;
    private sealed record Container(int Value) : Part;
    private sealed record Media(int Type, int Value) : Part;
    private sealed record Name(string Text) : Part;

    // ---------- what the preset says ----------

    /// <summary>
    /// Never more than two closing brackets in a row and never two opening ones, like the presets of Steinberg.
    /// The container is always there: without it, clips and other events would match as well.
    /// </summary>
    private static List<Part> Conditions(Kinds apply)
    {
        var chosen = MediaTypes.Where(m => apply.HasFlag(m.Kind)).ToList();
        var others = MediaTypes.Except(chosen).ToList();
        var tracks = new List<List<Part>>(); // alternatives
        if (others.Count < chosen.Count) // shorter to say what not
        {
            List<Part> t = [new Container(Track)];
            foreach (var m in others) t.AddRange([new Token(And), new Media(Unequal, m.Code)]);
            tracks.Add(t);
        }
        else foreach (var m in chosen) tracks.Add([new Container(Track), new Token(And), new Media(Equal, m.Code)]);

        if (!apply.HasFlag(Kinds.Folder))
        {
            if (tracks.Count == 1) return tracks[0];
            List<Part> r = [new Container(Track), new Token(And), new Token(Open)];
            for (int i = 0; i < tracks.Count; i++) { if (i > 0) r.Add(new Token(Or)); r.Add(tracks[i][2]); }
            return [.. r, new Token(Close)];
        }
        List<Part> all = [new Container(Folder)];
        foreach (var t in tracks) { all.Add(new Token(Or)); if (t.Count == 1) all.Add(t[0]); else all.AddRange([new Token(Open), .. t, new Token(Close)]); }
        return all;
    }

    private static List<Part> Whole(List<Part> kind, IReadOnlyList<string> words)
    {
        List<Part> all = [new Token(Open), .. kind, new Token(Close), new Token(And), new Token(Open)];
        for (int i = 0; i < words.Count; i++) { if (i > 0) all.Add(new Token(Or)); all.Add(new Name(words[i])); }
        all.Add(new Token(Close));
        return all;
    }

    public static string Build(TrackRule r) => Text(r.Color, Mark, Whole(Conditions(r.Apply), r.Words));

    /// <summary>The preset that was tried out in Cubase 16, for the tests.</summary>
    public static string Reference() => Text("BASS GUITAR", "Test preset made by CPE", Whole([new Container(Track), new Token(And), new Media(Unequal, Group)], ["Bass", "Sub"]));

    // ---------- XML ----------

    private static string Text(string color, string info, List<Part> parts)
    {
        var b = new StringBuilder();
        long id = 1000000000;
        string Id() => (id += 16).ToString();
        void L(int depth, string s) => b.Append(' ', depth * 3).Append(s).Append("\r\n");
        void I(int depth, string name, long v) => L(depth, $"<int name=\"{name}\" value=\"{v}\"/>");
        void Obj(int depth, string cls, string? name, Action body) { L(depth, $"<obj class=\"{cls}\"{(name == null ? "" : $" name=\"{name}\"")} ID=\"{Id()}\">"); body(); L(depth, "</obj>"); }
        void Str(int depth, string name, string v) => L(depth, $"<string name=\"{name}\" value=\"{CubaseXml.Esc(v)}\" wide=\"true\"/>");
        void Member(int depth, string name, params (string, long)[] v) { L(depth, $"<member name=\"{name}\">"); foreach (var (n, x) in v) I(depth + 1, n, x); L(depth, "</member>"); }
        void Items(string name, string type, string v) { L(2, $"<list name=\"{name}\" type=\"{type}\">"); for (int i = 0; i < 4; i++) L(3, $"<item value=\"{v}\"/>"); L(2, "</list>"); }

        L(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        L(0, "<Project_Logical_EditorPreset>");
        L(1, "<list name=\"Version\" type=\"list\">"); L(2, "<item>"); L(3, "<string name=\"AppName\" value=\"Cubase\"/>"); I(3, "AppVersion", 14); L(2, "</item>"); L(1, "</list>");
        L(1, "<member name=\"Attributes\">");
        I(2, "VersionMagic", 16384);
        Member(2, "ExpertSetting", ("Value", 1), ("Min", 0), ("Max", 1));
        L(2, "<member name=\"Info\">"); Str(3, "s", info); L(2, "</member>");
        L(2, "<list name=\"Actions\" type=\"obj\">");
        Obj(3, "leActionTargetColor", null, () =>
        {
            I(4, "Function", 312); I(4, "Type", 4014);
            Obj(4, "UStringValue", "Value1", () => Str(5, "String", color));
            Obj(4, "UFloatValue", "Value2", () => L(5, "<float name=\"Value\" value=\"0\"/>"));
        });
        L(2, "</list>");
        L(2, "<list name=\"Filter\" type=\"obj\">");
        foreach (var p in parts)
        {
            if (p is Token t) { Obj(3, "leToken", null, () => I(4, "Digit", t.Code)); continue; }
            var (cls, type, max) = Shape(p);
            Obj(3, cls, null, () =>
            {
                I(4, "Digit", 100); I(4, "Type", type); I(4, "DomainType", 0);
                if (p is Name n) Obj(4, "UStringValue", "Value1", () => Str(5, "String", n.Text));
                else Obj(4, ValueClass(p), "Value1", () => I(5, "Val", Value(p)));
                Obj(4, "LeUIntValue", "Value2", () => { I(5, "Min", 0); I(5, "Max", max); I(5, "Value", 0); });
            });
        }
        L(2, "</list>");
        L(2, "<member name=\"PostName\">"); L(3, "<string name=\"s\" value=\"\"/>"); L(2, "</member>");
        Member(2, "processType", ("Value", 1), ("Min", 0), ("Max", 8));
        Member(2, "Context", ("Value", 1), ("Min", 0), ("Max", 2));
        I(2, "VersionMagic12", 4608); I(2, "nPreProcessors", 4); I(2, "nPostProcessors", 4);
        foreach (var side in new[] { "pre", "post" }) { Items(side + "Category", "string", ""); Items(side + "Name", "string", ""); Items(side + "State", "int", "0"); }
        L(1, "</member>");
        L(1, "<bin name=\"Preset\">");
        foreach (var chunk in Convert.ToHexString(new Binary().Build(color, info, parts)).Chunk(64)) b.Append("\t\t").Append(chunk).Append("\r\n");
        L(1, "</bin>");
        L(0, "</Project_Logical_EditorPreset>");
        return b.ToString();
    }

    private static (string Class, int Type, int Max) Shape(Part p) => p switch
    {
        Container => ("leContainerTypeTarget", Equal, 255),
        Media m => ("leMediaTypeTarget", m.Type, m.Type == Equal ? 255 : int.MaxValue),
        _ => ("leNameTypeTarget", Contains, 1),
    };
    private static string ValueClass(Part p) => p is Container ? "LeContainerTypeValue" : "LeMediaTypeValue";
    private static int Value(Part p) => p is Container c ? c.Value : ((Media)p).Value;

    // ---------- binary block ----------

    /// <summary>Little endian. A class is written with its name the first time and after that as a reference to that place.</summary>
    private sealed class Binary
    {
        private readonly List<byte> _b = [];
        private readonly Dictionary<string, int> _seen = [];

        private void U32(uint v) => _b.AddRange(BitConverter.GetBytes(v));
        private void U32(int v) => U32((uint)v);
        private void U16(ushort v) => _b.AddRange(BitConverter.GetBytes(v));
        private void ClassName(uint mark, string n) { _seen[n] = _b.Count; U32(mark); U32(n.Length + 1); _b.AddRange(Encoding.ASCII.GetBytes(n)); _b.Add(0); U16(0); }
        private void Str(string s) { var u = Encoding.UTF8.GetBytes(s); U32(u.Length + 4); _b.AddRange(u); _b.AddRange([0, 0xEF, 0xBB, 0xBF]); }

        private void Obj(string cls, string[] bases, Action body)
        {
            if (_seen.TryGetValue(cls, out int at)) U32(0x80000000u | (uint)at);
            else
            {
                foreach (var x in bases) if (!_seen.ContainsKey(x)) ClassName(0xFFFFFFFE, x);
                ClassName(0xFFFFFFFF, cls);
            }
            int size = _b.Count;
            U32(0); body();
            var len = BitConverter.GetBytes((uint)(_b.Count - size - 4));
            for (int i = 0; i < 4; i++) _b[size + i] = len[i];
        }

        private void ListHead(int count) { U32(10); U16(1); U32(count); }

        public byte[] Build(string color, string info, List<Part> parts)
        {
            U32(0x4000); U32(1); Str(info);
            ListHead(1);
            Obj("leActionTargetColor", ["leActionBase", "CmObject"], () =>
            {
                U16(0); U32(312); U32(4014);
                Obj("UStringValue", ["UValue"], () => Str(color));
                Obj("UFloatValue", ["UValue"], () => U32(0));
            });
            ListHead(parts.Count);
            foreach (var p in parts)
            {
                if (p is Token t) { Obj("leToken", [], () => U32(t.Code)); continue; }
                var (cls, type, max) = Shape(p);
                Obj(cls, ["leConditionTarget", "leToken"], () =>
                {
                    U32(100); U32(type); U32(0);
                    if (p is Name n) Obj("UStringValue", ["UValue"], () => Str(n.Text));
                    else Obj(ValueClass(p), ["UIntValue", "UValue"], () => U32(Value(p)));
                    Obj("LeUIntValue", ["UIntValue", "UValue"], () => { U32(0); U32(max); U32(0); });
                });
            }
            // No second comment, "Transform", and no pre- or post-commands.
            _b.AddRange(Convert.FromHexString("00000000010000000100000000000000001100000000000000000000"));
            return _b.ToArray();
        }
    }

    // ---------- files ----------

    /// <summary>File names for the presets, which are also the names Cubase shows. Always the same for the same set of colors.</summary>
    public static Dictionary<string, string> FileNames(IEnumerable<string> colors)
    {
        var r = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in colors.Distinct().OrderBy(c => c, StringComparer.Ordinal))
        {
            string clean = new(c.Select(ch => ch < ' ' || "\\/:*?\"<>|".Contains(ch) ? '-' : ch).ToArray());
            clean = Prefix + Regex.Replace(clean, @"\s+", " ").Trim().TrimEnd('.', ' ');
            if (clean.Length > 100) clean = clean[..100].TrimEnd();
            string free = clean;
            for (int i = 2; !used.Add(free); i++) free = $"{clean} ({i})";
            r[c] = free;
        }
        return r;
    }

    // A macro has its own presets, so that a change for one macro never reaches another. Their names end with the code of that macro: "CPE DRUM (K7QF)".
    private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ", CodeDigits = "23456789"; // no I, O, 0 and 1: too much alike

    /// <summary>Always both letters and digits, so a normal word between brackets is no code.</summary>
    public static string? CodeOf(string preset) =>
        Regex.Match(preset, @" \(([A-HJ-NP-Z2-9]{4})\)$") is { Success: true } m && m.Groups[1].Value is var c && c.Any(char.IsDigit) && c.Any(char.IsLetter) ? c : null;

    /// <summary>
    /// The code for the presets of a macro. A macro that exists keeps its code, unless another macro (a copy, or one in another version of Cubase) runs presets with that code too.
    /// </summary>
    public static string CodeFor(string file, string macro, IReadOnlyList<MacroUse> all, IEnumerable<string> existing)
    {
        bool Self(MacroUse m) => m.File == file && m.Name == macro;
        var now = all.FirstOrDefault(Self)?.Steps.Select(CodeOf).Distinct().ToList();
        if (now is [{ } code] && !all.Any(m => !Self(m) && m.Steps.Any(s => CodeOf(s) == code))) return code;
        var taken = existing.Concat(all.SelectMany(m => m.Steps)).Select(CodeOf).ToHashSet();
        while (true)
        {
            var c = new[] { Pick(CodeLetters), Pick(CodeDigits), Pick(CodeLetters + CodeDigits), Pick(CodeLetters + CodeDigits) };
            Random.Shared.Shuffle(c);
            if (!taken.Contains(new string(c))) return new string(c);
        }
        static char Pick(string from) => from[Random.Shared.Next(from.Length)];
    }

    /// <summary>File names for the presets, by color. Those in the macro get its code.</summary>
    public static Dictionary<string, string> FileNames(IEnumerable<string> colors, string? code, IReadOnlySet<string> inMacro) =>
        FileNames(colors).ToDictionary(n => n.Key, n => code != null && inMacro.Contains(n.Key) ? $"{n.Value} ({code})" : n.Value);

    /// <summary>All preset files of this app in the folder.</summary>
    public static List<string> Existing(string folder) =>
        !Directory.Exists(folder) ? [] : Directory.GetFiles(folder, "*.xml").Where(f => IsOurs(File.ReadAllText(f))).Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase).ToList();

    public sealed record Result(IReadOnlyList<string> New, IReadOnlyList<string> Updated, IReadOnlyList<string> NotOurs, IReadOnlyList<string> Locked, int Unchanged);

    /// <summary>
    /// Writes a preset for every rule that is on and has a color in <paramref name="known"/>.
    /// Presets in <paramref name="inUse"/> belong to other macros. They never change: they are reported in Locked.
    /// </summary>
    public static Result Write(string folder, IReadOnlyCollection<TrackRule> rules, IReadOnlySet<string> known, IReadOnlyDictionary<string, string>? names = null, IReadOnlySet<string>? inUse = null)
    {
        names ??= FileNames(rules.Select(r => r.Color));
        List<string> made = [], updated = [], foreign = [], locked = [];
        int same = 0;
        var make = rules.Where(r => r.IsReady && known.Contains(r.Color)).ToList();
        if (make.Count > 0) Directory.CreateDirectory(folder);
        foreach (var r in make)
        {
            string name = names[r.Color], file = Path.Combine(folder, name + ".xml"), text = Build(r);
            string? old = File.Exists(file) ? File.ReadAllText(file) : null;
            if (old == text) { same++; continue; }
            if (old != null && !IsOurs(old)) { foreign.Add(name); continue; }
            if (old != null && inUse?.Contains(name) == true) { locked.Add(name); continue; }
            File.WriteAllText(file + ".tmp", text, new UTF8Encoding(false));
            File.Move(file + ".tmp", file, true);
            (old == null ? made : updated).Add(name);
        }
        return new(made, updated, foreign, locked, same);
    }

    /// <summary>
    /// Removes the presets that are no longer wanted: those without a code of rules that are off, and those with the code of the macro that are not among its steps.
    /// Presets in <paramref name="inUse"/> are kept: another macro would lose a step without them.
    /// Presets without a code of colors that are not in the open palettes stay as they are: they may belong to another version of Cubase.
    /// </summary>
    public static (List<string> Removed, List<string> Kept) RemoveOld(string folder, IReadOnlyCollection<TrackRule> rules, string? code = null, IReadOnlyList<string>? steps = null, IReadOnlySet<string>? inUse = null)
    {
        var plain = FileNames(rules.Select(r => r.Color));
        var off = rules.Where(r => !r.Enabled).Select(r => plain[r.Color]).ToHashSet();
        List<string> removed = [], kept = [];
        foreach (string name in Existing(folder))
        {
            if (!off.Contains(name) && (code == null || CodeOf(name) != code || steps?.Contains(name) != false)) continue;
            if (inUse?.Contains(name) == true) { kept.Add(name); continue; }
            File.Delete(Path.Combine(folder, name + ".xml"));
            removed.Add(name);
        }
        return (removed, kept);
    }

    /// <summary>Presets that have the same code and are used by the same macros. Nothing in UsedBy: they can be removed.</summary>
    public sealed record Set(string? Code, IReadOnlyList<string> Presets, IReadOnlyList<string> UsedBy);

    /// <summary>Uses: what runs a preset, with the text to show for it.</summary>
    public static List<Set> Sets(string folder, IEnumerable<(string Preset, string By)> uses)
    {
        var by = uses.Distinct().ToLookup(u => u.Preset, u => u.By, StringComparer.OrdinalIgnoreCase);
        return Existing(folder).GroupBy(n => (Code: CodeOf(n), By: string.Join("\n", by[n])))
            .Select(g => new Set(g.Key.Code, g.ToList(), by[g.First()].ToList()))
            .OrderBy(s => s.UsedBy.Count > 0).ThenBy(s => s.Code, StringComparer.Ordinal).ToList();
    }

    private static bool IsOurs(string text) => text.Contains($"value=\"{Mark}\"");

    // ---------- checks ----------

    /// <summary>Tracks that match <paramref name="r"/> through Word also match the other rule through OtherWord. Mutual: the other way round as well.</summary>
    public sealed record Clash(TrackRule Other, string Word, string OtherWord, bool Mutual);

    public static List<Clash> Clashes(TrackRule r, IEnumerable<TrackRule> all)
    {
        static (string, string)? Hit(TrackRule a, TrackRule b) => a.Words.SelectMany(x => b.Words.Where(y => x.Contains(y, StringComparison.OrdinalIgnoreCase)).Select(y => ((string, string)?)(x, y))).FirstOrDefault();
        var list = new List<Clash>();
        foreach (var o in all.Where(o => o.Enabled && o.Color != r.Color && o.Overlaps(r)))
            if (Hit(r, o) is { } h) list.Add(new(o, h.Item1, h.Item2, Hit(o, r) != null));
        return list;
    }

    /// <summary>The order in the macro: the last preset that matches decides the color, so the most specific one goes last. Otherwise the order stays.</summary>
    public static List<TrackRule> MacroOrder(IReadOnlyList<TrackRule> rules)
    {
        var after = rules.ToDictionary(r => r.Color, r => Clashes(r, rules).Where(c => !c.Mutual).Select(c => c.Other.Color).ToHashSet());
        var left = rules.ToList();
        var order = new List<TrackRule>();
        while (left.Count > 0)
        {
            var next = left.Find(r => !left.Any(o => after[r.Color].Contains(o.Color))) ?? left[0]; // a circle has no right order
            order.Add(next); left.Remove(next);
        }
        return order;
    }
}
