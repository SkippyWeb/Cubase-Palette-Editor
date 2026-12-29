<p align="center"><img src="docs/icon.png" width="96" alt="Cubase Palette Editor icon"></p>

<h1 align="center">Cubase Palette Editor (CPE)</h1>

<p align="center">Edit the track color palettes of Steinberg Cubase in a Windows app.<br><a href="https://www.skippystudio.nl">www.skippystudio.nl</a></p>



The **Cubase Palette Editor (CPE)** is a small Windows app for managing the track colors of Steinberg Cubase. It opens the color palettes that Cubase stores in its settings files and shows them as a clear list or grid. You can use it to change, name, sort and copy colors, and to separate them into sections with dividers. It also lets you keep several palettes side by side and choose which one is active in Cubase 16. This application was inspired by the [Cubendo Palette Editor](https://www.poundsound.uk/about/) from Marcus Dellicompagni

## What it does

- Change colors by RGB, HSV or hex value, or with the mouse, and rename them
- Add, insert (above or below), delete, move, copy and paste colors, also between palettes
- Paste only the color, without changing the name
- Add several colors at once: identical, shades or a gradient
- Insert dividers to separate sections, with your own text and color
- Filter by name, and copy, move or delete everything the filter shows
- Create, duplicate, rename and delete palettes, from scratch or from predefined ones
- Keep palettes in your own library, and move them between the library and Cubase 16
- See at a glance which palette is active in Cubase 16, choose another one, or go back to the 16 factory colors
- Get a warning before colors move to another position
- Get an automatic backup of the old files with every save, in a folder of your choice

## How to use it

1. **Close Cubase.** Cubase rewrites its settings when it closes and would overwrite your changes. The app does not save to a Cubase version that is still running.
2. Start the app, click **Open** and choose your Cubase version.
3. Edit your palettes.
4. Click **Save**. The old files are backed up first.
5. Start Cubase.

The [manual](docs/Cubase%20Palette%20Editor%20Manual.docx) describes every function. The [tutorial](docs/Cubase%20Palette%20Editor%20Tutorial.docx) takes you step by step through making your own palette. Both are Word documents.

## Why tracks can change color

Tracks in an existing project can change color in two situations:

- **You change the order of a palette.** If you insert, delete or move colors, tracks that use the shifted colors can get a different color. The app warns you before this happens. The safest way to add new colors is at the end of the list.
- **You switch to another palette in Cubase.** A track with the second color of the old palette does not simply get the second color of the new one. Cubase seems to look for the same color, or for a similar one if that color is missing. In tests with Cubase Pro 16 this sometimes went wrong, even when the same color was in both palettes: a blue track became purple, for example. Switching back does not always restore the old colors.

The second situation happens inside Cubase, and this app cannot prevent it. The palettes themselves do not change. Save a copy of your project before you switch palettes, and check the track colors afterwards.



## Restore a backup

Backups are in the folder `Palette Backups` in your Cubase settings folder, unless you chose another folder in Options. The **Backups** button opens it. Each backup has its date and time as name.

Close Cubase and copy the files from the backup back to where they came from:

- `Defaults.xml` to the Cubase settings folder, for example `%APPDATA%\Steinberg\Cubase 16_64`
- `RAMPresets.xml`, if there is one, to the `Presets` folder inside it

## Tested with

This application has been tested on Windows 11 and only with Cubase Pro 16. Skippy Studio accepts no responsibility for any damage, data loss, unexpected behaviour, or other minor or major catastrophes resulting from the use of this application.

If future updates of Cubase change the underlying data structure of `Defaults.xml` or `RAMPresets.xml` then this application may stop working.

## Build it yourself

The app is made with C#, WPF and .NET 10. You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
git clone https://github.com/SkippyWeb/Cubase-Palette-Editor.git
cd Cubase-Palette-Editor/CubasePaletteEditor
dotnet run --project App
```

The [developer notes](CubasePaletteEditor/README.md) describe the source code, the tests, how to build the executables and how Cubase stores its palettes.

## Licence

Copyright © 2026 Skippy Studio.

This software is made available under the [PolyForm Noncommercial License 1.0.0](https://polyformproject.org/licenses/noncommercial/1.0.0).

You are free to use, study, modify and redistribute the software for non-commercial purposes, provided that the original copyright notice and licence terms are retained. Commercial use, including incorporation into commercial products or services, is prohibited without prior written permission from Skippy Studio.

Cubase is a trademark of Steinberg Media Technologies GmbH. This application is not made or endorsed by Steinberg.



## Download

| Version                                                      | Size   | Needs                                                        |
| ------------------------------------------------------------ | ------ | ------------------------------------------------------------ |
| **[Cubase Palette Editor with .NET](https://github.com/SkippyWeb/Cubase-Palette-Editor/releases/latest/download/Cubase.Palette.Editor.with.NET.exe)** (recommended) | 62 MB  | Nothing else                                                 |
| [Cubase Palette Editor, small version](https://github.com/SkippyWeb/Cubase-Palette-Editor/releases/latest/download/Cubase.Palette.Editor.exe) | 0.5 MB | [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) |

Both versions work the same. There is no installer: download the file and start it. All versions are on the [releases page](https://github.com/SkippyWeb/Cubase-Palette-Editor/releases).

The program is not digitally signed, so Windows may show "Windows protected your PC". If you downloaded it from this page, click **More info** and then **Run anyway**.
