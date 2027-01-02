using System.Collections.Immutable;
using PaletteEditor.Core;

// Usage: Tests <Cubase 16 folder or folder with Defaults.xml> [more folders]. Files are copied first; originals are only read.
int fail = 0, pass = 0;
void Check(bool ok, string what) { if (ok) pass++; else { fail++; Console.WriteLine("FAIL  " + what); } }
void Throws<T>(Action a, string what) where T : Exception { try { a(); Check(false, what); } catch (T) { Check(true, what); } }
string tmp = Path.Combine(Path.GetTempPath(), "cpe-test-" + Guid.NewGuid().ToString("N"));
string lib = Path.Combine(tmp, "lib", "Library.json");
ImmutableList<ColorEntry> L(int n) => Enumerable.Range(0, n).Select(i => ColorEntry.New(ColorMath.Rgb(i, i, i), "c" + i)).ToImmutableList();
string N(IEnumerable<ColorEntry> l) => string.Join(",", l.Select(c => c.Name));
HashSet<long> Ids(ImmutableList<ColorEntry> l, params int[] ix) => ix.Select(i => l[i].Id).ToHashSet();

// colors
for (int r = 0; r < 256; r += 5) for (int g = 0; g < 256; g += 5) for (int b = 0; b < 256; b += 5)
{
    uint c = ColorMath.Rgb(r, g, b);
    if (ColorMath.FromHsv(ColorMath.ToHsv(c)) != c) { Check(false, $"hsv roundtrip {ColorMath.Hex(c)}"); break; }
    var o = ColorMath.ToOklab(c);
    if (ColorMath.FromOklab(o.L, o.A, o.B) != c) { Check(false, $"oklab roundtrip {ColorMath.Hex(c)}"); break; }
}
Check(ColorMath.FromHsv(new(120, 1, 1)) == 0xFF00FF00, "hsv green");

// paste color only
{
    var t = L(5); var one = new List<ColorEntry> { ColorEntry.New(0xFF112233, "X") }; var three = Enumerable.Range(1, 3).Select(i => ColorEntry.New(0xFF000000u + (uint)i, "Y" + i)).ToList();
    var r1 = Ops.PasteColors(t, Ids(t, 1, 3), one);
    Check(N(r1) == N(t) && r1[1].Argb == 0xFF112233 && r1[3].Argb == 0xFF112233 && r1[2].Argb == t[2].Argb, "one color goes to every selected row, names stay");
    var r3 = Ops.PasteColors(t, Ids(t, 3), three);
    Check(N(r3) == N(t) && r3.Count == 5 && r3[3].Argb == 0xFF000001 && r3[4].Argb == 0xFF000002 && Ops.Shifts(t, r3).Count == 0, "several colors stop at the end, names stay");
    Check(ReferenceEquals(Ops.PasteColors(t, new HashSet<long>(), one), t), "nothing selected, nothing pasted");
}

