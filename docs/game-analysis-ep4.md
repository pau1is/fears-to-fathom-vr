# Fears to Fathom – Episode 4 (Ironbark Lookout): code analysis for the VR mod

Source: `Assembly-CSharp.dll` and `Assembly-CSharp-firstpass.dll` of the game, read with `tools/pseudo.cs`.
Unity 2021.3.22f1, Mono, built-in render pipeline, PostProcessing v2, legacy Input, no XR plugins.

## Scenes

Disclaimer, Gamma Correction, Main Menu, EP4 Intro, First Scene (RV, diner), Trail Start, Watchtower (most of the game), Seq 4 Intro, Camping, Trail End,
Credits Scene, Zombie Game (loaded additively on the tower's computer).

The main menu picks a chapter with PlayerPrefs `StartSeq` (1, 3, 4, 5, 6, 8) and `FromMenu`, then loads the scene. Saves are PlayerPrefs only (registry).

## Hubs

- `GameManager.instance`: `inputHandler`, `uIManager`, `itemPickUp`, `firstPersonController`, `fpCamera`, `driveCamera`, `rVController`, `watchTowerManager`, `subtitle`,
  and the flags `isPaused`, `isConversing`, `onComputer`.
- `InputHandler.Update` reads axes, mouse buttons, Space, G (throw) and F (flashlight). Interactions raycast from `Camera.main.ScreenPointToRay`.
- `F2FLocalizedText.GetLocalizedText("ep4_controls", key)`: control hints, with the key names in square brackets in the player's language.

## Cameras and seats

- Walking: `FirstPersonController`. The zombie game has its own one, whose camera draws into a texture.
- Every seat (RV, diner booths, computer chair, beds, toilet, binocular seat, photo mode) is a separate rig with `DrivingCam`. It looks around with the mouse **and** writes
  `playerBody.localRotation` each frame, so skipping it completely leaves the RV driver facing one world direction: that seat is a free `Rigidbody` on a `SpringJoint`.
- `DialogueCam`, `ViewFinder Cam`, `Bino UI Cam` only draw UI, but each one runs the VHS effect again.
- Photo mode has a leftover `SnapShot Camera` at the same depth as the real one.
- `FovZoom`, `CameraShake` and `CameraFilterPack_Blur_*` / `Distortion_*` change the picture.

## Binoculars and photo mode

- `Binoculars` (on the player camera) and `BinocularsSeq6` (seated, chapter 6): right mouse button held, mouse wheel changes the camera's `fieldOfView` from 40 to 5 (seated: 10).
- `PictureMode`: `fieldOfView` 50 to 20 (chapter 8: 5), left mouse button takes the photo.
- The story reads these values: something is "seen" when `fieldOfView` is below 10–15 and `WorldToViewportPoint` puts it inside the picture.
  Unity ignores `fieldOfView` on a headset camera, so the mod keeps a virtual value and renders the zoom with a second camera (`VRScope`).
- Cleaning (chapter 6): `ScratchCard` with mouse coordinates, done when `Progress.GetProgress() > 0.5`. The dirt and the mask are ordinary screen UI.

## Computer

- `ComputerManager`: console boot, password `ironbark11` + Enter, desktop icons (`ButtonDesktop`, double click), report form with `TMP_InputField` and `TMP_Dropdown`, `ConsoleManager`.
- The zombie game's menu buttons are in the computer window (`Zombie Shooter Window/Play`). The game's own canvas also has a raycaster, which swallows clicks once the HUD is in world space.

## Dialogues

Yarn Spinner. Answers are `Selectable`s with click handlers under `Dialogues Canvas`.

## Debug keys

`Testing*` classes and `GameMenuController` react to Shift + key (one deletes all saves), so the mod does not feed them controller input.

## Performance (VR)

Measured with `-vrsim` and two extra 2064x2272 views per frame (`eyes`, `perf` commands), Ryzen 7 3700X + RTX 4070. 72 Hz leaves 13.9 ms.

| Place | Game settings, MSAA 4x | Balanced, MSAA 2x, automatic resolution |
|---|---|---|
| Tower | 13-15 ms | 9-10 ms |
| Tall grass near the start of the trail | 27 ms | 11-12 ms (at 70%) |
| Stairs, shack | 15 ms | 9-10 ms |

The first column also includes drawing the small window, about 2-3 ms.

- Processor: terrain (heightmap patches without instancing), 4-cascade shadows up to 150 m, 4647 trees. `Perf.cs`: `drawInstanced`, pixel error 10, 2 cascades, 80 m, LOD bias 1.5.
- Graphics card: grass and trees up close (pixels). `Perf.Frame` lowers the eye texture to 90 / 80 / 70% while the card needs more than 80% of the frame, using SteamVR's frame timing.
- VHS, ambient occlusion, bloom, SMAA: no measurable difference.
