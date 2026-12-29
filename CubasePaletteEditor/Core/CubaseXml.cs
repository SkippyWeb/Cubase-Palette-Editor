using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PaletteEditor.Core;

/// <summary>An element with its exact location in the text, so edits can replace just the color lists and leave every other byte alone.</summary>
public sealed class XNode2(string tag, string attrs, int start, int innerStart, XNode2? parent)
{
    private static readonly Regex Attr = new(@"([\w:.-]+)\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.Compiled);
    public string Tag { get; } = tag;
    public int Start { get; } = start;
    public int InnerStart { get; } = innerStart;
    public int InnerEnd { get; internal set; }
    public int End { get; internal set; }
    public bool SelfClosed { get; internal set; }
    public XNode2? Parent { get; } = parent;
    public List<XNode2> Children { get; } = [];

    public string? this[string name]
    {
        get
        {
            foreach (Match m in Attr.Matches(attrs))
                if (m.Groups[1].Value == name) return WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
            return null;
        }
    }
    public XNode2? Child(string tag, string name) => Children.Find(c => c.Tag == tag && c["name"] == name);
    public IEnumerable<XNode2> Descendants()
    {
        foreach (var c in Children) { yield return c; foreach (var d in c.Descendants()) yield return d; }
    }
}

public static class CubaseXml
{
    private static readonly Regex Token = new(
        @"<!--.*?-->|<\?.*?\?>|<!\[CDATA\[.*?\]\]>|<(?<close>/?)(?<tag>[\w:.-]+)(?<attrs>(?:\s+[\w:.-]+\s*=\s*(?:""[^""]*""|'[^']*'))*)\s*(?<self>/?)>",
        RegexOptions.Compiled | RegexOptions.Singleline);

    public static XNode2 Parse(string text)
    {
        var root = new XNode2("", "", 0, 0, null);
        var cur = root;
        foreach (Match m in Token.Matches(text))
        {
            if (!m.Groups["tag"].Success) continue;
            string tag = m.Groups["tag"].Value;
            if (m.Groups["close"].Length > 0)
            {
                if (cur.Parent == null || cur.Tag != tag) throw new InvalidDataException($"The XML is damaged: unexpected </{tag}>.");
                cur.InnerEnd = m.Index; cur.End = m.Index + m.Length;
                cur = cur.Parent;
                continue;
            }
            var n = new XNode2(tag, m.Groups["attrs"].Value, m.Index, m.Index + m.Length, cur);
            cur.Children.Add(n);
            if (m.Groups["self"].Length > 0) { n.SelfClosed = true; n.InnerEnd = n.End = m.Index + m.Length; }
            else cur = n;
        }
        if (cur != root) throw new InvalidDataException($"The XML is damaged: <{cur.Tag}> is never closed.");
        return root;
    }

    // ---------- reading ----------

    public sealed record SetInfo(string Key, XNode2 Obj, XNode2 List, ImmutableList<ColorEntry> Colors);

    /// <summary>All color sets in Defaults.xml, in file order.</summary>
    public static List<SetInfo> ReadSets(string text, XNode2 root)
    {
        var used = new HashSet<string>();
        var r = new List<SetInfo>();
        foreach (var o in root.Descendants().Where(n => n.Tag == "obj" && n["class"] == "UColorSet"))
            if (o.Child("list", "Set") is { } list)
                r.Add(new SetInfo(Unique(o.Child("string", "SetName")?["value"] ?? o["name"] ?? "Colors", used), o, list, ReadColors(text, list)));
        return r;
    }

    /// <summary>The Cubase 16 color sets in RAMPresets.xml. Position in the list is what DefaultPresetIndex counts.</summary>
    public static List<SetInfo> ReadPresets(string text, XNode2 root)
    {
        var used = new HashSet<string>();
        var r = new List<SetInfo>();
        foreach (var p in PresetList(root)?.Children ?? [])
            if (p.Children.Find(c => c["class"] == "UColorSet")?.Child("list", "Set") is { } list)
                r.Add(new SetInfo(Unique(p.Child("string", "Name")?["value"] ?? "Unnamed", used), p, list, ReadColors(text, list)));
        return r;
    }

    private static string Unique(string name, HashSet<string> used)
    {
        string k = name;
        for (int i = 2; !used.Add(k); i++) k = $"{name} ({i})";
        return k;
    }

    private static XNode2? PresetList(XNode2 root) =>
        root.Descendants().FirstOrDefault(n => n.Tag == "item" && n.Child("string", "ID")?["value"] == "ColorSetPresets")?.Child("list", "Items");

