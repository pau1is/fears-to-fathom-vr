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
- Waking up on day 5 (`Player in Bed Seq 5`): getting up is allowed (`seq5CanGetOutOfBed`) only after `bedMovingCamSeq5.xRotation > -50` and `yRotation` 10..50, i.e. the player looked down from the ceiling and ahead.
  These are mouse look fields, starting at -90 / 30. The mod fills them from the head (`Ep4.WakeLook`). No other script reads them.
- Seats are non-kinematic `Rigidbody`s without gravity. The seq 6 binoculars and the seq 3 mug are colliders of their seat, so in VR (item in the hand) hitting the railing pushed the whole seat away. `Ep4.SeatLook` makes the seats kinematic.
- Turning in a seat: `Ep4.TurnSeat` turns the `DrivingCam` object around the head and `SeatLook` keeps that angle; re-centring or leaving the seat puts it back in the middle.
- The report form compares the typed temperature with `float.ToString()`, so the decimal separator is the one of Windows (a comma in Russian). `VRKeyboard` types that one for both `.` and `,`. Wind speed is a whole number.
- `ConsoleManager` adds lines with `transform.parent =` (keeps the world rotation), which tilts them on the turned VR screen. `Ep4.AddLine` parents them without that. No other window does this.
- `Credits Scene`: `RV/Credits Camera` draws the road, its child `Camera` only the UI, both at the same place. `Cinema.cs` draws the first one into a texture on a fixed screen and uses the child as the headset's camera.
- `Voice Activity Bar` (hiding under the bed, portable toilet) is a `Slider` with its handle switched off, i.e. only a display. `VRUI.MuteMeters` keeps it from being picked as a menu item.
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
- `ZombieVR`: as soon as a round starts, the mod uses the game's own full-screen mode (`ComputerManager.ZombieFullScreen`). Its `Full Screen Camera` becomes the headset's view, the tower's cameras are off meanwhile,
  the `Shotgun Parent` sits in the right hand and `Gun.Shoot` gets a camera that looks along the barrel. Escape (Y) or game over goes back to the window.
- After "Play again" the game leaves `zombieFocused` false and `inMenu` true, so Escape and clicking the window would not work in the second round: the mod sets both. No new zombies appear in a second round (`gamePlaying` stays false); that is the game's own behaviour.

## Dialogues

Yarn Spinner. Answers are `Selectable`s with click handlers under `Dialogues Canvas`.

## Debug keys

`Testing*` classes and `GameMenuController` react to Shift + key (one deletes all saves), so the mod does not feed them controller input.

## Performance (VR)

Measured with `-vrsim` and two extra 2064x2272 views per frame (`eyes`, `perf` commands), Ryzen 7 3700X + RTX 4070. 72 Hz leaves 13.9 ms.

| Place | Game settings, MSAA 4x | Balanced, MSAA 2x, automatic resolution |
|---|---|---|
| Tower | 13-15 ms | 9-10 ms |
| Tall grass near the start of the trail | 27 ms | 11-12 ms (at 80%, VHS off) |
| Stairs, shack | 15 ms | 9-10 ms |

The first column also includes drawing the small window, about 2-3 ms.

- Processor: terrain (heightmap patches without instancing), 4-cascade shadows up to 150 m, 4647 trees. `Perf.cs`: `drawInstanced`, pixel error 10, 2 cascades, 80 m, LOD bias 1.5.
- Graphics card: grass and trees up close (pixels). With `AutoResolution` on (off by default, at the user's request) `Perf.Frame` moves the eye texture between 80% and 125% (and MSAA between 2x and 4x) to keep the card below about 84% of the frame, using SteamVR's frame timing.
- Measured with twice the pixels, so that only the graphics card counts (tower, 11.7 ms without VHS): MSAA 4x +6 ms, 2x +2.3 ms; VHS 1.7 ms; HDR 3 ms, but without it dark areas turn into coloured blotches; ambient occlusion and bloom nothing.
- In the headset (user's log) the card needs more than in the simulation: 9-11 ms at 70-80% resolution with VHS on.
- The game applies its own quality level on scene load and sets `QualitySettings.antiAliasing` to 0: the mod sets it again.
- SMAA hardly works here: the picture is still very dark when it runs (`BrightContrastSaturation` brightens it 2.5 times afterwards), so it finds no edges.
- In the headset SteamVR reports about 12.5 ms of processor time in the tower where the simulation needs 5.6. Pressing both sticks for 2 s runs `Perf.Diagnose`: it switches parts off one by one for 30 s and logs `DIAG` lines.

## Meta Horizon Link without SteamVR

- `XRBoot.StartMeta` starts Unity's Oculus XR plugin 3.4.1 ("oculus display" / "oculus input"). OVRPlugin uses OpenXR; `XR_RUNTIME_JSON` is set for the game's process when the system's active runtime is not Meta's.
- `XR_ERROR_FORM_FACTOR_UNAVAILABLE` in Player.log: Link is not connected. The mod then tries SteamVR, then the flat screen.
- Controllers come from `InputDevices`. Their poses are turned to SteamVR's zero pose (`Track.MetaRot`, 39.4 degrees up, 5.5 cm ahead), so hand and item offsets are the same for both runtimes.
- Re-centring is done in `Track.SoftRecenter`.
- Unity also shows the controllers as joysticks. With this plugin a mere touch of a trigger or stick is a joystick button, so `Input.anyKey` stayed on and the intro (which waits for all keys to be let go) could not be skipped;
  and A is `joystick button 0` = `Submit`, which picked an answer on press while the mod's click picked the next one on release. In VR the mod reads only keyboard and mouse there (`InputShim.get_anyKey`, `VRPointerInput`).
- First headset run (2026-12-23, OVRPlugin 1.78 from the 3.4.1 package): picture and frame rate good, but controllers had no pose and no buttons. 1.78 does not know the Quest 3 controller profile (`touch_controller_plus`), so OVRPlugin 1.207 from package 4.5.6 is installed instead; it has all 87 functions OculusXRPlugin 3.4.1 needs. Confirmed in the headset the same day: hands and buttons work.
- `Meta: input focus ...` log lines (`XRBoot.InputState`, every 5 s until both controllers are tracked) show whether controller data is missing in Meta's library or in Unity's input devices.
