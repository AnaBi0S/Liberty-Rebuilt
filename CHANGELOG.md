# Changelog

The section of a version is the text of its release.

## 1.2.0

- The launcher and a disc image are enough now: the installer downloads the SDK, the compiler, CMake and Ninja itself (about
  260 MB, from the releases of these projects) and compares each archive with a known checksum. What is there already is
  not downloaded again.
- The folder can be moved or renamed: the next build notices it and starts anew.

## 1.1.0

**New**

- The project has a new name: Liberty Rebuilt.
- The launcher speaks English and Russian. The choice is in Settings → Launcher.
- Updates from GitHub: the launcher finds a new version, downloads it, checks it and installs it at the next start or at
  once with a button. Saves, settings and the files of the game are not touched.
- Any region and version of the disc. The fixes look for their functions in the code of your disc instead of using fixed
  addresses. Only Media ID `4A53F9F6` has been played so far. With another disc, the installation takes one more pass.

**Fixes for more than 30 frames a second**, after [LibertyRecomp](https://github.com/OZORDI/LibertyRecomp)

- Drunk driving no longer pulls the wheel twice as hard.
- The character turns correctly before a ladder.
- Pedestrians do not give up on their way too early.
- The camera shakes and swings out with the handbrake as on the console.
- Water, the lights of helicopters and the police marks on the radar move at their normal speed.
- Physics stays exact at very high frame rates.