    private static XNode2? IndexNode(XNode2 root) =>
        root.Descendants().FirstOrDefault(n => n.Tag == "int" && n["name"] == "DefaultPresetIndex" && n.Parent!.Child("obj", "Event Colors") != null);

    public static int? DefaultPresetIndex(XNode2 root) => int.TryParse(IndexNode(root)?["value"], out int i) ? i : null;

    private static ImmutableList<ColorEntry> ReadColors(string text, XNode2 list) => list.Children.Where(c => c.Tag == "item").Select((it, i) =>
    {
        var name = it.Child("string", "Name"); var color = it.Child("int", "Color");
        // Cubase stores ARGB as a number, written signed or unsigned depending on the version.
        uint argb = long.TryParse(color?["value"], out long v) ? unchecked((uint)v) : 0xFF000000u;
        string extra = string.Concat(it.Children.Where(c => c != name && c != color).Select(c => text[c.Start..c.End]));
        return ColorEntry.New(argb, name?["value"] ?? $"Color {i + 1}", extra);
    }).ToImmutableList();

    /// <summary>Cubase's own factory colors, kept next to the palette in the file.</summary>
    public static ImmutableList<ColorEntry> ReadFactoryColors(string text, XNode2 root) =>
        root.Descendants().FirstOrDefault(n => n["class"] == "UColorSet" && n["name"] == "Event Colors")?.Child("list", "DefSet") is { } l ? ReadColors(text, l) : [];

    // ---------- writing ----------

    public static string Clean(string s) => new(s.Select(c => char.IsControl(c) || c is '\uFFFE' or '\uFFFF' ? ' ' : c).ToArray());
    internal static string Esc(string s) => Clean(s).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    private static string NewLine(string text) => text.Contains("\r\n") ? "\r\n" : "\n";

    private static string IndentOf(string text, int pos)
    {
        int s = pos;
        while (s > 0 && text[s - 1] is ' ' or '\t') s--;
        return text[s..pos];
    }

    private static string ColorsXml(string text, XNode2 list, IReadOnlyList<ColorEntry> colors)
    {
        string nl = NewLine(text), i0 = IndentOf(text, list.Start), i1 = i0 + "   ", i2 = i1 + "   ";
        bool signed = Regex.IsMatch(text[list.InnerStart..list.InnerEnd], @"name=""Color"" value=""-");
        var b = new StringBuilder();
        foreach (var c in colors)
        {
            b.Append(nl).Append(i1).Append("<item>")
             .Append(nl).Append(i2).Append("<string name=\"Name\" value=\"").Append(Esc(c.Name)).Append("\" wide=\"true\"/>")
             .Append(nl).Append(i2).Append("<int name=\"Color\" value=\"").Append(signed ? unchecked((int)c.Argb).ToString() : c.Argb.ToString()).Append("\"/>");
            if (c.Extra.Length > 0) b.Append(nl).Append(i2).Append(c.Extra);
            b.Append(nl).Append(i1).Append("</item>");
        }
        return b.Append(nl).Append(i0).ToString();
    }

    private sealed class Edits(string text)
    {
        private readonly List<(int Start, int End, string New)> _e = [];
        public void Replace(int s, int e, string n) => _e.Add((s, e, n));
        public void SetList(XNode2 list, IReadOnlyList<ColorEntry> colors)
        {
            string xml = ColorsXml(text, list, colors);
            if (list.SelfClosed) _e.Add((list.Start, list.End, $"<list name=\"Set\" type=\"list\">{xml}</list>"));
            else _e.Add((list.InnerStart, list.InnerEnd, xml));
        }
        public void SetValue(XNode2 n, string value)
        {
            string old = text[n.Start..n.End];
            var m = Regex.Match(old, @"\svalue=""([^""]*)""");
            _e.Add((n.Start + m.Groups[1].Index, n.Start + m.Groups[1].Index + m.Groups[1].Length, Esc(value)));
        }
        public string Done()
        {
            var b = new StringBuilder(text);
            foreach (var (s, e, n) in _e.OrderByDescending(x => x.Start)) b.Remove(s, e - s).Insert(s, n);
            return b.ToString();
        }
    }

    public static string WriteDefaults(string text, IEnumerable<Palette> palettes, int? defaultIndex)
    {
        var root = Parse(text);
        var sets = ReadSets(text, root).ToDictionary(s => s.Key);
        var e = new Edits(text);
        foreach (var p in palettes.Where(p => p.SetKey != null))
        {
            if (!sets.TryGetValue(p.SetKey!, out var s)) throw new InvalidDataException($"The color set \"{p.SetKey}\" is no longer in Defaults.xml.");
            if (!p.SameColors(s.Colors)) e.SetList(s.List, p.Colors);
        }
        if (defaultIndex is { } i && IndexNode(root) is { } n && n["value"] != i.ToString()) e.SetValue(n, i.ToString());
        string result = e.Done();
        Verify(result, palettes.Where(p => p.SetKey != null).Select(p => (p.SetKey!, p.Colors)), ReadSets);
        return result;
    }

