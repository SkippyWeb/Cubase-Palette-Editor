namespace PaletteEditor.Core;

/// <summary>A predefined palette: a handful of key colors, expanded to any size, or a fixed named list.</summary>
public sealed record Predefined(string Name, string Description, uint[] Keys, bool Fixed = false, string[]? Names = null)
{
    public List<ColorEntry> Build(int count)
    {
        if (Fixed) return Keys.Select((c, i) => ColorEntry.New(c, Names != null ? Names[i] : $"{Name} {i + 1}")).ToList();
        // Small palettes are plain hues; larger ones are rows of one hue running from dark to light.
        int shades = count <= 16 ? 1 : count <= 32 ? 4 : 8, rows = (count + shades - 1) / shades;
        var r = new List<ColorEntry>(count);
        for (int i = 0; i < count; i++)
        {
            double at = rows <= 1 ? 0 : (i / shades) * (Keys.Length - 1) / (double)(rows - 1);
            int k = Math.Min((int)at, Keys.Length - 1);
            uint c = ColorMath.Mix(Keys[k], Keys[Math.Min(k + 1, Keys.Length - 1)], at - k);
            if (shades > 1)
            {
                var lab = ColorMath.ToOklab(c);
                double t = (i % shades) / (double)(shades - 1); // 0 dark .. 1 light
                double L = Math.Clamp(lab.L - 0.20 + 0.40 * t, 0.22, 0.95), chroma = 1 - 0.45 * Math.Abs(t - 0.5) * 2;
                c = ColorMath.FromOklab(L, lab.A * chroma, lab.B * chroma);
            }
            r.Add(ColorEntry.New(c, $"{Name} {i + 1}"));
        }
        return r;
    }

    private static Predefined P(string name, string desc, params uint[] rgb) => new(name, desc, rgb.Select(c => c | 0xFF000000u).ToArray());

    private static Predefined Groups(string name, string desc, params (string Group, uint Color, string[] Parts)[] groups)
    {
        var colors = new List<uint>(); var names = new List<string>();
        foreach (var (g, c, parts) in groups)
        {
            var lab = ColorMath.ToOklab(c);
            for (int i = 0; i < parts.Length; i++)
            {
                double t = parts.Length == 1 ? 0.5 : i / (double)(parts.Length - 1);
                colors.Add(ColorMath.FromOklab(Math.Clamp(lab.L - 0.12 + 0.24 * t, 0.25, 0.94), lab.A, lab.B));
                names.Add(parts[i].Length == 0 ? g : $"{g} - {parts[i]}");
            }
        }
        return new Predefined(name, desc, [.. colors], true, [.. names]);
    }

