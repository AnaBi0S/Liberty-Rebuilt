# Liberty Rebuilt

[Русская версия](README.ru.md)

A launcher for Windows that builds and runs a static recompilation of an Xbox 360 game from your own disc image. The code
in `default.xex` is translated into C++ and becomes a normal Windows program, `liberty.exe`, without emulating the
processor.

![Home page of the launcher](docs/launcher-home.png)

> **There are no game files in this repository**, and no code made from the game. You need your own disc image of
> Grand Theft Auto IV for Xbox 360. Everything that is made from it stays on your computer.

## What the launcher does

- **Installation.** Checks the `.iso` image, downloads the build tools, extracts the files, translates the code and builds
  the game. You can stop and continue later.
- **Updates.** Finds new versions here on GitHub and installs them. If the fixes for the game have changed, it offers to
  rebuild the game.
- **Settings.** Resolution and internal scale, full screen, sound, language, gamepad, keys.
- **Saves.** Copies and restoring. The current save is copied before a restore.
- **Mods.** Files in the folder `mods\` replace files of the game.
- **Help.** Logs and the usual remedies.

The launcher speaks English and Russian.

![Settings](docs/launcher-settings.png)

## What you need

- Windows 10 or 11, a graphics card with Direct3D 12, a processor with AVX2.
- About 11 GB of free space for the installation, 8 GB of them stay in use.
- An image of the disc for Xbox 360, Title ID `545407F2`. The region and the version do not matter in principle: the
  installer looks for the functions it needs in the code of your disc. **Only Media ID `4A53F9F6` has been played so far.**
  If you have another one, please [tell how it went](https://github.com/AnaBi0S/Liberty-Rebuilt/issues).

## Installation

1. Download `LibertyRebuilt-….zip` from the [latest release](https://github.com/AnaBi0S/Liberty-Rebuilt/releases/latest)
   and unpack it into a folder you can write to, with a short path.
2. Start `LibertyRebuilt.exe`, choose the disc image on the page “Install” and press the button.

That is all. The installer downloads the SDK and the build tools itself, about 260 MB, and compares each archive with a known
checksum.

<details>
<summary>Without a connection: unpack the tools by hand</summary>

The installer downloads only what is missing. These archives can be unpacked next to the folder `launcher\` in advance:

| Archive | Where to |
|---|---|
| [LAR-RXSDK f1ac211f](https://github.com/mzzvxm/LAR-RXSDK/releases/download/sdk-f1ac211f20ba/lar-rxsdk-prebuilt-f1ac211f20ba-windows-x86_64-llvm-mingw-20261202.zip) | `sdk\`, so that `sdk\bin\rexglue.exe` exists |
| [llvm-mingw 20261202](https://github.com/mstorsjo/llvm-mingw/releases/download/20261202/llvm-mingw-20261202-ucrt-x86_64.zip) | `tools\llvm-mingw-20261202\`, with `bin\` directly inside |
| [CMake 4.4.4](https://github.com/Kitware/CMake/releases/download/v4.4.4/cmake-4.4.4-windows-x86_64.zip) | `tools\cmake-4.4.4\`, with `bin\` directly inside |
| [Ninja 1.13.2](https://github.com/ninja-build/ninja/releases/download/v1.13.2/ninja-win.zip) | `tools\ninja-1.13.2\` |

</details>

The program is not signed, so Windows may warn about it. You can build it yourself, the C# compiler is part of Windows:

```powershell
powershell -ExecutionPolicy Bypass -File launcher\build.ps1
```

## State

The game reaches the first safehouse, saves, and loads the save. On an RTX 3060 Ti it runs at about 60 frames a
second with the internal resolution 1× and about 50 with 2×. Later missions, Vulkan and mods are not tested. With an internal resolution above 1×, there is a thin frame around the radar.

If the game closes with `invalid or unregistered function at guest address 0x...` in the log, please report the address and
the Media ID.

## How it works

| Folder | Contents |
|---|---|
| `launcher\` | The launcher: C# and WPF, translations in `lang\`, scripts to build and pack it |
| `project\` | The recompilation project: manifest, lists for the discs, fixes |
| `sdk\`, `tools\` | SDK and tools, downloaded by the installer |
| `game_files\`, `project\generated\`, `build\` | Files from the image and everything made from them |
| `game\` | The built game, its settings `liberty.toml`, logs and saves |
| `mods\`, `backups\`, `logs\`, `update\` | Mods, copies of saves, installation logs, a downloaded update |

Only `launcher\`, `project\` without `generated\`, `docs\` and `.github\` go into git.

Every release of the disc is a compile of its own, with other addresses. That is why nothing here depends on addresses:

- `project\tools\match_functions.py` finds the functions that the fixes replace, by the hashes of their instructions in
  `project\config\signatures.json`. A fix whose functions are not found is left out.
- `project\tools\find_functions.py` finds the functions that the game calls only through pointers. For known discs the list
  is in `project\config\discs\`, for others the installer makes it after the first build.

The fixes:

- `project\src\hooks.cpp`: the profile is a local one, without Xbox Live. Otherwise the game asks for leaderboards, gets an
  empty answer and crashes.
- `project\src\frame_rate.cpp`: parts of the game that count frames instead of time.
- `project\src\pad_filter.cpp`: while a gamepad is connected, the game ignores keys and mouse input that a program sends.
  Otherwise Steam with its desktop layout turns the left stick into arrow keys, which are the D-pad here.
- `project\src\test_input.cpp`: plays button presses from `LIBERTY_TEST_INPUT` and logs the input to the file in
  `LIBERTY_LOG_INPUT`, for tests. Without these variables it does nothing.

**A new language:** copy `launcher\lang\ru.txt`, translate the lines that start with a tab, and add the language in
`launcher\src\Lang.cs`. `build.ps1` reports missing texts.

**A new release:** raise the version in `launcher\src\App.cs`, describe it in `CHANGELOG.md`, push a tag `vX.Y.Z`. GitHub
builds and publishes it.

## License and credits

The launcher and the files of the project are under [GPL-3.0](LICENSE). The license does not cover the game. The built
program contains code of the game and is for personal use only.

- [LARecomp](https://github.com/mzzvxm/LARecomp): the structure of the project and the look of the launcher follow it.
- [LAR-RXSDK](https://github.com/mzzvxm/LAR-RXSDK), a build of the ReXGlue SDK: the recompiler and the runtime. Part of the
  SDK comes from [Xenia](https://xenia.jp). The licenses are in `sdk\licenses`.
- [LibertyRecomp](https://github.com/OZORDI/LibertyRecomp) (GPL-3.0): the fixes for more than 30 frames a second, which
  follow FusionFix.

Grand Theft Auto is a trademark of Take-Two Interactive. This is an unofficial project, not affiliated with or endorsed by
Rockstar Games or Take-Two Interactive.
