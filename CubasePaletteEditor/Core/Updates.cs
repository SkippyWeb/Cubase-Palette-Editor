using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PaletteEditor.Core;

/// <summary>Asks GitHub, at most once a day, for the number of the latest release. Remembers the answer in a small file. Nothing about the user is sent.</summary>
public sealed class Updates(string file)
{
    public const string Page = "https://github.com/SkippyWeb/Cubase-Palette-Editor/releases/latest";
    private const string Feed = "https://api.github.com/repos/SkippyWeb/Cubase-Palette-Editor/releases/latest";
    private sealed record Stored(string? Latest, DateTime Checked);

    /// <summary>"V1.3" and "1.3.0" are the same version. Anything that is not a plain version number gives null.</summary>
    public static Version? Parse(string? tag)
    {
        var m = Regex.Match(tag?.Trim() ?? "", @"^[Vv]?(\d{1,6})\.(\d{1,6})(?:\.(\d{1,6}))?(?:\.0)?$", RegexOptions.CultureInvariant);
        return !m.Success ? null : new(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
    }

    /// <summary>The way versions are written for people: 1.3, but 1.2.1.</summary>
    public static string Text(Version v) => v.Build > 0 ? v.ToString(3) : v.ToString(2);

    /// <summary>The version in GitHub's answer, or null when there is none in it.</summary>
    public static Version? Read(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            return d.RootElement.ValueKind == JsonValueKind.Object && d.RootElement.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? Parse(t.GetString()) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>The latest version found so far, from the file.</summary>
    public Version? Known => Parse(Load()?.Latest);

    public bool Due(DateTime nowUtc) => Load() is not { } s || nowUtc < s.Checked || nowUtc - s.Checked >= TimeSpan.FromDays(1);

    public void Remember(Version latest, DateTime nowUtc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new Stored(Text(latest), nowUtc)));
        File.Move(file + ".tmp", file, true);
    }

    /// <summary>Without internet, or with an unexpected answer, nothing changes and the next start tries again.</summary>
    public async Task Check()
    {
        if (!Due(DateTime.UtcNow)) return;
        try
        {
            using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1 << 20 };
            web.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Cubase-Palette-Editor", null)); // GitHub refuses requests without a name
            web.DefaultRequestHeaders.Accept.Add(new("application/vnd.github+json"));
            if (Read(await web.GetStringAsync(Feed).ConfigureAwait(false)) is { } v) Remember(v, DateTime.UtcNow);
        }
        catch (Exception x) when (x is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private Stored? Load()
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<Stored>(File.ReadAllText(file)) : null; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