    /// <param name="removed">Keys of color sets the user deleted.</param>
    public static string WritePresets(string text, IReadOnlyList<Palette> palettes, IReadOnlySet<string> removed, out int? defaultIndex)
    {
        var root = Parse(text);
        var list = ReadPresets(text, root);
        var presets = list.ToDictionary(s => s.Key);
        if (presets.Count == 0) throw new InvalidDataException("RAMPresets.xml contains no color sets.");
        var e = new Edits(text);
        string nl = NewLine(text);
        var ids = root.Descendants().Where(n => n.Tag == "obj").Select(n => n["ID"]).ToHashSet();

        foreach (var k in removed)
            if (presets.TryGetValue(k, out var s))
            {
                int from = s.Obj.Start - IndentOf(text, s.Obj.Start).Length;
                if (from >= nl.Length && text[(from - nl.Length)..from] == nl) from -= nl.Length;
                e.Replace(from, s.Obj.End, "");
            }

        var template = list[0];
        var last = PresetList(root)!.Children[^1];
        var added = new StringBuilder();
        foreach (var p in palettes.Where(p => p.IsPreset))
        {
            if (p.PresetKey != null)
            {
                if (!presets.TryGetValue(p.PresetKey, out var s)) throw new InvalidDataException($"The color set \"{p.PresetKey}\" is no longer in RAMPresets.xml.");
                if (!p.SameColors(s.Colors)) e.SetList(s.List, p.Colors);
                if (p.Name != p.PresetKey) e.SetValue(s.Obj.Child("string", "Name")!, p.Name);
            }
            else added.Append(nl).Append(IndentOf(text, template.Obj.Start)).Append(ClonePreset(text, template, p, ids));
        }
        if (added.Length > 0) e.Replace(last.End, last.End, added.ToString());

        string result = e.Done();
        Verify(result, palettes.Where(p => p.IsPreset).Select(p => (p.Name, p.Colors)), ReadPresets);

        // Where the default set ended up, in case sets before it were deleted.
        var def = palettes.FirstOrDefault(p => p.IsPreset && p.SetKey != null);
        int at = def == null ? -1 : PresetList(Parse(result))!.Children.FindIndex(c => c.Child("string", "Name")?["value"] == def.Name);
        defaultIndex = at < 0 ? null : at;
        return result;
    }

    private static string ClonePreset(string text, SetInfo template, Palette p, HashSet<string?> ids)
    {
        string raw = text[template.Obj.Start..template.Obj.End];
        // Wrap it with the original indentation so new rows line up with the rest of the file.
        string lead = NewLine(text) + IndentOf(text, template.Obj.Start);
        string part = lead + raw;
        var root = Parse(part);
        var obj = root.Children[0];
        var set = obj.Children.Find(c => c["class"] == "UColorSet")!;
        var e = new Edits(part);
        e.SetValue(obj.Child("string", "Name")!, p.Name);
        e.SetList(set.Child("list", "Set")!, p.Colors);
        foreach (var n in new[] { obj, set })
        {
            long id = long.Parse(n["ID"] ?? "1000000");
            while (!ids.Add(id.ToString())) id += 64;
            string open = part[n.Start..n.InnerStart];
            e.Replace(n.Start, n.InnerStart, Regex.Replace(open, @"\sID=""[^""]*""", $" ID=\"{id}\""));
        }
        return e.Done()[lead.Length..];
    }

    /// <summary>Reads the result back before anything touches the disk.</summary>
    private static void Verify(string result, IEnumerable<(string Key, ImmutableList<ColorEntry> Colors)> expected, Func<string, XNode2, List<SetInfo>> read)
    {
        XDocument.Parse(result);
        var got = read(result, Parse(result)).ToDictionary(s => s.Key);
        foreach (var (key, colors) in expected)
        {
            var want = colors.Select(c => c with { Name = Clean(c.Name) }).ToList();
            if (!got.TryGetValue(key, out var s) || s.Colors.Count != want.Count || !s.Colors.Zip(want).All(x => x.First.SameContent(x.Second)))
                throw new InvalidDataException($"Safety check failed for \"{key}\". Nothing was written.");
        }
    }
}
