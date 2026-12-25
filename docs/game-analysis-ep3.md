# Fears to Fathom – Episode 3 (Carson House): code analysis for the VR mod

Source: `Assembly-CSharp.dll` and `F2F.EP2.dll` of the game, read with `tools/pseudo.cs`.
Unity 2021.3, Mono, built-in render pipeline, PostProcessing v2, legacy Input, no XR plugins.

`F2F.EP2.dll` holds classes shared with Episode 2 (main menu, crosshair). `Assembly-CSharp.dll` still contains many Episode 1 and 2 classes that no scene uses.

## Scenes

Disclaimer, EP3 Main Menu, EP3 Dream Seq, EP3 First House Seq (arrival in dad's car, bike), EP3 Convenience Store, EP3 AfterStore Seq (house, computer),
EP3 Lights Out, EP3 Lights Back, EP3 Credits. Each part loads the next one with `LoadSceneAsync`; `IntroManager.LoadGame` picks the saved one.

Saves: PlayerPrefs (registry, `HKCU\Software\Rayll`, shared by Episodes 1 – 3) and `SaveFile.es3` in `LocalLow`.

## Player and seats

- Walking: `FirstPersonController`. Phone: `EscPhoneEP3` (`isPaused`).
- Seats (sofa, computer chair, bike): `idleCam.PerformMouseMove` looks around with the mouse. The mod skips it, the headset does the looking.
- These seats (and dad's car) have `localScale` 2. In VR that doubles the eye distance and every head movement, so the world looks like a toy. `VRRig.RealScale` puts a node with scale 1/2 between the seat and its camera.
- Unity 2021.3.3 (like 2020.3.20 of Episode 2) has no display interface for the Oculus XR plugin 3.4.1 ("Unable to retrieve XR Display Interface" in Player.log). Both use version 1.12.1, which has a different settings struct.
- `PeeControl`: aimed with the mouse (`xRotation`, `yRotation`); the mod fills both from the head.
- `CameraShake` is skipped in VR.

## Items

- `ItemPickEP3` (house) and `ItemPickConvenienceStore` (store): the item sits at `itemHere`, is thrown with G along `playerCam.forward`. The mod swaps `playerCam` for the hand during `Update`.
- The basket (`basketHere`, `basketItems`: the first one is the basket itself) and the `PaperBag` hang from the camera. In VR they hang from the other hand.
  The game lets goods fall into the basket with physics; a basket that swings on an arm loses them, so `Ep3.StoreInBasket` puts them down in rows.
- `FlashlightEP3`: `lightComp`, F.

## Computer

- `ComputerSwitch.OnComputer` switches the room and its player off and shows `computerCanvas` over the whole screen. In VR the player stays in the chair and the desktop floats in front.
- SkyNet, the security camera program: `CCTV_Cameras` draw straight to the screen, under the program's frame. The mod gives them one shared `RenderTexture` shown inside the window. W A S D (left stick) change cameras, the right mouse button is night vision.
- `ComputerSwitch.CapturePhoto` photographs the game window for the monitor in the room. It is skipped in VR, the picture would be the room.

## Texts and credits

- Control hints come from `F2FLocalizedText` with the key in square brackets (`[SPACE]`, in the Russian translation `[ПРОБЕЛ]`). `Hints.cs` replaces them with controller buttons.
- `EP3 Credits` moves its camera; `Cinema.cs` shows it on a fixed screen.
- The Russian translation replaces `Assembly-CSharp.dll`, levels and the English string tables. The code is that of the same game version, so all patches apply.