    public static readonly IReadOnlyList<Predefined> All =
    [
        P("Vivid", "Full rainbow, strong and saturated", 0xE8303A, 0xF2762E, 0xF5B82E, 0x9CCB3B, 0x2FB45A, 0x1FB5A8, 0x2B9BE0, 0x3F63E0, 0x7A4BE0, 0xB945D6, 0xE0459E),
        P("Pastel", "Soft rainbow, easy on the eyes", 0xF3A6A6, 0xF6C49A, 0xF5E29C, 0xC7E3A1, 0xA0DDB6, 0x9BD9DB, 0xA3C4F0, 0xB8B0F0, 0xD9AEEC, 0xF0AED0),
        P("Muted", "Greyed rainbow that leaves the focus on the audio", 0xA65B5B, 0xAB7752, 0xA8935A, 0x7F9660, 0x5B9075, 0x588F96, 0x5E7CA3, 0x7369A3, 0x91629C, 0xA35F82),
        P("Dark studio", "Deep tones for a dark workspace", 0x6E2430, 0x7A431F, 0x74601F, 0x40622A, 0x1F5F4B, 0x1F5866, 0x26457A, 0x3E3380, 0x5E2B75, 0x73295A),
        P("Neon", "Glowing, high energy", 0xFF2D6F, 0xFF7A1A, 0xFFE81A, 0x6BFF2D, 0x14FFB1, 0x1AD9FF, 0x3D6BFF, 0xA13DFF, 0xFF3DF2),
        P("Greyscale", "Black to white", 0x3A3A3A, 0x707070, 0xA0A0A0, 0xD0D0D0),
        P("Metal", "Steel, copper, brass and iron", 0x5C6B78, 0x8C9AA6, 0xB87348, 0xC9A24B, 0x7E7468, 0x4F565E),
        P("Wood", "Walnut, oak, birch and mahogany", 0x4A2E1F, 0x7B4B2A, 0xA8743F, 0xD2A76C, 0x8E3F2B, 0x5D3A2A),
        P("Forest", "Pine, moss, fern and bark", 0x1F4D36, 0x3E7A3F, 0x7FA046, 0xB5B35C, 0x7A5C38, 0x3B5E57),
        P("Ocean", "Deep blue to shallow turquoise", 0x14305E, 0x1F5C99, 0x2B8CC4, 0x33B5C2, 0x6BD1B5, 0x3B7F96),
        P("Berries", "Raspberry, plum and blueberry", 0xC22F5B, 0x8E2A5E, 0x6B2F7E, 0x46408F, 0x9E3FA0, 0xD9607E),
        P("Desert", "Sand, terracotta and dusk", 0xD9B26F, 0xC9824A, 0xB3533A, 0x8A3F4A, 0x6A4A73, 0x9C8A6B),
        P("Spring", "Blossom and fresh green", 0xF08FB0, 0xF7C1A1, 0xF2E27A, 0xA5D46A, 0x66C296, 0x86C5E8),
        P("Summer", "Sun, sea and citrus", 0xFF6B4A, 0xFFA62E, 0xFFD94A, 0x5CCB7A, 0x1FB8C9, 0x2C7FD6),
        P("Autumn", "Rust, amber and olive", 0x8E2F22, 0xC4542A, 0xDE8B2D, 0xCFAE3D, 0x7F8038, 0x5F4530),
        P("Winter", "Ice, slate and berry", 0xB9D7E8, 0x7FA9C9, 0x4E719E, 0x3A4470, 0x74618F, 0x9E3E54),
        new("Color-blind friendly", "Eight colors that stay distinct (Okabe-Ito)", [0xFFE69F00, 0xFF56B4E9, 0xFF009E73, 0xFFF0E442, 0xFF0072B2, 0xFFD55E00, 0xFFCC79A7, 0xFF000000], true,
            ["Orange", "Sky blue", "Bluish green", "Yellow", "Blue", "Vermillion", "Reddish purple", "Black"]),
        Groups("Orchestra", "Named colors per orchestral section",
            ("Strings", 0xB5473C, ["Folder", "Violins 1", "Violins 2", "Violas", "Cellos", "Basses"]),
            ("Woodwinds", 0x4E9A57, ["Folder", "Piccolo", "Flutes", "Oboes", "Clarinets", "Bassoons"]),
            ("Brass", 0xD19A32, ["Folder", "Horns", "Trumpets", "Trombones", "Tuba"]),
            ("Percussion", 0x8A6A4F, ["Folder", "Timpani", "Drums", "Metals", "Tuned"]),
            ("Keys", 0x3F7FB8, ["Folder", "Piano", "Celesta", "Harp"]),
            ("Choir", 0x8C5BB0, ["Folder", "Sopranos", "Altos", "Tenors", "Basses"]),
            ("Solo", 0xC9558C, ["Strings", "Winds", "Voice"]),
            ("Mix", 0x7C8791, ["Reference", "Stems", "Master"])),
        Groups("Band and pop", "Named colors for a typical song project",
            ("Vocals", 0xD9485F, ["Folder", "Lead", "Double", "Backing", "Ad-libs"]),
            ("Drums", 0xD98A2B, ["Folder", "Kick", "Snare", "Toms", "Hats", "Overheads", "Loops"]),
            ("Percussion", 0xC2A83A, ["Shakers", "Hand drums"]),
            ("Bass", 0x4C9A4F, ["Folder", "Electric", "Synth", "Sub"]),
            ("Guitars", 0x2F9E94, ["Folder", "Acoustic", "Clean", "Rhythm", "Lead"]),
            ("Keys", 0x3F7ECF, ["Folder", "Piano", "Organ", "E-piano"]),
            ("Synths", 0x7759CF, ["Folder", "Lead", "Pad", "Arp", "Pluck"]),
            ("FX", 0xB352B8, ["Risers", "Impacts", "Ambience"]),
            ("Mix", 0x7C8791, ["Groups", "Returns", "Reference", "Master"])),
    ];
}
