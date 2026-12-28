# Cubase Palette Editor

Windows desktop app (WPF, .NET 10) for the track color palettes of Cubase and Nuendo. The Help button in the app explains how to use it.

- `Core`  reading and writing the XML, list operations, predefined palettes
- `App`   the windows (`MainWindow.Actions.cs`: filter, dividers, adding several, palette actions; `HelpWindow.cs`: help and about text)
- `Tests` run `dotnet run -- <Cubase settings folder>`; works on copies, never on the originals

Build: `dotnet publish App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out`

Build with .NET included: `dotnet publish App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out-full`

Copyright © 2026 Skippy Studio. PolyForm Noncommercial License 1.0.0: https://polyformproject.org/licenses/noncommercial/1.0.0/

Files:
- Defaults.xml holds six color lists. The app edits only Event Colors (the track colors) and leaves the other five as they are.
- Cubase 16 also keeps color sets in Presets\RAMPresets.xml. DefaultPresetIndex in Defaults.xml says which one is the default, counting from 0. Cubase itself does not keep Event Colors equal to the default set; the app writes both when the active palette changes. Confirmed 2026-12-28: choosing the second set in Cubase made Cubase write index 1 and leave Event Colors as it was.
- Factory reset works on the selected palette and uses the 16 colors that Defaults.xml stores as DefSet.
- Every save first copies the old files to `Palette Backups\<date_time>` next to Defaults.xml, or to `<own location>\<Cubase folder name>\<date_time>` when set in Options.
- Library palettes: Documents\Cubase Palette Editor\Library.json.
- Cubase keeps the color sets in memory and rewrites both files when it closes. The app therefore refuses to save while the same version runs, and reloads when the files changed on disk.
- Options (backup location, divider text and color): Documents\Cubase Palette Editor\Options.json.
