<p align="center"><img src="images/icon.png" width="96" alt="Cubase Palette Editor icon"></p>

<h1 align="center">Cubase Palette Editor (CPE)</h1>

<p align="center">Edit the track color palettes of Steinberg Cubase in a Windows app.<br><a href="https://www.skippystudio.nl">www.skippystudio.nl</a></p>



The **Cubase Palette Editor (CPE)** is a small Windows app for managing the track colors of Steinberg Cubase. It opens the color palettes that Cubase stores in its settings files and shows them as a clear list or grid. You can use it to change, name, sort and copy colors, and to separate them into sections with dividers. It also lets you keep several palettes side by side and choose which one is active in Cubase 16. CPE can also make presets and a macro for Cubase that color your tracks by their name. This application was inspired by the [Cubendo Palette Editor](https://www.poundsound.uk/about/) from Marcus Dellicompagni.

You can directly **download** the application (see bottom of this page). No installation needed. A [manual](manual/CPE%20Manual.docx) and [tutorial](manual/CPE%20Tutorial.docx) are available.

## What it does

- Change colors by RGB, HSV or hex value, or with the mouse, and rename them
- Add, insert (above or below), delete, move, copy and paste colors, also between palettes
- Paste only the color, without changing the name
- Add several colors at once: identical, shades or a gradient
- Insert dividers to separate sections, with your own text and color
- Color your tracks by name: CPE makes presets for the Project Logical Editor (PLE) of Cubase, and a macro that runs them all
- Filter by name, by PLE preset and by macro, and copy, move or delete everything the filter shows
- Create, duplicate, rename and delete palettes, from scratch or from predefined ones
- Keep palettes in an archive, and move them between the Archive and Cubase 16
- See at a glance which palette is active in Cubase 16, choose another one, or go back to the 16 factory colors
- Get a warning before colors move to another position
- Get an automatic backup of the old files before every change to the Cubase settings, in a folder of your choice
- See a button at the top when there is a new version of CPE

## How to use it

1. **Close Cubase.** Cubase rewrites its settings when it closes and would overwrite your changes. The app does not save to a Cubase version that is still running.
2. Start the app, click **Open** and choose your Cubase version.
3. Edit your palettes.
4. Click **Save**. The old files are backed up first.
5. Start Cubase.

The [manual](manual/CPE%20Manual.docx) describes every function. The [tutorial](manual/CPE%20Tutorial.docx) takes you step by step through making your own palette. Both are Word documents.

## Color your tracks by name

A color can go to all tracks that have a certain word in their name. For example, all tracks with "Lead Vocal" or "Lead Vox" in their name get the color LEAD VOCAL.

1. Select a color and tick **Create a PLE preset for this color**.
2. Type one or more keywords, and tick the track types that should get the color: audio, instrument/MIDI, group, FX, folder and more.
3. Repeat this for your other colors.
4. Close Cubase, save your palettes and click **PLE** at the top. Enter a name for the macro and click **Create presets and macro**.
5. Start Cubase and choose your macro in **Edit > Macros**. The colors have to be in the active palette. You can also give it a key command.

A new macro name adds a macro. If you use the name of a macro that CPE made before, CPE updates that macro and it keeps its key command. CPE does not change macros and presets that you made yourself.

Every macro has its own presets, so your older macros keep working as they did when you change keywords for a new one. The names of the presets end with the code of their macro, for example `CPE DRUM (K7QF)`.

If you remove a macro in Cubase, its presets stay. Click **PLE** and then **Clean up presets** to see which presets are still used by a macro, and to remove the ones you no longer need.

## New versions

When there is a newer version, CPE shows a green button at the top of the window. Click it to open the download page. CPE does not download or install anything itself.

To know this, CPE asks GitHub for the latest version number, at most once a day. It sends no data about your palettes or Cubase. GitHub only sees your IP address, as with any visit to a website. You can turn this off in Options. Versions before 1.3 do not have this check.

## Why tracks can change color

Tracks in an existing project can change color in two situations:

- **You change the order of a palette.** If you insert, delete or move colors, tracks that use the shifted colors can get a different color. The app warns you before this happens. The safest way to add new colors is at the end of the list.
- **You switch to another palette in Cubase.** A track with the second color of the old palette does not simply get the second color of the new one. Cubase seems to look for the same color, or for a similar one if that color is missing. In tests with Cubase Pro 16 this sometimes went wrong, even when the same color was in both palettes: a blue track became purple, for example. Switching back does not always restore the old colors.

The second situation happens inside Cubase, and this app cannot prevent it. The palettes themselves do not change. Save a copy of your project before you switch palettes, and check the track colors afterwards.

This is why CPE can make PLE presets and a macro (see [Color your tracks by name](#color-your-tracks-by-name)). After you switch to another palette, run the macro in Cubase to color your tracks again in one go. This works because a preset looks up its color by name, not by its position or its color value. The new palette must have colors with exactly the same names, and only tracks that match a keyword get their color back.



## Restore a backup

Backups are in the folder `CPE Backups` in your Cubase settings folder, unless you chose another folder in Options. The **Backups** button opens it. Each backup has its date and time as name. There are three subfolders:

- `Palettes` has the palettes from before each save
- `Key Commands` has the macros and key commands from before each time CPE added or changed a macro
- `PLE Presets` has the presets that you removed with **Clean up presets**

Backups from version 1.1 and earlier are in the folder `Palette Backups` and stay there.

Close Cubase and copy the files from the backup back to where they came from:

- `Defaults.xml` to the Cubase settings folder, for example `%APPDATA%\Steinberg\Cubase 16_64`
- `RAMPresets.xml`, if there is one, to the `Presets` folder inside it
- `Key Commands.xml` to the Cubase settings folder, if you want your earlier macros back. Changes that you made to your key commands after the backup are then lost.

## Tested with

This application has been tested on Windows 11 and only with Cubase Pro 16. Skippy Studio accepts no responsibility for any damage, data loss, unexpected behaviour, or other minor or major catastrophes resulting from the use of this application.

If future updates of Cubase change the underlying data structure of `Defaults.xml` or `RAMPresets.xml` then this application may stop working.

## Build it yourself

If you want to use the application right away, then download it below. If you want to make changes to the source code then you can re-build the application yourself. The app is made with C#, WPF and .NET 10. You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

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

Windows may show the message "Windows protected your PC" when you start the program. See [below](#windows-protected-your-pc) what this means and what to do.

## "Windows protected your PC"

When you start CPE for the first time, Windows may show a blue window with the text "Windows protected your PC". This message comes from Microsoft Defender SmartScreen, a part of Windows that checks programs downloaded from the internet. It appears when Windows does not recognize a program, because the program has no digital signature and not many people have downloaded it yet. It does not mean that Windows found a virus.

What to do:

1. Check that you downloaded the file from this GitHub page. If you got it somewhere else, delete it and [download](#download) it here.
2. Click **More info** in the blue window. The name of the file appears, with "Unknown publisher".
3. Click **Run anyway**.

Windows normally asks this only once for each downloaded file. A new version of CPE is a new file, so the message can come back after an update. Your browser may also warn you during the download that the file is not commonly downloaded. You can then choose to keep the file.

Is there no **Run anyway** button? Then the computer may be managed by a company or school that does not allow unknown programs. On some Windows 11 computers, **Smart App Control** blocks unsigned programs, and it has no button to allow a single program. CPE may then not run on that computer.

If you have any doubts, scan the file with your virus scanner first, or do not run it.

## Why CPE is not code-signed

CPE has no installer: the file you download is the program itself. That file is not code-signed.

A code signature is a digital signature that a software maker adds to a program. To get one, the maker needs a certificate from a recognized company, which first checks who the maker is. The signature tells you two things:

- **Who made the program.** Windows shows the name of the maker instead of "Unknown publisher".
- **That the file has not been changed** since the maker signed it.

A signature does not tell you that a program is safe or free of errors. It also does not always prevent the SmartScreen message, because a new signed program can be unknown to Windows too.

Such a certificate costs money, usually every year. CPE is a free, non-commercial program, so Skippy Studio has chosen not to buy one.

For you, this means that Windows cannot confirm who made the file or that it is unchanged. You can do this instead:

- **Download CPE only from this GitHub page.**
- **Compare the checksum.** The [releases page](https://github.com/SkippyWeb/Cubase-Palette-Editor/releases) shows a SHA-256 code next to each program file, under **Assets**. Use the copy button to get the whole code. Open PowerShell in the folder with your download and type the command below. If the code is the same, apart from capital letters and the text `sha256:`, your file is identical to the one on GitHub.

  ```
  Get-FileHash "Cubase.Palette.Editor.with.NET.exe" | Format-List
  ```

- **Look at the source code.** It is all on this page, and you can [build the program yourself](#build-it-yourself).
