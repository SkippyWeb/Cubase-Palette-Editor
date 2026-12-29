using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace PaletteEditor.Core;

public sealed class PalettesChangedOnDiskException(string file) : Exception($"The palettes in {file} were changed by another program after you opened it.");

/// <summary>The opened Defaults.xml, the Cubase 16 RAMPresets.xml that belongs to it, and the app's own library.</summary>
public sealed class Workspace(string libraryPath)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public const string EventColors = "Event Colors";
    private string _signature = "";
    private (DateTime, DateTime) _stamp;
    public string? DefaultsPath { get; private set; }
    public string? PresetsPath { get; private set; }
    public ImmutableList<ColorEntry> FactoryColors { get; private set; } = [];
    /// <summary>True when Event Colors and the default color set disagree, so they are shown as two palettes.</summary>
    public bool DefaultSetOutOfSync { get; private set; }
    public Editor Editor { get; } = new();
    /// <summary>The user's own backup location, or null for the folder next to Defaults.xml.</summary>
    public string? BackupLocation { get; set; }
    public string? DefaultBackupRoot => DefaultsPath == null ? null : Path.Combine(Path.GetDirectoryName(DefaultsPath)!, BackupName);
    /// <summary>Both kinds of backup go in one folder, each in its own part. Up to version 1.1 there was only "Palette Backups".</summary>
    public const string BackupName = "CPE Backups", PaletteBackups = "Palettes", KeyBackups = "Key Commands", OldBackupName = "Palette Backups";
    /// <summary>Where the backups of the opened files go. An own location can serve several Cubase versions, so each gets a folder there.</summary>
    public string? BackupRoot => DefaultsPath == null ? null
        : BackupLocation == null ? DefaultBackupRoot
        : Path.Combine(BackupLocation, Path.GetFileName(Path.GetDirectoryName(DefaultsPath)) is { Length: > 0 } n ? n : BackupName);

    private static (string Text, bool Bom) Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        bool bom = bytes is [0xEF, 0xBB, 0xBF, ..];
        return (Utf8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)), bom);
    }

    /// <summary>In a Cubase folder it is in Presets; next to a loose copy it may sit in the same folder.</summary>
    public static string? FindPresets(string defaultsPath)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(defaultsPath))!;
        return new[] { Path.Combine(dir, "Presets", "RAMPresets.xml"), Path.Combine(dir, "RAMPresets.xml") }.FirstOrDefault(File.Exists);
    }

    public void OpenLibraryOnly() => Editor.Load(LoadLibrary());

    public void Open(string defaultsPath)
    {
        var (palettes, presetsPath, factory, sync) = ReadFiles(defaultsPath, FindPresets(defaultsPath));
        if (palettes.Count == 0) throw new InvalidDataException("No color palettes were found in this file. Is it a Cubase or Nuendo Defaults.xml?");
        DefaultsPath = Path.GetFullPath(defaultsPath); PresetsPath = presetsPath; FactoryColors = factory; DefaultSetOutOfSync = sync;
        _signature = Signature(palettes);
        _stamp = Stamp();
        Editor.Load(palettes.Concat(LoadLibrary()));
    }

    private (DateTime, DateTime) Stamp() => (File.GetLastWriteTimeUtc(DefaultsPath!), PresetsPath == null ? default : File.GetLastWriteTimeUtc(PresetsPath));

    /// <summary>True when another program, normally Cubase itself, changed the palettes since they were opened or saved here.</summary>
    public bool ChangedOnDisk()
    {
        if (DefaultsPath == null) return false;
        var now = Stamp();
        if (now == _stamp) return false;
        if (Signature(ReadFiles(DefaultsPath, PresetsPath).Item1) != _signature) return true;
        _stamp = now;
        return false;
    }

    private static string Signature(IEnumerable<Palette> p) =>
        string.Join("\n\n", p.Select(x => $"{x.SetKey}|{x.PresetKey}\n{string.Join('\n', x.Colors.Select(c => c.Argb + c.Name))}"));

    private static (List<Palette>, string?, ImmutableList<ColorEntry>, bool) ReadFiles(string defaults, string? presets)
    {
        var (text, _) = Read(defaults);
        var root = CubaseXml.Parse(text);
        // Defaults.xml also holds small sets for other parts of Cubase (Score, Pattern Editor, ...). They are left alone.
        var list = CubaseXml.ReadSets(text, root).Where(s => s.Key == EventColors).Select(s => new Palette(Guid.NewGuid(), s.Key, s.Colors, SetKey: s.Key)).ToList();

        bool outOfSync = false;
        if (presets != null)
        {
            var (ptext, _) = Read(presets);
            var sets = CubaseXml.ReadPresets(ptext, CubaseXml.Parse(ptext));
            if (sets.Count == 0) presets = null; // Cubase 15 and older: the file exists but holds no color sets.
            int? def = CubaseXml.DefaultPresetIndex(root);
            for (int i = 0; i < sets.Count; i++)
            {
                if (i == def && list.Count > 0 && list[0].SetKey == EventColors)
                {
                    // Cubase 16 goes by the index and does not keep Event Colors in step with it. As long as some set still holds
                    // those colors nothing gets lost, so show the default set once instead of a confusing duplicate.
                    if (sets.Any(s => list[0].SameColors(s.Colors)))
                    {
                        list[0] = list[0] with { Name = sets[i].Key, Colors = sets[i].Colors, PresetKey = sets[i].Key, IsPreset = true };
                        continue;
                    }
                    outOfSync = true;
                }
                list.Add(new Palette(Guid.NewGuid(), sets[i].Key, sets[i].Colors, PresetKey: sets[i].Key, IsPreset: true));
            }
        }
        return (list, presets, CubaseXml.ReadFactoryColors(text, root), outOfSync);
    }

    /// <summary>False when only the library differs from the last save; then the Cubase files are not touched.</summary>
    public bool CubaseChanged => Editor.Palettes.Any(p => !p.IsLibrary && (Editor.FindSaved(p.Key) is not { } o || !o.SameAs(p))) || Editor.Saved.Any(p => !p.IsLibrary && Editor.Find(p.Key) == null);

    public Palette? Default => Editor.Palettes.Find(p => p.SetKey != null);

    /// <summary>
    /// Makes a palette the one Cubase starts from: its colors go to Event Colors in Defaults.xml, and for Cubase 16 it becomes the default color set.
    /// A library palette is copied, so the library keeps its own. Returns the palette that is now the default.
    /// </summary>
    public Guid SetAsDefault(Guid key)
    {
        if (Editor.Find(key) is not { SetKey: null } p || Default is not { } old) return key;
        if (PresetsPath == null)
        {
            Editor.SetColors(old.Key, p.Colors.Select(c => c.Copy()).ToImmutableList());
            return old.Key;
        }
        var list = old.IsPreset ? Editor.Palettes.Replace(old, old with { SetKey = null }) : Editor.Palettes.Remove(old);
        var next = p.IsPreset ? p with { SetKey = EventColors }
            : new Palette(Guid.NewGuid(), p.Name, p.Colors.Select(c => c.Copy()).ToImmutableList(), SetKey: EventColors, IsPreset: true);
        Editor.Apply(p.IsPreset ? list.Replace(p, next) : list.Add(next));
        return next.Key;
    }

    /// <summary>
    /// Moves a palette from the library to the Cubase 16 color sets, or back. The active set and the set Cubase ships with have to stay in Cubase.
    /// It gets a new key, so that saving sees that it left the place where it was. Returns the key.
    /// </summary>
    public Guid MovePalette(Guid key, string name)
    {
        if (Editor.Find(key) is not { } p || !(p.IsLibrary ? PresetsPath != null : p.CanDelete)) return key;
        var moved = new Palette(Guid.NewGuid(), name, p.Colors, IsPreset: p.IsLibrary);
        Editor.Apply(Editor.Palettes.Remove(p).Add(moved));
        return moved.Key;
    }

    /// <summary>Puts the 16 colors Cubase ships with back into a palette.</summary>
    public void FactoryReset(Guid key)
    {
        if (FactoryColors.Count > 0) Editor.SetColors(key, FactoryColors.Select(c => c.Copy()).ToImmutableList());
    }

    public sealed record SaveResult(string? BackupFolder, IReadOnlyList<string> Written);

    /// <summary>
    /// Merges the palettes into the files as they are on disk now, so settings Cubase saved in the meantime survive.
    /// Order: build and verify everything, back up, then replace the files.
    /// </summary>
    public SaveResult Save(bool overwriteChangedPalettes = false, DateTime? now = null)
    {
        foreach (var p in Editor.Palettes)
        {
            if (p.Colors.Count == 0) throw new InvalidOperationException($"\"{p.DisplayName}\" has no colors. Add at least one color or delete the palette.");
            if (string.IsNullOrWhiteSpace(p.Name)) throw new InvalidOperationException("Every palette needs a name.");
        }
        var names = Editor.Palettes.Where(p => p.IsPreset).GroupBy(p => p.Name).FirstOrDefault(g => g.Count() > 1);
        if (names != null) throw new InvalidOperationException($"Two Cubase color sets are called \"{names.Key}\". Rename one of them.");

        var jobs = new List<(string Path, string Text, bool Bom)>();
        if (DefaultsPath != null && CubaseChanged)
        {
            if (!overwriteChangedPalettes && Signature(ReadFiles(DefaultsPath, PresetsPath).Item1) != _signature)
                throw new PalettesChangedOnDiskException(Path.GetFileName(DefaultsPath));
            int? index = null;
            if (PresetsPath != null)
            {
                var (t, bom) = Read(PresetsPath);
                var keep = Editor.Palettes.Select(p => p.PresetKey).ToHashSet();
                var removed = Editor.Saved.Where(p => p.PresetKey != null && !keep.Contains(p.PresetKey)).Select(p => p.PresetKey!).ToHashSet();
                string n = CubaseXml.WritePresets(t, Editor.Palettes, removed, out index);
                if (index == null && DefaultSetOutOfSync && removed.Count > 0) index = ShiftedIndex(t, n);
                if (n != t) jobs.Add((PresetsPath, n, bom));
            }
            var (dt, dbom) = Read(DefaultsPath);
            // Cubase can leave Event Colors different from the active set. Only bring them in step when the active palette itself changed,
            // or when no set would hold the colors in Event Colors any more.
            var write = Editor.Palettes;
            if (Default is { IsPreset: true } act && Editor.FindSaved(act.Key) is { } was && was.SameAs(act)
                && CubaseXml.ReadSets(dt, CubaseXml.Parse(dt)).Find(s => s.Key == EventColors) is { } ev && write.Any(p => p.IsPreset && p.SameColors(ev.Colors)))
                write = write.Replace(act, act with { SetKey = null });
            string d = CubaseXml.WriteDefaults(dt, write, index);
            if (d != dt) jobs.Insert(0, (DefaultsPath, d, dbom));
        }

        string? backup = jobs.Count > 0 ? WriteWithBackup(PaletteBackups, jobs, now ?? DateTime.Now) : null;
        SaveLibrary();

        // A new or renamed set is from now on known by its name in the file.
        var saved = Editor.Palettes.Select(p => p.IsPreset ? p with { PresetKey = p.Name } : p).ToList();
        Editor.MarkSaved(saved);
        if (saved.Any(p => p.SetKey != null && p.IsPreset)) DefaultSetOutOfSync = false;
        if (DefaultsPath != null) { _signature = Signature(ReadFiles(DefaultsPath, PresetsPath).Item1); _stamp = Stamp(); }
        return new SaveResult(backup, jobs.Select(j => j.Path).ToList());
    }

    private int? ShiftedIndex(string before, string after)
    {
        var (dt, _) = Read(DefaultsPath!);
        var old = CubaseXml.ReadPresets(before, CubaseXml.Parse(before));
        if (CubaseXml.DefaultPresetIndex(CubaseXml.Parse(dt)) is not { } i || i < 0 || i >= old.Count) return null;
        string name = Editor.Palettes.Find(p => p.PresetKey == old[i].Key)?.Name ?? "Default";
        int at = CubaseXml.ReadPresets(after, CubaseXml.Parse(after)).FindIndex(s => s.Key == name);
        return at < 0 ? 0 : at;
    }

    private string WriteWithBackup(string kind, List<(string Path, string Text, bool Bom)> jobs, DateTime now)
    {
        string root = Path.Combine(BackupRoot!, kind), dir = Path.Combine(root, now.ToString("yyyy-MM-dd_HHmmss"));
        for (int i = 2; Directory.Exists(dir); i++) dir = Path.Combine(root, $"{now:yyyy-MM-dd_HHmmss}_{i}");
        try { Directory.CreateDirectory(dir); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { throw new IOException($"The backup folder cannot be used, so nothing was saved:\n{root}\n\nCheck that the drive is connected, or choose another backup location in Options.", x); }
        foreach (var j in jobs)
        {
            string b = Path.Combine(dir, Path.GetFileName(j.Path));
            File.Copy(j.Path, b);
            if (!File.ReadAllBytes(b).AsSpan().SequenceEqual(File.ReadAllBytes(j.Path))) throw new IOException("The backup could not be verified. Nothing was saved.");
        }
        var done = new List<string>();
        try
        {
            foreach (var j in jobs)
            {
                string tmp = j.Path + ".tmp";
                File.WriteAllText(tmp, j.Text, new UTF8Encoding(j.Bom));
                File.Move(tmp, j.Path, true);
                done.Add(j.Path);
            }
        }
        catch
        {
            // Keep the pair consistent: put back what was already replaced.
            foreach (var p in done) File.Copy(Path.Combine(dir, Path.GetFileName(p)), p, true);
            foreach (var j in jobs) if (File.Exists(j.Path + ".tmp")) File.Delete(j.Path + ".tmp");
            throw;
        }
        return dir;
    }

    // ---------- the macro ----------

    /// <summary>The key commands of the opened Cubase version, or null when they are not next to Defaults.xml.</summary>
    public string? KeyCommandsPath => DefaultsPath != null && Path.Combine(Path.GetDirectoryName(DefaultsPath)!, Macros.FileName) is var f && File.Exists(f) ? f : null;

    public bool MacroChanges(string name, IReadOnlyList<string> presets) => KeyCommandsPath is { } f && Read(f).Item1 is var t && Macros.Write(t, name, presets) != t;
    /// <summary>All macros in Cubase, also those of the user.</summary>
    public List<(string Name, List<string> Steps)> ReadMacros() => KeyCommandsPath is { } f ? Macros.Read(Read(f).Item1) : [];

    /// <summary>Backs up Key Commands.xml and puts the macro in it. Returns the backup folder, or null when nothing had to change.</summary>
    public string? SaveMacro(string name, IReadOnlyList<string> presets, DateTime? now = null)
    {
        var (t, bom) = Read(KeyCommandsPath!);
        string n = Macros.Write(t, name, presets);
        return n == t ? null : WriteWithBackup(KeyBackups, [(KeyCommandsPath!, n, bom)], now ?? DateTime.Now);
    }

    // ---------- library ----------

    private sealed record LibColor(string Name, string Color);
    private sealed record LibPalette(string Name, List<LibColor> Colors);

    private List<Palette> LoadLibrary()
    {
        if (!File.Exists(libraryPath)) return [];
        var data = JsonSerializer.Deserialize<List<LibPalette>>(File.ReadAllText(libraryPath)) ?? [];
        return data.Select(p => new Palette(Guid.NewGuid(), p.Name, p.Colors.Select(c => ColorEntry.New(ColorMath.TryParseHex(c.Color, out var v) ? v : 0xFF000000u, c.Name)).ToImmutableList())).ToList();
    }

    private void SaveLibrary()
    {
        var lib = Editor.Palettes.Where(p => p.IsLibrary).ToList();
        if (lib.Count == 0 && !File.Exists(libraryPath)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(libraryPath)!);
        string json = JsonSerializer.Serialize(lib.Select(p => new LibPalette(p.Name, p.Colors.Select(c => new LibColor(c.Name, ColorMath.Hex(c.Argb))).ToList())), new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(libraryPath + ".tmp", json);
        File.Move(libraryPath + ".tmp", libraryPath, true);
    }
}
