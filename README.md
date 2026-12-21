# Fears to Fathom VR

A 6DOF VR mod with motion controllers for **Fears to Fathom**, built as a BepInEx 5 plugin.

| Episode | Unity | How VR is turned on |
|---|---|---|
| 1 – Home Alone | 2018.4 | Unity's built-in VR (OpenVR) is switched on in the game's data files |
| 2 – Norwood Hitchhike | 2020.3 | Valve's OpenVR XR plugin is added; the mod starts it itself (the game has no XR Management) |

Tested with a Quest 3 over Link + SteamVR.

## Features

- Head tracking with full 6DOF:
  - room-scale walking moves the character;
  - walls stop your head.
- Hands and a pointing ray:
  - you use doors, items and NPCs by pointing at them, and the ray turns yellow when you can use something;
  - picked-up items are held in your hand.
- Menus, dialogues, subtitles and the phone appear on a panel in front of you:
  - you click with the trigger;
  - you can drag windows;
  - the right stick scrolls.
- Movement goes where you look.
- Snap turn or smooth turn.
- Seated scenes (sofa, bed, car, truck) use your head for looking around.
- Settings are in `BepInEx/config/ftf.vr.cfg` and take effect while the game runs.

## Controls

Controls for Episode 2:

| Controller | Action |
|---|---|
| Left stick | Walk / drive |
| Right stick | Turn (scroll when pointing at a menu) |
| Right trigger | Use / click |
| Right grip | Zoom (truck) |
| A | Jump, get out of the car, get up |
| B | Throw the held item |
| Y | Phone / pause |
| X | Re-centre the view |
| Left stick click | Sprint |
| Right stick click | Crouch |

Episode 1 uses different buttons:
- A uses items (game keys E/G);
- B jumps;
- the other buttons are the same.

You can change all of these with `Input.Bindings` in the config.

## Install (for now, from source)

1. Install [BepInEx 5 x64](https://github.com/BepInEx/BepInEx/releases) into the game folder. Start the game once, then quit.
2. Build the plugin and copy it into the game:
   ```
   build.cmd "D:\SteamLibrary\steamapps\common\Fears to Fathom - Episode 2" install
   ```
   You need the .NET Framework 4 `csc.exe`, which comes with Windows. Builds go to `dist\ep1` or `dist\ep2`.
3. Turn on VR in the game (needs Python 3):
   - **Episode 1:** `python -I tools/patch_vr.py "<Episode 1 folder>" path\to\openvr_api.dll`
     - Uses `openvr_api.dll` x64 from [ValveSoftware/openvr](https://github.com/ValveSoftware/openvr) (`bin/win64`).
     - Backups are saved as `*.novr.bak`.
   - **Episode 2:** `python -I tools/patch_vr.py "<Episode 2 folder>" --xr path\to\com.valvesoftware.unity.openvr\Runtime`
     - Uses the `Runtime` folder of the [OpenVR XR plugin](https://github.com/ValveSoftware/unity-xr-plugin/releases) package.
   - To undo: `python -I tools/patch_vr.py "<folder>" --restore`.
4. Start SteamVR, then start the game.

## Playing on a flat screen

Add `-vrmode None` to the game's Steam launch options. `-novr` also works. With either option the mod stays inactive and the game runs as normal.

Episode 2 also starts on a flat screen if SteamVR does not report a headset.

## Development notes

- `docs/game-analysis.md` and `docs/game-analysis-ep2.md` describe the game code the mod hooks into.
- `tools/dumpil.ps1` dumps the IL of game types using Mono.Cecil from BepInEx.
- All `UnityEngine.Input` calls and `Camera.ScreenPointToRay` calls in the game are redirected by a Harmony transpiler (`InputShim`).
  This means the game's own scripts see the controller buttons and the hand ray directly.
