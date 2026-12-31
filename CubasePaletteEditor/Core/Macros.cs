namespace PaletteEditor.Core;

/// <summary>A macro in one of the files with key commands.</summary>
public sealed record MacroUse(string File, string Name, List<string> Steps);

/// <summary>
/// The macro that runs the presets, in Key Commands.xml of Cubase. That file also holds all key commands of the user,
/// so only the pieces of text that belong to this one macro are touched.
/// </summary>
public static class Macros
{
    public const string FileName = "Key Commands.xml";
    private const string PresetCategory = "Process Project Logical Editor";

    private static string? NameOf(XNode2 item) => item.Child("string", "Name")?["value"];
    private static XNode2? ListOf(XNode2 root) => root.Children.Find(c => c.Tag == "KeyCommands")?.Child("list", "Macros");
    private static IEnumerable<XNode2> Steps(XNode2 macro) => macro.Child("list", "Commands")?.Children.Where(c => c.Tag == "item") ?? [];

    /// <summary>Made by this app: it runs presets of this app and nothing else.</summary>
    private static bool IsOurs(XNode2 macro) => Steps(macro).Any() && Steps(macro).All(s => s.Child("string", "Category")?["value"] == PresetCategory && NameOf(s)?.StartsWith(PlePresets.Prefix) == true);

    public static List<(string Name, List<string> Steps)> Read(string text) =>
        (ListOf(CubaseXml.Parse(text))?.Children.Where(c => c.Tag == "item") ?? []).Select(m => (NameOf(m) ?? "", Steps(m).Select(s => NameOf(s) ?? "").ToList())).ToList();

    /// <summary>Presets of the Project Logical Editor that have a key command of their own.</summary>
    public static List<string> WithKey(string text) =>
        (CubaseXml.Parse(text).Children.Find(c => c.Tag == "KeyCommands")?.Child("list", "Categories")?.Children.Find(c => NameOf(c) == PresetCategory)?.Child("list", "Commands")?.Children ?? [])
            .Where(c => c.Children.Any(k => k["name"] == "Key")).Select(c => NameOf(c) ?? "").ToList();

    /// <summary>
    /// Returns the text with the macro in it. A macro of this app with the same name is replaced and keeps its key command; with a new name a macro is added.
    /// Macros with another name never change. Without presets or without a name nothing changes.
    /// </summary>
    public static string Write(string text, string name, IReadOnlyList<string> presets)
    {
        if (name == "" || presets.Count == 0) return text;
        var root = CubaseXml.Parse(text);
        var keys = root.Children.Find(c => c.Tag == "KeyCommands") ?? throw new InvalidDataException($"{FileName} is not a list of key commands of Cubase.");
        var categories = keys.Child("list", "Categories")?.Children ?? [];
        if (!categories.Any(c => NameOf(c) == PresetCategory)) throw new InvalidDataException($"The commands of the Project Logical Editor were not found in {FileName}.");
        var macros = ListOf(root);
        var names = categories.Find(c => NameOf(c) == "Macro")?.Child("list", "Commands"); // the commands that can have a key
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        XNode2? Macro(string n) => n == "" ? null : macros?.Children.Find(m => NameOf(m) == n);
        XNode2? Command(string n) => names?.Children.Find(c => NameOf(c) == n);

        var now = Macro(name);
        var edits = new List<(int From, int To, string Text)>();
        if (now != null)
        {
            if (!IsOurs(now)) throw new InvalidOperationException($"There is already another macro called \"{name}\", which was not made by this app. Choose a different name.");
            Replace(now, Body(Indent(now), name));
            AddCommand();
        }
        else
        {
            if (macros == null) { string i = "   "; edits.Add((keys.InnerEnd, keys.InnerEnd, $"{i}<list name=\"Macros\" type=\"list\">{nl}{i}   {Body(i + "   ", name)}{nl}{i}</list>{nl}")); }
            else Append(macros, i => Body(i, name));
            AddCommand();
        }

        string result = text;
        foreach (var (from, to, t) in edits.OrderByDescending(e => e.From)) result = result[..from] + t + result[to..];
        if (Read(result).Find(m => m.Name == name).Steps?.SequenceEqual(presets) != true) throw new InvalidDataException($"The macro could not be added to {FileName}. Nothing was changed.");
        return result;

        string Value(string n, string v) => $"<string name=\"{n}\" value=\"{CubaseXml.Esc(v)}\"/>";
        string Body(string i, string n) =>
            $"<item>{nl}{i}   {Value("Name", n)}{nl}{i}   <list name=\"Commands\" type=\"list\">{nl}"
            + string.Concat(presets.Select(x => $"{i}      <item>{nl}{i}         {Value("Category", PresetCategory)}{nl}{i}         {Value("Name", x)}{nl}{i}      </item>{nl}"))
            + $"{i}   </list>{nl}{i}</item>";
        int LineStart(int at) { while (at > 0 && text[at - 1] is ' ' or '\t') at--; return at; }
        string Indent(XNode2 n) => text[LineStart(n.Start)..n.Start];
        void Replace(XNode2 n, string t) => edits.Add((n.Start, n.End, t));
        void Append(XNode2 list, Func<string, string> item)
        {
            string i = Indent(list);
            if (list.SelfClosed) Replace(list, $"<list name=\"{list["name"]}\" type=\"list\">{nl}{i}   {item(i + "   ")}{nl}{i}</list>");
            else if (list.Children.Count == 0) edits.Add((list.InnerStart, list.InnerEnd, $"{nl}{i}   {item(i + "   ")}{nl}{i}"));
            else edits.Add((list.Children[^1].End, list.Children[^1].End, $"{nl}{i}   {item(i + "   ")}"));
        }
        void AddCommand() { if (names != null && Command(name) == null) Append(names, i => $"<item>{nl}{i}   {Value("Name", name)}{nl}{i}</item>"); }
    }
}
