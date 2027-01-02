using System.Text.Json;

namespace PaletteEditor.Core;

/// <summary>The user's choices from the Options window. BackupFolder null means: next to Defaults.xml.</summary>
public sealed record Options(string? BackupFolder = null, string DividerText = ColorEntry.DefaultDividerText, uint DividerColor = ColorEntry.DefaultDividerColor, Kinds TrackKinds = Kinds.Standard, bool CheckUpdates = true)
{
    private sealed record Stored(string? BackupFolder, string? DividerText, string? DividerColor, string? TrackKinds, bool? CheckUpdates);

    /// <summary>A missing or damaged file gives the defaults; the options are never a reason not to start.</summary>
    public static Options Load(string path)
    {
        try
        {
            if (!File.Exists(path) || JsonSerializer.Deserialize<Stored>(File.ReadAllText(path)) is not { } s) return new();
            return new(string.IsNullOrWhiteSpace(s.BackupFolder) ? null : s.BackupFolder,
                string.IsNullOrWhiteSpace(s.DividerText) ? ColorEntry.DefaultDividerText : CubaseXml.Clean(s.DividerText),
                ColorMath.TryParseHex(s.DividerColor, out var c) ? c : ColorEntry.DefaultDividerColor,
                RuleBook.ReadKinds(s.TrackKinds) is var k && k != Kinds.None ? k : Kinds.Standard, s.CheckUpdates ?? true);
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new Stored(BackupFolder, DividerText, ColorMath.Hex(DividerColor), TrackKinds.ToString(), CheckUpdates), new JsonSerializerOptions { WriteIndented = true }));
        File.Move(path + ".tmp", path, true);
    }
}