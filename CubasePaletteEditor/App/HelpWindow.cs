using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PaletteEditor;

/// <summary>Light pages for reading, while the rest of the app is dark.</summary>
internal static class Paper
{
    public static readonly System.Windows.Media.Brush Back = Ui.Brush(0xFFFFFFFF), Side = Ui.Brush(0xFFF1F3F6), Ink = Ui.Brush(0xFF1F2328), Link = Ui.Brush(0xFF0B5CAD), Dim = Ui.Brush(0xFF5B6470), Line = Ui.Brush(0xFFD0D5DC), Warn = Ui.Brush(0xFF9A4B00);
    public static void Use(Window w) { w.ThemeMode = ThemeMode.Light; w.Background = Back; w.Foreground = Ink; }

    public static Image Icon()
    {
        // The largest picture in the icon, so it stays sharp on every screen.
        var icon = BitmapDecoder.Create(new Uri("pack://application:,,,/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(x => x.PixelWidth);
        var image = new Image { Source = icon, Width = 80, Height = 80, Margin = new(0, 0, 0, 12) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }
}

public sealed class AboutWindow : Window
{
    public AboutWindow()
    {
        Paper.Use(this);
        Title = "About"; Width = 640; MaxHeight = SystemParameters.WorkArea.Height; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var s = new StackPanel { Margin = new(28, 24, 28, 22) };
        TextBlock.SetTextAlignment(s, TextAlignment.Center);
        s.Children.Add(Paper.Icon());
        s.Children.Add(new TextBlock { Text = "Cubase Palette Editor (CPE)", FontSize = 20, FontWeight = FontWeights.SemiBold });
        s.Children.Add(new TextBlock { Text = $"Version {Core.Updates.Text(Ui.Version)}, 2 January 27", Margin = new(0, 10, 0, 0) });
        s.Children.Add(new TextBlock { Text = "Made with C#, WPF and .NET 10", FontSize = 11.5, Foreground = Ui.Brush(0xFF5B6470), Margin = new(0, 2, 0, 0) });
        TextBlock Para(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new(0, 14, 0, 0) };
        s.Children.Add(new TextBlock(Link("www.skippystudio.nl", "https://www.skippystudio.nl")) { Margin = new(0, 8, 0, 0) });
        foreach (var text in new[]
        {
            "Copyright © 2026 Skippy Studio.",
            "This software is made available under the PolyForm Noncommercial License 1.0.0.",
            "You are free to use, study, modify and redistribute the software for non-commercial purposes, provided that the original copyright notice and licence terms are retained.",
            "Commercial use, including incorporation into commercial products or services, is prohibited without prior written permission from Skippy Studio.",
        })
            s.Children.Add(Para(text));
        var terms = Para("");
        terms.Inlines.Add("For the full licence terms, see:"); terms.Inlines.Add(new LineBreak()); terms.Inlines.Add(Link("https://polyformproject.org/licenses/noncommercial/1.0.0", "https://polyformproject.org/licenses/noncommercial/1.0.0"));
        s.Children.Add(terms);
        s.Children.Add(new Border { Height = 1, Background = Ui.Brush(0xFFD9DDE3), Margin = new(0, 18, 0, 2) });
        foreach (var text in new[]
        {
            "This application has been tested on Windows 11.",
            "This application has only been tested with Cubase Pro 16. Skippy Studio accepts no responsibility for any damage, data loss, unexpected behaviour, or other minor or major catastrophes resulting from the use of this application.",
            "If future updates of Cubase change the underlying data structure of Defaults.xml or RAMPresets.xml then this application may stop working.",
        })
            s.Children.Add(Para(text));
        var thanks = Para("This application was inspired by the Cubendo Palette Editor (");
        thanks.Inlines.Add(Link("PoundSound", "https://www.poundsound.uk/about/")); thanks.Inlines.Add(") from Marcus Dellicompagni.");
        s.Children.Add(thanks);
        s.Children.Add(new Button { Content = "Close", IsCancel = true, IsDefault = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 22, 0, 0) });
        Content = new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static Hyperlink Link(string text, string address)
    {
        var link = new Hyperlink(new Run(text)) { NavigateUri = new Uri(address), Foreground = Paper.Link };
        link.RequestNavigate += (_, e) => Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        return link;
    }
}

public sealed class HelpWindow : Window
{
    // A line that starts with "- " is a bullet; text before " :: " is shown in bold. "# " starts a small heading.
    private static readonly (string Title, string Text)[] Topics =
    [
        ("What this app does", """
            Cubase gives tracks and events a color from a list of colors. This app edits that list: the colors, their names and their order.
            Cubase keeps the list in a settings file called Defaults.xml. Cubase 16 can also hold several color sets, in a second file, Presets\RAMPresets.xml. The app opens both together, shows every color set and marks the one that is active in Cubase with a green label.
            Defaults.xml also contains small color lists for other parts of Cubase, such as the Score Editor. The app does not show those and leaves them unchanged.
            """),
        ("Getting started", """
            - 1. Close Cubase :: Cubase writes its own settings when it closes and would overwrite your changes. The app does not save to a Cubase version that is still running.
            - 2. Open :: Click Open and choose your Cubase version. The app finds the versions on this computer. You can also choose a Defaults.xml yourself.
            - 3. Edit :: Pick a palette on the left, a color in the middle, and change it on the right.
            - 4. Save :: The old files are backed up first. Then start Cubase again.
            """),
        ("Why tracks can change color", """
            A project can contain tracks that already use colors from a palette. Those tracks can change color in two situations.
            # You change the order of a palette
            If you insert, delete or move colors, the colors below them get another position in the list. Tracks that use these colors can then get a different color. The app warns you before this happens. Colors that moved show "was 15" in orange until you save.
            - Nothing shifts when you :: change a color or name, add to the end, or use Paste over or Paste color only.
            - Colors shift when you :: insert, delete, move, or cut colors that have others after them.
            # You switch to another palette in Cubase
            You might expect a track with the second color of the old palette to get the second color of the new one. Cubase does not work that way. It seems to look for the same color in the new palette, or for a similar one if that color is missing.
            This does not always go well. In our tests with Cubase Pro 16, some tracks got a clearly different color, even though their own color was also in the new palette. For example, a blue track became purple. Switching back to the first palette does not always restore the old colors.
            This happens inside Cubase, and this app cannot prevent it. Your palettes themselves do not change.
            # Restore the colors with PLE presets
            This is why the app can make PLE presets and a macro. After you switch to another palette, run the macro in Cubase: it colors your tracks again in one go. This works because a preset looks up its color by name, not by its position or its color value.
            - What you need :: The new palette must have colors with exactly the same names. A track gets its color back if its name contains one of the keywords of a preset in the macro. Other tracks do not change.
            - If the color itself differs :: A track gets the color that has that name in the new palette. For example, LEAD VOCAL can be yellow in one palette and blue in another.
            The page PLE presets explains how to make them.
            # What you can do
            - Before you switch :: Save a copy of your project.
            - In a new project :: Choose the palette before you start coloring the tracks.
            - After you switched :: Run your macro, and then check your track colors. Correct other tracks by hand.
            """),
        ("Editing colors", """
            Click a color. On the right you can drag in the color field and the hue bar, or type RGB, HSV or hex values. Changes show at once.
            - Several colors :: Select more with Shift or Ctrl. A new color then applies to all of them.
            - Back to the saved color :: Click the left half of the two-color bar.
            - Naming quickly :: Double-click a color or press F2, type the name, and press Enter to go to the next one.
            - Blend first to last :: Select three or more colors. The first and last stay; the ones in between become an even gradient. Dividers are skipped.
            """),
        ("Adding colors", """
            - Add to end :: One new color after the last. Nothing shifts.
            - Insert above :: One new color above the selection.
            - Insert below :: One new color below the selection.
            - Insert divider :: A row above the selection to separate sections. With nothing selected it goes to the end. Normally it is black with the name "---------------"; Options lets you choose another text and color.
            - Add several… :: Up to 256 colors at once: identical, shades from dark to light, or a gradient between two colors. You choose the name, numbering and place.
            """),
        ("Moving and copying", """
            - Drag :: Drag one or more selected colors to another position. Hold Ctrl to copy instead of move.
            - To another palette :: Drag the colors onto a palette on the left. They are copied to its end.
            - Copy, Cut, Paste insert :: Paste insert puts the colors below the selection, in this or another palette.
            - Paste over :: Replaces colors and their names from the first selected one on, so nothing shifts.
            - Paste color only :: Changes the color and keeps the name. If you copied one color, every selected row gets it. If you copied several, they go from the first selected row on, up to the end of the palette. Nothing shifts.
            - Move to… :: Type the position number where the selection should start.
            - To new palette… :: Copies or moves the selected colors to a palette of their own.
            """),
        ("List, Grid and Side by side", """
            - List :: Names with hex and RGB values.
            - Grid :: Color tiles, to judge the palette as a whole.
            - Side by side :: The same palette twice, each scrolling separately. Scroll one list to the start and the other to the end, then drag colors across. Both show the same palette, so a change appears in both.
            """),
        ("Filter", """
            Type part of a name in Filter, for example VOC, to see only colors with that text in their name. Capitals do not matter. Position numbers stay the real ones. Press Esc or Clear to see everything again.
            - PLE preset: all, yes or no :: Shows all colors, only colors that create a PLE preset, or only colors that do not.
            - In macro: all, yes or no :: The same for presets that are in the macro. You can combine both with a name. For example, PLE preset: yes and In macro: no shows the presets that the macro leaves out.
            Section dividers cannot have a preset, so they are hidden while one of these two is on yes or no. In the view List, the columns PLE and Macro show a green tick for the same two properties.
            - Copy filtered :: Copies every color the filter shows. Use Paste insert or Paste over in this or another palette.
            - To new palette…, next to the filter :: Copies or moves every color the filter shows to a palette of their own.
            - Delete filtered… :: Deletes every color the filter shows, after asking. For example, filter on "Color" to remove colors you never named. Check the list first: a name such as "Color FX" matches too.
            """),
        ("Palettes", """
            - New… :: Start from scratch, from a predefined palette or from an existing one. You can also recolor an existing palette and keep its names, positions and dividers.
            - Duplicate…, Rename…, Delete :: Work on the selected palette. The active palette cannot be deleted.
            - The palette named "Default" :: The color set that comes with Cubase 16. "Default" is only its name; it is active only if it has the green label. The line below it says whether it still has the 16 factory colors or was edited. You can change its colors, but not rename or delete it.
            - Set as Default :: Makes the selected palette the active one in Cubase. It gets the green label ACTIVE IN CUBASE.
            - Factory reset :: Puts the 16 standard Cubase colors back into the selected palette. Its current colors and names are replaced, so duplicate the palette first if you want to keep them.
            - Cubase palettes :: The palettes in Cubase itself. In Cubase 16 you can choose between them.
            - Archive :: Palettes that exist only in this app, for example to copy colors from.
            - Move to Archive :: Takes the selected palette out of Cubase and keeps it in the Archive. This is not possible for the active palette and for the palette named "Default". Use Duplicate to put a copy of those in the Archive.
            - Move to Cubase :: Moves the selected palette from the Archive to Cubase 16, where you can then choose it. Older versions of Cubase hold only one palette.
            """),
        ("PLE presets", """
            Cubase can color tracks by their name, with presets for its Project Logical Editor (PLE). This app can make those presets for you. A preset looks up its color by name, so it also works after you switch to another palette that has a color with exactly the same name.
            # Choose the colors
            Select a color and look at the bottom of the panel on the right.
            - Create a PLE preset for this color :: Turns the preset on.
            - Track name contains :: One or more keywords with commas between them, for example Bass, Sub 1, Bass Guitar. A track gets the color if its name contains one of them. The app starts with the name of the color, but a shorter word often works better.
            - Apply to these tracks :: One or more track types. They are the types of the list Media Type in the Project Logical Editor, plus Folder. That list has no separate type for instrument tracks: Cubase counts them as MIDI, so they share one tick box. In Options you choose which types are ticked at first.
            - Include this preset in the macro :: The macro runs all these presets with one command.
            The keywords are saved at once, separately from your palettes. They belong to the name of the color, so they count for every palette that has a color with that name. If you rename a color, the new name gets the same keywords.
            # Make the presets and the macro
            Click PLE at the top. You see all colors with a preset, and you can change everything here too. Type a track name to see which color it would get. Choose a name for the macro, or leave the name empty if you do not want one. Then click Create presets and macro.
            - Where they go :: Documents\Steinberg\Cubase\User Presets\Project Logical Editor\CPE. Your own presets in other folders are never changed.
            - If you turn a color off :: The next time you create the presets of a macro, the preset for that color is removed from it. Other macros keep theirs.
            - If you change such a preset in Cubase :: Create presets replaces it again. Save it under another name to keep it.
            - The macro :: This app puts it in Key Commands.xml, next to Defaults.xml, after making a backup of that file. Cubase must be closed for this. With a new name, a macro is added. With the name of a macro that this app made before, that macro and its presets are updated, and it keeps its key command. The PLE window tells you which of the two will happen. To remove a macro you no longer need, use the Key Commands window in Cubase.
            - Several macros :: Every macro has its own presets. Their names end with the code of that macro, for example CPE DRUM (K7QF). If you change keywords or track types and make a macro with a new name, your older macros keep working as they did. A preset that is not in the macro has no code.
            - Macros from version 1.2 :: Their presets have no code. They keep working. If you update such a macro, it gets its own presets with a code.
            # Clean up presets
            If you remove a macro in Cubase, its presets stay. Click PLE and then Clean up presets to see which presets are used, and by which macro. Tick the presets you no longer need and click Remove ticked presets. Close Cubase first.
            - What you can remove :: Only presets of this app that no macro and no key command uses, in any Cubase version on this computer. Presets that you made yourself are not in the list.
            - Putting them back :: The app first copies them to "CPE Backups", subfolder PLE Presets. To put them back, copy them to the folder CPE mentioned above and restart Cubase.
            # Use them in Cubase
            Start Cubase, or restart it if it was running. The macro is in Edit > Macros. In the Key Commands window you can give it a key command. The separate presets are in Project > Project Logical Editor, in the folder CPE.
            If a track matches two presets, the one that runs last decides the color. When one keyword is part of another, such as Bass and Bass Guitar, the macro runs the longer one later. The PLE window shows such cases, and tells you when you have to choose other keywords.
            """),
        ("Saving and backups", """
            Every save to Cubase first copies the old files to a new folder in "CPE Backups", next to Defaults.xml. The subfolder Palettes holds Defaults.xml and RAMPresets.xml. The subfolder Key Commands holds Key Commands.xml, which is copied before a macro is added or changed. The subfolder PLE Presets holds presets that you removed with Clean up presets. You can choose another location in Options. Each backup has its date and time as name. A message tells you where it is. Backups from version 1.1 and earlier are in the folder "Palette Backups" and stay there.
            To go back: close Cubase, click Backups, open Palettes and then the folder you want. Copy its Defaults.xml to the Cubase settings folder, and its RAMPresets.xml, if there is one, to the Presets folder inside it. To go back to earlier macros and key commands, open Key Commands instead and copy the file Key Commands.xml to the Cubase settings folder.
            If Cubase changes the palettes in its files while this app is open, the app shows the new situation as soon as you return to it. Unsaved changes are kept.
            Undo works until you save. After saving, use the backups.
            """),
        ("Options", """
            Click the cog-wheel at the top. Nothing changes until you click Save options.
            - Cubase files :: Shows which files are open, and the folder they are in. Open folder opens that folder in Windows. To open the files of another Cubase version, click Open in the main window.
            - Backups :: Shows where backups go. Normally that is the folder "CPE Backups" next to Defaults.xml. Click Browse to choose another folder, for example on another drive; each Cubase version then gets its own subfolder there. Use default folder brings the normal folder back. Existing backups stay where they are. If the folder cannot be reached, the app does not save and tells you.
            - Section dividers :: The text and color that Insert divider uses. Dividers already in your palettes do not change.
            - New versions :: When there is a newer version of this app, a green button appears at the top of the main window. Click it to open the download page. The app asks GitHub for the latest version number, at most once a day. It sends no data about your palettes or Cubase; GitHub only sees your IP address, as with any visit to a website. Without internet, nothing is shown. Untick the box if you do not want this.
            - PLE presets, track types ticked at first :: The types for a color that has no preset settings yet. Colors that already have settings do not change.
            - PLE presets, reset all colors :: Four buttons that change all colors at once, in all palettes: turn off all PLE presets, take all presets out of the macro, put all presets in the macro, or give every color the track types that are ticked above. This changes the settings in this app. To change the presets in Cubase as well, click PLE and create them again.
            """),
        ("Keyboard shortcuts", """
            - Ctrl+O / Ctrl+S :: Open / Save
            - Ctrl+Z / Ctrl+Y :: Undo / Redo
            - Ctrl+F :: Filter. Esc clears it.
            - Ctrl+A :: Select all colors in the list
            - Ctrl+C / Ctrl+X / Ctrl+V :: Copy / Cut / Paste insert
            - Ctrl+Shift+V :: Paste over
            - Ctrl+Alt+V :: Paste color only
            - Insert / Shift+Insert :: Insert a color above / below
            - Delete :: Delete the selection
            - Alt+Up / Alt+Down :: Move the selection
            - F2 :: Rename the color
            - F1 :: This help
            """),
    ];

    public HelpWindow()
    {
        Paper.Use(this);
        Title = "Help"; Width = 860; Height = 640; MinWidth = 620; MinHeight = 400; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var nav = new ListBox { Width = 230, BorderThickness = new(0), Background = Paper.Side, Padding = new(6, 10, 6, 10) };
        System.Windows.Automation.AutomationProperties.SetName(nav, "Help topics");
        foreach (var t in Topics) nav.Items.Add(t.Title);
        var page = new StackPanel { Margin = new(28, 22, 28, 28), MaxWidth = 620, HorizontalAlignment = HorizontalAlignment.Left };
        var scroll = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        nav.SelectionChanged += (_, _) => { if (nav.SelectedIndex >= 0) { Show(page, Topics[nav.SelectedIndex]); scroll.ScrollToTop(); } };
        var d = new DockPanel(); DockPanel.SetDock(nav, Dock.Left);
        d.Children.Add(nav); d.Children.Add(scroll);
        Content = d;
        nav.SelectedIndex = 0;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private static void Show(StackPanel page, (string Title, string Text) topic)
    {
        page.Children.Clear();
        if (topic == Topics[0]) { var icon = Paper.Icon(); icon.HorizontalAlignment = HorizontalAlignment.Left; page.Children.Add(icon); }
        page.Children.Add(new TextBlock { Text = topic.Title, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 12) });
        foreach (var line in topic.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            if (line.StartsWith("# ")) { page.Children.Add(new TextBlock { Text = line[2..], FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 6) }); continue; }
            bool bullet = line.StartsWith("- ");
            var b = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22, Margin = new(0, 0, 0, bullet ? 8 : 12) };
            string text = bullet ? line[2..] : line;
            int cut = bullet ? text.IndexOf(" :: ", StringComparison.Ordinal) : -1;
            if (cut > 0) { b.Inlines.Add(new Run(text[..cut]) { FontWeight = FontWeights.SemiBold }); b.Inlines.Add("   " + text[(cut + 4)..]); }
            else b.Inlines.Add(text);
            page.Children.Add(b);
        }
    }
}
