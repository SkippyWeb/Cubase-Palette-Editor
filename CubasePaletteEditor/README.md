# Cubase Palette Editor

Windows desktop app (WPF, .NET 10) for the track color palettes of Cubase and Nuendo. The Help button in the app explains how to use it.

- `Core`  reading and writing the XML, list operations, predefined palettes
- `App`   the windows (`MainWindow.Actions.cs`: filter, dividers, adding several, palette actions; `HelpWindow.cs`: help and about text)
- `Tests` run `dotnet run -- <Cubase settings folder>`; works on copies, never on the originals

Build: `dotnet publish App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out`

Build with .NET included: `dotnet publish App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out-full`

Copyright © 2026 Skippy Studio. PolyForm Noncommercial License 1.0.0: https://polyformproject.org/licenses/noncommercial/1.0.0

Files:
- Defaults.xml holds six color lists. The app edits only Event Colors (the track colors) and leaves the other five as they are.
- Cubase 16 also keeps color sets in Presets\RAMPresets.xml. DefaultPresetIndex in Defaults.xml says which one is the default, counting from 0. Cubase itself does not keep Event Colors equal to the default set; the app writes both when the active palette changes. Confirmed 2026-12-28: choosing the second set in Cubase made Cubase write index 1 and leave Event Colors as it was.
- Factory reset works on the selected palette and uses the 16 colors that Defaults.xml stores as DefSet.
- Every save first copies the old files to `CPE Backups\Palettes\<date_time>` next to Defaults.xml; `CPE Backups\Key Commands\<date_time>` holds the copy from before a macro was written. With an own location in Options they go to `<own location>\<Cubase folder name>\Palettes` and `...\Key Commands`. Up to 1.1 the folder was `Palette Backups`; the app leaves it alone.
- Palettes in the Archive (called library in the source code): Documents\Cubase Palette Editor\Library.json.
- Cubase keeps the color sets in memory and rewrites both files when it closes. The app therefore refuses to save while the same version runs, and reloads when the files changed on disk.
- Options (backup location, divider text and color, check for new versions): Documents\Cubase Palette Editor\Options.json.
- New versions: `Core/Updates.cs` reads the tag of the latest GitHub release, at most once a day, and keeps it in Documents\Cubase Palette Editor\Updates.json. The tag has to be a plain version number, such as V1.3; other tags are ignored. The version of the app itself is in `App/App.csproj`.
- Keywords for PLE presets: Documents\Cubase Palette Editor\TrackRules.json. Presets are written to Documents\Steinberg\Cubase\User Presets\Project Logical Editor\CPE (`Core/PlePresets.cs`); a preset holds its rule as XML and as a binary block.
- The macro: `Core/Macros.cs` adds it to Key Commands.xml next to Defaults.xml, both in the list of macros and in the commands of the category Macro (which holds its key). A new name adds a macro; only a macro with the same name that is made of CPE presets is ever replaced. Every macro has its own presets, with its code at the end of the name (`PlePresets.CodeFor`); presets outside the macro have no code. Presets that another macro uses, in any Cubase version, are never changed or deleted. `CleanUpWindow.cs` lists the presets with the macros that use them and moves unused ones to `CPE Backups\PLE Presets`. Media type codes are the positions in the list Media Type of Cubase 16 (0 Audio to 14 VCA; no Instrument, those tracks count as MIDI), see `MediaTypes` in `Core/PlePresets.cs`.