// presets for the Project Logical Editor
{
    static string NoIds(string s) => System.Text.RegularExpressions.Regex.Replace(s, " ID=\"\\d+\"", "").Replace("\r", "").TrimEnd();
    Check(NoIds(PlePresets.Reference()) == NoIds(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ple-reference.xml"))), "preset is the same as the one that works in Cubase");
    foreach (var a in new[] { Kinds.Audio, Kinds.Folder, Kinds.Standard, Kinds.Other, Kinds.All, Kinds.All & ~Kinds.Midi, Kinds.Vca | Kinds.Folder })
    {
        string x = PlePresets.Build(new TrackRule("A & B", true, "Bass, <Sub>,, bass ,Tom", a));
        var d = System.Xml.Linq.XDocument.Parse(x);
        Check(d.Descendants("string").Where(e => (string?)e.Attribute("name") == "String").Select(e => (string)e.Attribute("value")!).SequenceEqual(["A & B", "Bass", "<Sub>", "Tom"]), $"words and color, {a}");
        Check(d.Descendants("obj").Select(e => (string)e.Attribute("ID")!).Distinct().Count() == d.Descendants("obj").Count(), $"preset IDs are unique, {a}");
    }
    var n = PlePresets.FileNames(["INPUT/OUTPUT CH", "INPUT-OUTPUT CH", "STRINGS  (ORCH)", "a", "A"]);
    Check(n["STRINGS  (ORCH)"] == "CPE STRINGS (ORCH)" && n.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 5 && n.Values.All(v => v.IndexOfAny(Path.GetInvalidFileNameChars()) < 0), "file names are valid and unique");

    string dir = Path.Combine(tmp, "ple", "CPE");
    TrackRule bass = new("BASS GUITAR", true, "Bass, Sub, Bass Guitar"), gtr = new("GTR", true, "Guitar"), off = new("OFF", false, "x"), none = new("EMPTY", true, " , "), gone = new("GONE", true, "Gone");
    var known = new HashSet<string> { "BASS GUITAR", "GTR", "OFF", "EMPTY" };
    var w1 = PlePresets.Write(dir, [bass, gtr, off, none, gone], known);
    Check(w1.New.Count == 2 && Directory.GetFiles(dir).Length == 2, "only rules that are on, have words and have a color");
    Check(PlePresets.Write(dir, [bass, gtr], known) is { Unchanged: 2, New.Count: 0, Updated.Count: 0 }, "second time nothing changes");
    var bassOff = bass with { Enabled = false };
    Check(PlePresets.RemoveOld(dir, [bassOff, gtr], inUse: new HashSet<string> { "CPE BASS GUITAR" }) is { Removed.Count: 0, Kept: ["CPE BASS GUITAR"] } && File.Exists(Path.Combine(dir, "CPE BASS GUITAR.xml")), "a preset that another macro uses is kept");
    File.WriteAllText(Path.Combine(dir, "CPE OFF.xml"), "someone else's"); File.WriteAllText(Path.Combine(dir, "Mine.xml"), "mine");
    var w3 = PlePresets.Write(dir, [bassOff, gtr with { Keywords = "Gtr" }, off], known);
    Check(PlePresets.RemoveOld(dir, [bassOff, gtr, off]).Removed.SequenceEqual(["CPE BASS GUITAR"]) && w3.Updated.SequenceEqual(["CPE GTR"]) && File.Exists(Path.Combine(dir, "CPE OFF.xml")) && File.Exists(Path.Combine(dir, "Mine.xml")), "removes only its own presets");
    Check(PlePresets.Write(dir, [off with { Enabled = true }], known) is { NotOurs.Count: 1, New.Count: 0 } && File.ReadAllText(Path.Combine(dir, "CPE OFF.xml")) == "someone else's", "does not overwrite a preset of someone else");
    Check(PlePresets.Write(dir, [gtr], new HashSet<string>()) is { New.Count: 0, Updated.Count: 0 } && PlePresets.RemoveOld(dir, [gtr]).Removed.Count == 0 && File.Exists(Path.Combine(dir, "CPE GTR.xml")), "presets of colors that are not open stay");
    string gtrFile = File.ReadAllText(Path.Combine(dir, "CPE GTR.xml"));
    Check(PlePresets.Write(dir, [gtr with { Keywords = "Other" }], known, inUse: new HashSet<string> { "CPE GTR" }) is { Locked: ["CPE GTR"], Updated.Count: 0 } && File.ReadAllText(Path.Combine(dir, "CPE GTR.xml")) == gtrFile, "a preset of another macro is never changed");

    // every macro has its own presets
    Check(PlePresets.CodeOf("CPE DRUM (K7QF)") == "K7QF" && new[] { "CPE DRUM", "CPE STRINGS (ORCH)", "CPE A (2)", "CPE K7QF", "CPE A (1234)", "CPE A(K7QF)" }.All(x => PlePresets.CodeOf(x) == null), "what is a code and what is not");
    for (int i = 0; i < 500; i++) { string c = PlePresets.CodeFor("f", "M", [], []); if (PlePresets.CodeOf($"CPE A ({c})") != c) { Check(false, "new code " + c); break; } }
    MacroUse U(string f, string m, params string[] s) => new(f, m, [.. s]);
    var one = U("16", "One", "CPE A (AB23)", "CPE B (AB23)");
    string Code(params MacroUse[] all) => PlePresets.CodeFor("16", "One", all, []);
    Check(Code(one, U("16", "Two", "CPE A (CD45)")) == "AB23", "a macro keeps its code");
    Check(Code(one, U("16", "Copy of One", "CPE A (AB23)")) != "AB23" && Code(one, U("15", "One", "CPE A (AB23)")) != "AB23", "a new code when a copy of the macro or another version uses the presets");
    Check(PlePresets.CodeOf($"x ({Code(U("16", "One", "CPE A", "CPE B"))})") != null && Code(U("16", "One", "CPE A (AB23)", "CPE B (CD45)")) is not ("AB23" or "CD45") && Code(U("16", "Two", "CPE A (AB23)")) != "AB23", "a new code for a macro without a code of its own");

    string setDir = Path.Combine(tmp, "setDir");
    var both = new HashSet<string> { "BASS GUITAR", "GTR" };
    TrackRule[] rules = [bass, gtr];
    string Make(string code, TrackRule[] r, IReadOnlySet<string> inMacro) { var n = PlePresets.FileNames(r.Select(x => x.Color), code, inMacro); PlePresets.Write(setDir, r, known, n); return n["GTR"]; }
    string Gtr(string code) => File.ReadAllText(Path.Combine(setDir, $"CPE GTR ({code}).xml"));
    Make("AB23", rules, both); string first = Gtr("AB23");
    Make("CD45", [bass, gtr with { Keywords = "Changed" }], both);
    Check(Gtr("AB23") == first && Gtr("CD45") != first && Directory.GetFiles(setDir).Length == 4, "a change for a new macro leaves the presets of the old macro alone");
    Check(Make("CD45", rules, new HashSet<string> { "BASS GUITAR" }) == "CPE GTR" && File.Exists(Path.Combine(setDir, "CPE GTR.xml")), "a preset outside the macro has no code");
    Check(PlePresets.RemoveOld(setDir, rules, "CD45", ["CPE BASS GUITAR (CD45)"]).Removed.SequenceEqual(["CPE GTR (CD45)"]) && Gtr("AB23") == first && File.Exists(Path.Combine(setDir, "CPE GTR.xml")), "a preset that leaves the macro is removed, only from that macro");
    File.WriteAllText(Path.Combine(setDir, "CPE X (AB23).xml"), "someone else's");
    var found = PlePresets.Sets(setDir, [("CPE BASS GUITAR (AB23)", "One"), ("CPE GTR (AB23)", "One"), ("CPE GTR (AB23)", "One")]);
    Check(found is [{ Code: null, Presets: ["CPE GTR"], UsedBy.Count: 0 }, { Code: "CD45", Presets.Count: 1, UsedBy.Count: 0 }, { Code: "AB23", Presets.Count: 2, UsedBy: ["One"] }], "clean up: which presets are used");
    Check(PlePresets.Sets(setDir, [("CPE GTR (AB23)", "One")]) is [_, { Code: "AB23", Presets: ["CPE BASS GUITAR (AB23)"], UsedBy.Count: 0 }, _, { Code: "AB23", UsedBy: ["One"] }], "clean up: a part of the presets of a macro");

    Check(PlePresets.Clashes(bass, [bass, gtr]) is [{ Word: "Bass Guitar", OtherWord: "Guitar", Mutual: false }] && PlePresets.Clashes(gtr, [bass, gtr]).Count == 0, "the more specific rule is the one that clashes");
    Check(PlePresets.Clashes(bass, [gtr with { Apply = Kinds.Group }]).Count == 0 && PlePresets.Clashes(bass, [gtr with { Apply = Kinds.All }]).Count == 1, "clash only for the same kind of channel");
    Check(bass.Matches("my SUB 1") && !gtr.Matches("Bass 1"), "matching a track name");

    string rf = Path.Combine(tmp, "rules", "TrackRules.json");
    var book = new RuleBook(rf); Check(book.Load() == null, "no rules yet");
    book.Set(book.Get("A")); Check(!book.IsDirty, "looking at a color does not make a rule");
    book.Set(bass); book.Set(TrackRule.For("X") with { Enabled = true, Apply = Kinds.Fx }); book.Renamed("X", "Y"); book.Renamed("BASS GUITAR", "BASS"); book.Renamed("X", "BASS"); book.Save();
    var again = new RuleBook(rf); again.Load();
    Check(again.All.Count() == 4 && again.Find("Y") is { Keywords: "Y", Enabled: true, Apply: Kinds.Fx } && again.Find("BASS")!.Keywords == bass.Keywords && again.Find("X") != null, "rules survive saving and renaming");
    File.WriteAllText(rf, "{oops"); Check(again.Load() is { } aside && File.ReadAllText(aside) == "{oops" && !again.All.Any(), "damaged rules are put aside");

    // the conditions do what the tick boxes say, worked out for every kind of track and every combination
    static string Expr(string xml) => string.Concat(System.Xml.Linq.XDocument.Parse(xml).Descendants("list").First(e => (string?)e.Attribute("name") == "Filter").Elements("obj").Select(o =>
    {
        int I(string name) => (int)o.Elements("int").First(e => (string?)e.Attribute("name") == name).Attribute("value")!;
        string V() => (string)o.Elements("obj").First().Elements().First().Attribute("value")!;
        return (string)o.Attribute("class")! switch { "leToken" => I("Digit") switch { 101 => "(", 102 => ")", 103 => "&", _ => "|" }, "leContainerTypeTarget" => $"C{V()};", "leMediaTypeTarget" => (I("Type") == 200 ? "M" : "N") + V() + ";", _ => "W" };
    }));
    static bool Eval(string e, int c, int m)
    {
        int at = 0;
        bool Or() { bool v = And(); while (at < e.Length && e[at] == '|') { at++; bool r = And(); v |= r; } return v; }
        bool And() { bool v = Atom(); while (at < e.Length && e[at] == '&') { at++; bool r = Atom(); v &= r; } return v; }
        bool Atom()
        {
            char k = e[at++];
            if (k == '(') { bool v = Or(); if (e[at++] != ')') throw new Exception("bracket"); return v; }
            if (k == 'W') return true;
            int end = e.IndexOf(';', at), n = int.Parse(e[at..end]); at = end + 1;
            return k == 'C' ? c == n : k == 'M' ? m == n : m != n;
        }
        bool all = Or(); if (at != e.Length) throw new Exception("rest"); return all;
    }
    (Kinds K, int C, int M)[] tracks = [(Kinds.Audio, 1, 0), (Kinds.Midi, 1, 1), (Kinds.Automation, 1, 2), (Kinds.Marker, 1, 3), (Kinds.Transpose, 1, 4), (Kinds.Arranger, 1, 5), (Kinds.Tempo, 1, 6), (Kinds.Signature, 1, 7), (Kinds.Chord, 1, 8), (Kinds.Video, 1, 10), (Kinds.Group, 1, 11), (Kinds.Fx, 1, 12), (Kinds.Device, 1, 13), (Kinds.Vca, 1, 14), (Kinds.Folder, 0, 99), (Kinds.None, 3, 0), (Kinds.None, 2, 1)];
    var rnd = new Random(1);
    var sets = Enumerable.Range(1, 31).Concat(Enumerable.Range(0, 15).SelectMany(i => new[] { 1 << i, 32767 & ~(1 << i) })).Concat(Enumerable.Range(0, 600).Select(_ => rnd.Next(1, 32768))).Append(32767);
    var bad = new List<string>();
    foreach (int i in sets)
    {
        string e = Expr(PlePresets.Build(new TrackRule("A", true, "x, y", (Kinds)i)));
        foreach (var t in tracks) if (Eval(e, t.C, t.M) != (t.K != Kinds.None && ((Kinds)i).HasFlag(t.K))) bad.Add($"{(Kinds)i}: {t.K} {e}");
    }
    Check(bad.Count == 0, "every type alone, all but one, and 600 mixes select exactly those tracks " + string.Join(" / ", bad.Take(3)));

    // the file of the first 1.2 test version
    File.WriteAllText(rf, """[{"Color":"BASS GUITAR","Enabled":true,"Keywords":"BASS GUITAR, bass","Apply":"All","Words":["BASS GUITAR","bass"]},{"Color":"MARKERS","Enabled":true,"Keywords":"MARKERS","Apply":"Tracks","Words":["MARKERS"]},{"Color":"F","Enabled":false,"Keywords":"F","Apply":"FolderChannels"}]""");
    var olds = new RuleBook(rf); Check(olds.Load() == null && olds.All.Count() == 3 && olds.Find("BASS GUITAR") is { Apply: Kinds.All, InMacro: true, Enabled: true, Keywords: "BASS GUITAR, bass" } && olds.Find("MARKERS")!.Apply == (Kinds.Audio | Kinds.Midi | Kinds.Other) && olds.Find("F") is { Apply: Kinds.Folder, Enabled: false } && olds.MacroName == RuleBook.DefaultMacro, "rules of the earlier version are read");
    Check(RuleBook.ReadKinds("Audio, Midi, Other") == (Kinds.Standard | Kinds.Other) && RuleBook.ReadKinds("63") != Kinds.None && Enum.GetValues<Kinds>().All(k => RuleBook.ReadKinds(k.ToString()) == k), "track types are read back");
    var pre = new RuleBook(Path.Combine(tmp, "rules", "none.json")) { DefaultKinds = Kinds.Audio | Kinds.Folder }; pre.Load();
    Check(pre.Get("Z").Apply == (Kinds.Audio | Kinds.Folder) && !pre.IsDirty, "default track types for a color without settings");
    pre.Set(pre.Get("Z") with { Enabled = true }); pre.DefaultKinds = Kinds.Fx; Check(pre.Get("Z").Apply == (Kinds.Audio | Kinds.Folder) && pre.Get("Q").Apply == Kinds.Fx, "other defaults do not change existing settings");
    string kindsFile = Path.Combine(tmp, "kinds-options.json"); new Options(TrackKinds: Kinds.Marker | Kinds.Vca).Save(kindsFile);
    Check(Options.Load(kindsFile).TrackKinds == (Kinds.Marker | Kinds.Vca), "options keep the track types");
    File.WriteAllText(kindsFile, "{\"DividerText\":\"==\"}"); Check(Options.Load(kindsFile) is { TrackKinds: Kinds.Standard, DividerText: "==" }, "options of an earlier version");
    olds.MacroName = "Mine"; olds.Set(olds.Get("F") with { InMacro = false, Apply = Kinds.None }); olds.Save();
    var news = new RuleBook(rf); news.Load();
    Check(news.MacroName == "Mine" && news.Find("F") is { InMacro: false, Apply: Kinds.None } && news.All.SequenceEqual(olds.All.OrderBy(r => r.Color, StringComparer.Ordinal)), "macro name and choices survive saving");

    TrackRule a1 = new("A", true, "Bass Guitar"), b1 = new("B", true, "Bass"), c1 = new("C", true, "Drums"), d1 = new("D", true, "Bass Guitar Solo");
    Check(string.Concat(PlePresets.MacroOrder([d1, a1, c1, b1]).Select(r => r.Color)) == "CBAD", "specific presets come last in the macro");
}

// the macro in Key Commands.xml
{
    const string head = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<KeyCommands>\r\n   <list name=\"Categories\" type=\"list\">\r\n      <item>\r\n         <string name=\"Name\" value=\"Process Project Logical Editor\"/>\r\n         <list name=\"Commands\" type=\"list\">\r\n         </list>\r\n      </item>\r\n";
    string none = head + "   </list>\r\n</KeyCommands>\r\n", empty = head + "   </list>\r\n   <list name=\"Macros\" type=\"list\"/>\r\n</KeyCommands>\r\n";
    foreach (var (t, what) in new[] { (none, "no list"), (empty, "empty list") })
        Check(Macros.Read(Macros.Write(t, "M & <1>", ["CPE A", "CPE B"])) is [{ Name: "M & <1>", Steps: ["CPE A", "CPE B"] }], $"first macro, {what}");
    Check(Macros.WithKey(none.Replace("         </list>", "            <item>\r\n               <string name=\"Name\" value=\"CPE A\"/>\r\n               <string name=\"Key\" value=\"F9\"/>\r\n            </item>\r\n            <item>\r\n               <string name=\"Name\" value=\"CPE B\"/>\r\n            </item>\r\n         </list>")) is ["CPE A"], "presets with their own key command");
    Throws<InvalidDataException>(() => Macros.Write("<Other></Other>", "M", ["CPE A"]), "another file is refused");

    string real = args.Length > 0 ? Path.Combine(args[0], Macros.FileName) : "";
    if (File.Exists(real))
    {
        string t = File.ReadAllText(real);
        var had = Macros.Read(t);
        string w = Macros.Write(t, "Macro of the test", ["CPE A", "CPE B"]);
        var now = Macros.Read(w);
        Check(now.Count == had.Count + 1 && now[^1].Name == "Macro of the test" && now.Take(had.Count).Zip(had).All(z => z.First.Name == z.Second.Name && z.First.Steps.SequenceEqual(z.Second.Steps)), $"macro is added after the {had.Count} others");
        System.Xml.Linq.XDocument.Parse(w);
        Check(Macros.Write(w, "Macro of the test", ["CPE A", "CPE B"]) == w, "nothing changes the second time");
        Check(Macros.Write(w, "Macro of the test", []) == w && Macros.Write(w, "", ["CPE A"]) == w, "without presets or a name nothing is removed");
        string keyed = w.Replace("<string name=\"Name\" value=\"Macro of the test\"/>\r\n            </item>", "<string name=\"Name\" value=\"Macro of the test\"/>\r\n               <string name=\"Key\" value=\"Ctrl+Alt+7\" wide=\"true\"/>\r\n            </item>");
        Check(keyed != w, "found the command of the macro");
        string upd = Macros.Write(keyed, "Macro of the test", ["CPE B"]), more = Macros.Write(keyed, "New name", ["CPE B"]);
        const string withKey = "value=\"Macro of the test\"/>\r\n               <string name=\"Key\" value=\"Ctrl+Alt+7\"";
        Check(Macros.Read(upd)[^1] is { Name: "Macro of the test", Steps: ["CPE B"] } && Macros.Read(upd).Count == now.Count && upd.Contains(withKey), "the same name updates the macro and keeps the key command");
        Check(Macros.Read(more) is [.., { Name: "Macro of the test", Steps: ["CPE A", "CPE B"] }, { Name: "New name", Steps: ["CPE B"] }] && Macros.Read(more).Count == now.Count + 1 && more.Contains(withKey), "a new name adds a macro and keeps the old one");
        System.Xml.Linq.XDocument.Parse(more);
        if (had.Count > 0) Throws<InvalidOperationException>(() => Macros.Write(t, had[0].Name, ["CPE A"]), "a macro of the user is never replaced");
    }
}

// list operations
var l = L(6);
Check(N(Ops.Move(l, Ids(l, 1, 3), 6)) == "c0,c2,c4,c5,c1,c3", "move set to end");
Check(N(Ops.Move(l, Ids(l, 4, 5), 0)) == "c4,c5,c0,c1,c2,c3", "move set to start");
Check(N(Ops.Move(l, Ids(l, 2, 3), 3)) == N(l), "move onto itself is no change");
Check(Ops.Shifts(l, Ops.Insert(l, 6, L(2))).Count == 0, "append does not shift");
Check(Ops.Shifts(l, Ops.Insert(l, 2, L(1))).Count == 4, "insert shifts the rest");
Check(Ops.Shifts(l, Ops.Delete(l, Ids(l, 5))).Count == 0, "delete last does not shift");
Check(Ops.Shifts(l, Ops.Delete(l, Ids(l, 0))).Count == 5, "delete first shifts");
Check(Ops.Shifts(l, Ops.PasteOver(l, 4, L(3))).Count == 0 && Ops.PasteOver(l, 4, L(3)).Count == 7, "paste over does not shift");
var gap = l.SetItem(2, l[2] with { Name = "------ " });
var rec = Ops.Recolor(gap, [1, 2, 3, 4, 5, 6]);
Check(rec[2].Argb == gap[2].Argb && rec[3].Argb == 3 && N(rec) == N(gap), "recolor keeps names and dividers");

// clipboard text
var clip = ColorText.Parse(ColorText.Format([ColorEntry.New(0xFF112233, "A #1 & \"b\" "), ColorEntry.New(0xFFABCDEF, "------- ")]));
Check(clip.Count == 2 && clip[0].Name == "A #1 & \"b\" " && clip[0].Argb == 0xFF112233 && clip[1].Name == "------- ", "clipboard roundtrip");
Check(ColorText.Parse("#fff #000000\r\nff8800\nhello").Count == 3, "clipboard foreign text");

// undo
var ed = new Editor();
ed.Load([new Palette(Guid.NewGuid(), "p", L(3))]);
var k = ed.Palettes[0].Key;
ed.SetColors(k, L(4), "m"); ed.SetColors(k, L(5), "m"); ed.SetColors(k, L(6));
ed.Undo(); Check(ed.Palettes[0].Colors.Count == 5, "undo"); ed.Undo(); Check(ed.Palettes[0].Colors.Count == 3 && !ed.IsDirty, "merged undo");
ed.Redo(); Check(ed.Palettes[0].Colors.Count == 5, "redo");

// series
Check(Ops.Gradient(0xFF000000, 0xFFFFFFFF, 5) is [0xFF000000, _, _, _, 0xFFFFFFFF], "gradient ends");
foreach (uint c in new[] { 0xFF000000u, 0xFFFFFFFF, 0xFFB22C2C, 0xFF3AAAE2 })
{
    var sh = Ops.Shades(c, 8, 0.4);
    Check(sh.Distinct().Count() == 8 && sh.Select(x => ColorMath.ToOklab(x).L).SequenceEqual(sh.Select(x => ColorMath.ToOklab(x).L).Order()), "shades differ, dark to light " + ColorMath.Hex(c));
    Check(Ops.Shades(c, 1, 0.4)[0] == c, "single shade is the color");
}
ColorEntry.DividerStyle = ("== Part ==", 0xFF112233);
var cd = ColorEntry.Divider();
Check(cd is { Name: "== Part ==", Argb: 0xFF112233, IsDivider: true } && !(cd with { Argb = 0xFF445566 }).IsDivider && ColorEntry.New(1, "-----").IsDivider, "own divider style");
ColorEntry.DividerStyle = (ColorEntry.DefaultDividerText, ColorEntry.DefaultDividerColor);
string of = Path.Combine(Path.GetTempPath(), $"cpe-options-{Guid.NewGuid():N}.json");
Check(Options.Load(of) == new Options(), "no options file gives defaults");
var opt = new Options(@"D:\Back ups", "~ é & ~", 0xFFAA5500); opt.Save(of);
Check(Options.Load(of) == opt, "options survive saving");
(opt with { CheckUpdates = false }).Save(of); Check(!Options.Load(of).CheckUpdates, "the check for new versions stays off");
File.WriteAllText(of, "{\"DividerText\":\"==\"}"); Check(Options.Load(of).CheckUpdates, "options of an earlier version check for new versions");
{
    Version? V(string? t) => Updates.Parse(t);
    Check(V("V1.3") == V("1.3.0") && V("1.3.0.0") == V("v1.3") && V("V1.10") > V("V1.9.9") && V("V1.3") > V("V1.2.1") && V("V1.3.1") > V("V1.3"), "versions compare as numbers");
    Check(new[] { null, "", "V2", "1.3-beta", "1.3 <b>", "99999999.1", "latest" }.All(t => V(t) == null), "other tags are ignored");
    Check(Updates.Text(V("V1.3.0")!) == "1.3" && Updates.Text(V("1.2.1")!) == "1.2.1", "version texts");
    Check(Updates.Read("{\"tag_name\":\"V1.4\"}") == V("1.4") && new[] { "", "<html>", "[]", "{}", "{\"tag_name\":4}" }.All(j => Updates.Read(j) == null), "the answer of GitHub");
    string uf = Path.Combine(tmp, "updates", "Updates.json"); var u = new Updates(uf); var t0 = DateTime.UtcNow;
    Check(u.Known == null && u.Due(t0), "never checked");
    u.Remember(V("1.4")!, t0);
    Check(u.Known == V("1.4") && !u.Due(t0.AddHours(23)) && u.Due(t0.AddHours(25)) && u.Due(t0.AddDays(-2)), "one check a day, also when the clock was wrong");
    File.WriteAllText(uf, "{ broken"); Check(u.Known == null && u.Due(t0), "damaged file means check again");
}
File.WriteAllText(of, "{ broken"); Check(Options.Load(of) == new Options(), "damaged options file gives defaults");
File.Delete(of);
var bl = l.SetItem(2, ColorEntry.Divider());
Check(Ops.Blend(bl, bl.Select(c => c.Id).ToHashSet())[2].Argb == 0xFF000000 && bl[2].IsDivider, "blend skips dividers");

foreach (var p in Predefined.All) foreach (int n in new[] { 16, 32, 64, 128, 159 })
    Check(p.Fixed ? p.Build(n).Count == p.Keys.Length : p.Build(n).Count == n, $"predefined {p.Name} {n}");

// real files
int run = 0;
foreach (var src in args)
{
    Workspace Fresh(out string dir)
    {
        dir = Path.Combine(tmp, "w" + run++);
        Directory.CreateDirectory(Path.Combine(dir, "Presets"));
        File.Copy(Path.Combine(src, "Defaults.xml"), Path.Combine(dir, "Defaults.xml"));
        if (File.Exists(Path.Combine(src, "Presets", "RAMPresets.xml"))) File.Copy(Path.Combine(src, "Presets", "RAMPresets.xml"), Path.Combine(dir, "Presets", "RAMPresets.xml"));
        if (File.Exists(lib)) File.Delete(lib);
        var w = new Workspace(lib); w.Open(Path.Combine(dir, "Defaults.xml")); return w;
    }
    string Txt(string d, string f) => File.ReadAllText(Path.Combine(d, f));
    int before = fail;
    var w = Fresh(out var dir);
    var e = w.Editor;
    bool c16 = w.PresetsPath != null;
    Console.WriteLine($"{src}\n   " + string.Join("; ", e.Palettes.Select(p => $"{p.DisplayName} [{p.Colors.Count}]")));
    string orig = Txt(dir, "Defaults.xml");

    // nothing changed: nothing written
    Check(w.Save().Written.Count == 0 && Txt(dir, "Defaults.xml") == orig && !Directory.Exists(w.BackupRoot!), "no-op save writes nothing");

    // an own backup location, also one that cannot be used
    string ownDir = Path.Combine(tmp, "own backups " + Guid.NewGuid().ToString("N")), blocked = Path.Combine(tmp, "file" + Guid.NewGuid().ToString("N"));
    File.WriteAllText(blocked, "");
    var wb = Fresh(out var bdir); var before0 = File.ReadAllBytes(wb.DefaultsPath!);
    var ap = wb.Default!; wb.Editor.SetColors(ap.Key, ap.Colors.Add(ColorEntry.Divider()));
    wb.BackupLocation = blocked;
    Throws<IOException>(() => wb.Save(), "unusable backup folder refused");
    Check(wb.Editor.IsDirty && File.ReadAllBytes(wb.DefaultsPath!).SequenceEqual(before0), "nothing written without a backup");
    wb.BackupLocation = ownDir;
    var bres = wb.Save();
    Check(bres.BackupFolder!.StartsWith(Path.Combine(ownDir, Path.GetFileName(bdir), "Palettes")) && !Directory.Exists(wb.DefaultBackupRoot!), "backup goes to the own location");
    Check(bres.Written.All(f => File.Exists(Path.Combine(bres.BackupFolder!, Path.GetFileName(f)))), "own backup is complete");

    // key commands have their own part of the backup folder
    if (File.Exists(Path.Combine(src, Macros.FileName)))
    {
        var wk = Fresh(out var kdir); string kf = Path.Combine(kdir, Macros.FileName); File.Copy(Path.Combine(src, Macros.FileName), kf); var kb = File.ReadAllBytes(kf);
        string? kd = wk.SaveMacro("Macro of the test", ["CPE A"]);
        Check(kd != null && kd.StartsWith(Path.Combine(kdir, "CPE Backups", "Key Commands")) && File.ReadAllBytes(Path.Combine(kd, Macros.FileName)).SequenceEqual(kb) && wk.ReadMacros()[^1].Name == "Macro of the test", "backup of the key commands");
        Check(wk.SaveMacro("Macro of the test", ["CPE A"]) == null && Directory.GetDirectories(Path.Combine(wk.BackupRoot!, "Key Commands")).Length == 1, "no change, no backup");

        // all versions count, and removed presets can be put back
        string root = Path.Combine(tmp, "versions " + Guid.NewGuid().ToString("N")), v15 = Path.Combine(root, "Cubase 15_64"), pf = Path.Combine(root, "CPE");
        Directory.CreateDirectory(v15); File.WriteAllText(Path.Combine(v15, Macros.FileName), Macros.Write(File.ReadAllText(Path.Combine(src, Macros.FileName)), "Old", ["CPE A (AB23)"]));
        string copy = Path.Combine(root, "Cubase 15_64 - Copy"); Directory.CreateDirectory(copy); File.WriteAllText(Path.Combine(copy, Macros.FileName), Macros.Write(File.ReadAllText(Path.Combine(src, Macros.FileName)), "Copy", ["CPE B (CD45)"]));
        wk.VersionsRoot = root;
        PlePresets.Write(pf, [new("A", true, "a"), new("B", true, "b")], new HashSet<string> { "A", "B" }, new Dictionary<string, string> { ["A"] = "CPE A (AB23)", ["B"] = "CPE B (CD45)" });
        var ps = wk.PresetSets(pf, wk.ReadAllUses());
        Check(ps is [{ Code: "CD45", UsedBy.Count: 0 }, { Code: "AB23", UsedBy: ["Old (Cubase 15)"] }], "a macro in another version of Cubase counts");
        string bText = File.ReadAllText(Path.Combine(pf, "CPE B (CD45).xml")), pd = wk.RemovePresets(pf, ps[0].Presets);
        Check(PlePresets.Existing(pf) is ["CPE A (AB23)"] && pd.StartsWith(Path.Combine(kdir, "CPE Backups", "PLE Presets")) && File.ReadAllText(Path.Combine(pd, "CPE B (CD45).xml")) == bText, "clean up makes a backup first");
        wk.BackupLocation = blocked;
        Throws<IOException>(() => wk.RemovePresets(pf, ["CPE A (AB23)"]), "no clean up without a backup"); Check(PlePresets.Existing(pf).Count == 1, "nothing removed without a backup");
        File.WriteAllText(Path.Combine(v15, Macros.FileName), "<broken");
        Check(wk.ReadAllUses() is { Unreadable.Count: 1 } u && u.Macros.Count > 0, "unreadable file of another version is reported");
    }

    // our writer produces exactly Cubase's own formatting: change every set, change it back, compare bytes
    foreach (var p in e.Palettes) e.SetColors(p.Key, p.Colors.Add(ColorEntry.New(0xFF010203, "x & <y> \"z\" é♪")));
    var origBytes = File.ReadAllBytes(Path.Combine(dir, "Defaults.xml"));
    var origPre = c16 ? File.ReadAllBytes(w.PresetsPath!) : [];
    var res = w.Save();
    Check(File.ReadAllBytes(Path.Combine(res.BackupFolder!, "Defaults.xml")).SequenceEqual(origBytes), "backup equals original");
    Check(!File.ReadAllBytes(Path.Combine(dir, "Defaults.xml")).SequenceEqual(origBytes), "file changed");
    var w2 = new Workspace(lib); w2.Open(w.DefaultsPath!);
    Check(w2.Editor.Palettes.All(p => p.Colors[^1].Name == "x & <y> \"z\" é♪" && p.Colors[^1].Argb == 0xFF010203), "special characters survive");
    foreach (var p in e.Palettes) e.SetColors(p.Key, p.Colors.RemoveAt(p.Colors.Count - 1));
    w.Save();
    // Cubase may have left Event Colors behind the default set; saving then brings it in step.
    if (CubaseXml.ReadSets(orig, CubaseXml.Parse(orig)).Find(s => s.Key == "Event Colors")!.Colors is var ec && w.Default!.SameColors(ec))
    Check(File.ReadAllBytes(Path.Combine(dir, "Defaults.xml")).SequenceEqual(origBytes), "Defaults.xml byte-identical after round trip");
    if (c16) Check(File.ReadAllBytes(w.PresetsPath!).SequenceEqual(origPre), "RAMPresets.xml byte-identical after round trip");

    // other settings changed by Cubase meanwhile are kept; changed palettes are refused
    w = Fresh(out dir); e = w.Editor;
    var d = w.DefaultsPath!;
    File.WriteAllText(d, File.ReadAllText(d).Replace("name=\"Tool Selected\" value=\"0\"", "name=\"Tool Selected\" value=\"7\""));
    e.SetColors(e.Palettes[0].Key, e.Palettes[0].Colors.SetItem(0, e.Palettes[0].Colors[0] with { Argb = 0xFF123456 }));
    w.Save();
    Check(File.ReadAllText(d).Contains("name=\"Tool Selected\" value=\"7\""), "outside changes kept");
    var other = new Workspace(lib); other.Open(d);
    other.Editor.SetColors(other.Editor.Palettes[0].Key, other.Editor.Palettes[0].Colors.RemoveAt(1)); other.Save();
    e.SetColors(e.Palettes[0].Key, e.Palettes[0].Colors.RemoveAt(0));
    Check(w.ChangedOnDisk() && !other.ChangedOnDisk(), "change on disk noticed, own save is not");
    Throws<PalettesChangedOnDiskException>(() => w.Save(), "conflict detected");
    w.Save(true);
    Check(!w.ChangedOnDisk(), "nothing changed after saving");
    File.SetLastWriteTimeUtc(d, DateTime.UtcNow.AddMinutes(1));
    Check(!w.ChangedOnDisk(), "same palettes with a new date do not count as changed");

    e.SetColors(e.Palettes[0].Key, []);
    Throws<InvalidOperationException>(() => w.Save(), "empty palette refused");

    // only the track palette is shown; the other sets in the file stay as they are
    w = Fresh(out dir); e = w.Editor;
    Check(e.Palettes.Count(p => p.SetKey != null) == 1 && e.Palettes.All(p => p.SetKey is null or "Event Colors"), "only event colors shown");
    Check(w.FactoryColors.Count == 16, "16 factory colors");
    w.FactoryReset(w.Default!.Key); w.Save();
    var sets0 = CubaseXml.ReadSets(orig, CubaseXml.Parse(orig)); string t1 = Txt(dir, "Defaults.xml"); var sets1 = CubaseXml.ReadSets(t1, CubaseXml.Parse(t1));
    Check(sets0.Count == sets1.Count && sets0.Zip(sets1).All(x => x.First.Key == "Event Colors" ? x.Second.Colors.Count == 16 : x.First.Colors.Zip(x.Second.Colors).All(y => y.First.SameContent(y.Second))), "factory reset touches event colors only");

    if (c16 && Fresh(out dir) is var wr && wr.Editor.Palettes.Find(p => p.IsBuiltIn && p.SetKey == null) is { } own)
    {
        var others = wr.Editor.Palettes.Where(p => p.Key != own.Key).ToList(); string d0 = Txt(dir, "Defaults.xml");
        wr.FactoryReset(own.Key); wr.Save(); var r2 = new Workspace(lib); r2.Open(wr.DefaultsPath!);
        Check(r2.Editor.Palettes.Find(p => p.IsBuiltIn)!.SameColors(wr.FactoryColors), "reset of a set that is not active");
        Check(others.All(o => r2.Editor.Palettes.Any(p => p.SameAs(o))) && r2.Default!.Name == wr.Default!.Name && Txt(dir, "Defaults.xml") == d0, "that reset leaves the active palette and the rest alone");
    }

    // set as default from the library
    w = Fresh(out dir); e = w.Editor;
    e.Apply(e.Palettes.Add(new Palette(Guid.NewGuid(), "Lib", L(7))));
    w.SetAsDefault(e.Palettes[^1].Key); Check(e.IsDirty, "new default needs saving"); w.Save();
    w2 = new Workspace(lib); w2.Open(w.DefaultsPath!);
    Check(w2.Default!.Colors.Count == 7 && !w2.DefaultSetOutOfSync && w2.Default.IsPreset == c16 && w2.Editor.Palettes.Any(p => p.IsLibrary && p.Name == "Lib"), "library palette as default");

    // library
    w = Fresh(out dir); e = w.Editor;
    e.Apply(e.Palettes.Add(new Palette(Guid.NewGuid(), "Mine", L(5))));
    Check(w.Save().Written.Count == 0, "library palette does not touch Cubase files");
    w2 = new Workspace(lib); w2.Open(w.DefaultsPath!);
    Check(w2.Editor.Palettes.Any(p => p.IsLibrary && p.Name == "Mine" && p.Colors.Count == 5), "library reloads");

    if (c16)
    {
        w = Fresh(out dir); e = w.Editor;
        Check(e.Palettes[0].SetKey == "Event Colors" && e.Palettes[0].IsPreset, "default set linked");
        // default moves to another set, the old one stays available
        var oldDef = w.Default!; var cand = e.Palettes.Find(p => p.IsPreset && p.SetKey == null);
        if (cand != null)
        {
            w.SetAsDefault(cand.Key); Check(e.IsDirty, "changing only the default counts as a change"); w.Save();
            w2 = new Workspace(lib); w2.Open(w.DefaultsPath!);
            Check(w2.Default!.Name == cand.Name && w2.Editor.Palettes.Any(p => p.Name == oldDef.Name && p.SetKey == null) && w2.Editor.Palettes.Count(p => p.IsPreset) == e.Palettes.Count(p => p.IsPreset), "set as default");
            Check(!e.IsDirty, "clean after save");
        }
        // library -> Cubase -> library
        {
            w = Fresh(out dir); e = w.Editor;
            string orig16 = Txt(dir, "Presets/RAMPresets.xml"), active = w.Default!.Name; int had = e.Palettes.Count(p => p.IsPreset);
            e.Apply(e.Palettes.Add(new Palette(Guid.NewGuid(), "Traveller", L(7)))); w.Save();
            Check(Txt(dir, "Presets/RAMPresets.xml") == orig16, "a library palette does not touch Cubase");
            w.MovePalette(e.Palettes.Find(p => p.Name == "Traveller")!.Key, "Traveller"); Check(e.IsDirty && w.CubaseChanged, "moving to Cubase is a change"); w.Save();
            w2 = new Workspace(lib); w2.Open(w.DefaultsPath!);
            Check(w2.Editor.Palettes.Count(p => p.Name == "Traveller") == 1 && w2.Editor.Palettes.Find(p => p.Name == "Traveller") is { IsPreset: true, Colors.Count: 7 } && w2.Default!.Name == active, "moved to Cubase, gone from the library");
            w2.MovePalette(w2.Editor.Palettes.Find(p => p.Name == "Traveller")!.Key, "Back"); Check(w2.CubaseChanged, "moving out of Cubase is a change"); w2.Save();
            var w3 = new Workspace(lib); w3.Open(w.DefaultsPath!);
            Check(w3.Editor.Palettes.Find(p => p.Name == "Back") is { IsLibrary: true, Colors.Count: 7 } && !w3.Editor.Palettes.Any(p => p.Name == "Traveller") && w3.Editor.Palettes.Count(p => p.IsPreset) == had && w3.Default!.Name == active, "moved back to the library, active palette unchanged");
            Guid act = w3.Default!.Key; Check(w3.MovePalette(act, "x") == act && !w3.Editor.IsDirty, "the active palette stays in Cubase");
            if (w3.Editor.Palettes.Find(p => p.IsBuiltIn) is { } builtIn) Check(w3.MovePalette(builtIn.Key, "x") == builtIn.Key && !w3.Editor.IsDirty, "Cubase's own palette stays in Cubase");
            w3.Editor.Apply(w3.Editor.Palettes.RemoveAll(p => p.Name == "Back")); w3.Save();
        }
        // Event Colors and default set differ, then a set is made default
        w = Fresh(out dir); File.WriteAllText(w.DefaultsPath!, CubaseXml.WriteDefaults(orig, [new Palette(Guid.NewGuid(), "x", L(3), SetKey: "Event Colors")], null));
        w = new Workspace(lib); w.Open(Path.Combine(dir, "Defaults.xml")); Check(w.DefaultSetOutOfSync, "out of sync seen");
        w.SetAsDefault(w.Editor.Palettes.Find(p => p.IsPreset)!.Key); w.Save(); Check(!w.DefaultSetOutOfSync, "in sync again");
        w = new Workspace(lib); w.Open(Path.Combine(dir, "Defaults.xml")); Check(!w.DefaultSetOutOfSync && w.Default!.IsPreset, "in sync after reopening");
        w = Fresh(out dir); e = w.Editor;
        // new sets, delete a non-default set, rename
        var del = e.Palettes.Find(p => p.CanDelete);
        var list = e.Palettes.Add(new Palette(Guid.NewGuid(), "New & shiny", L(20), IsPreset: true)).Add(new Palette(Guid.NewGuid(), "Second", L(9), IsPreset: true));
        if (del != null) list = list.Remove(del);
        e.Apply(list);
        e.SetColors(e.Palettes[0].Key, e.Palettes[0].Colors.SetItem(0, e.Palettes[0].Colors[0] with { Argb = 0xFFABCDEF }));
        w.Save();
        w2 = new Workspace(lib); w2.Open(w.DefaultsPath!);
        var ps = w2.Editor.Palettes;
        Check(ps[0].IsPreset && ps[0].SetKey == "Event Colors" && ps[0].Colors[0].Argb == 0xFFABCDEF, "default set still linked and written to both files");
        Check(ps.Any(p => p.Name == "New & shiny" && p.Colors.Count == 20) && ps.Any(p => p.Name == "Second"), "new sets saved");
        Check(del == null || !ps.Any(p => p.Name == del.Name), "set deleted");
        var ids = CubaseXml.Parse(Txt(dir, "Presets/RAMPresets.xml")).Descendants().Where(n => n.Tag == "obj").Select(n => n["ID"]).ToList();
        var ids0 = CubaseXml.Parse(File.ReadAllText(Path.Combine(src, "Presets", "RAMPresets.xml"))).Descendants().Where(n => n.Tag == "obj").Select(n => n["ID"]).ToList();
        Check(ids.Count - ids.Distinct().Count() <= ids0.Count - ids0.Distinct().Count(), "new IDs are unique");
        // rename then save twice, then delete the added sets again
        var np = e.Palettes.Find(p => p.Name == "Second")!;
        e.Apply(e.Palettes.Replace(np, np with { Name = "Renamed" })); w.Save();
        np = e.Palettes.Find(p => p.Name == "Renamed")!;
        e.Apply(e.Palettes.Remove(np)); w.Save();
        w2.Open(w.DefaultsPath!);
        Check(w2.Editor.Palettes.Count(p => p.IsPreset) == e.Palettes.Count(p => p.IsPreset) && !w2.Editor.Palettes.Any(p => p.Name is "Second" or "Renamed"), "rename and delete");
        e.Apply(e.Palettes.Add(new Palette(Guid.NewGuid(), "New & shiny", L(2), IsPreset: true)));
        Throws<InvalidOperationException>(() => w.Save(), "duplicate names refused");
    }
    if (fail == before) Console.WriteLine("   ok");
}
Directory.Delete(tmp, true);
Console.WriteLine($"{pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;
