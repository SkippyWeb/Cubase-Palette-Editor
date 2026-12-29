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
    Check(w.Save().Written.Count == 0 && Txt(dir, "Defaults.xml") == orig && !Directory.Exists(Path.Combine(dir, "Palette Backups")), "no-op save writes nothing");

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
    Check(bres.BackupFolder!.StartsWith(Path.Combine(ownDir, Path.GetFileName(bdir))) && !Directory.Exists(Path.Combine(bdir, "Palette Backups")), "backup goes to the own location");
    Check(bres.Written.All(f => File.Exists(Path.Combine(bres.BackupFolder!, Path.GetFileName(f)))), "own backup is complete");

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
