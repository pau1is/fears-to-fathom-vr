# Fears to Fathom – Episode 1: code analysis for the VR mod

Source: IL of `Fears To Fathom_Data/Managed/Assembly-CSharp.dll` (read with `tools/dumpil.ps1`), plus object names
found in `level0..2`. Unity 2018.4.14f1, Mono, legacy VR (OpenVR) enabled by `tools/patch_vr.py`.

Note: this `Assembly-CSharp.dll` contains **Russian UI strings** (e.g. "Нажмите [G], чтобы ..."). It is a translated
build, so do not replace the DLL. Patch it at runtime with Harmony only.

`Assembly-CSharp-firstpass.dll` holds only Easy Save 3 (`ES3*`). There is no game logic in it.

## Scenes

| build index | scene | contents |
|---|---|---|
| 0 | `Assets/Scenes/main menu.unity` | `Main Camera`, `cam pos 1`, `cam pos 2`, `Canvas`; `mainMenuManager.LoadHomeAlone()` → `LoadScene("Scene 1")` |
| 1 | `Scene 1` | house, day |
| 2 | `Scene 1 Dark` | house, night (jumpscares, cop car, `UnderBedPlayer`) |

Player rigs are **separate GameObjects that get swapped with `SetActive`**:
- `mainPlayer`: the walking player, a `FirstPersonAIO` with children `HeadJoint` (= `FirstPersonAIO.head`) → `Player Camera` (= `playerCamera`, tagged MainCamera).
- `Sofa Player` (`sofaSwitch.sofaPlayer`, look script `sofaMouseLook`).
- `Bed Player` (`bedSwitch*.bedPlayer`, `bedCamera`, look script `sleepyMouseLook`), plus `UnderBedPlayer` / `underBedCamera` in the dark scene.
- `homework player` (`homeworkDesk.homeworkPlayer`, look script `homeworkMouseLook`, `bookClickDetector.homeworkCamera`).

Switch logic is in the coroutines `sofaSwitch.SitOnSofa/GetUpFromSofa`, `bedSwitch.fadeWait`, `bedSwitchDark.Start/fadeWait`,
`homeworkDesk.SitOnDesk/GetUpFromDesk` and `sleepCamRaycast.fadeWait`. Each one fades `blackPanel`, then calls
`mainPlayer.SetActive(false)` / `xxxPlayer.SetActive(true)` and enables or disables the camera Behaviours.
`escPhone.Update` also toggles `bedPlayer` / `homeworkPlayerCamera` / `sofaPlayerCamera` Behaviours while paused.
**So the VR rig must follow whichever camera is currently active, not a fixed one.**

The FPE kit (`FPEInteractionManagerScript`, `FPEInteractable*`, `Demo*`) is in the DLL, but the scenes contain none of its objects
(`ObjectPickupLocation`, FPE manager). It references `FirstPersonController` and `MouseLook`, which this game doesn't use. It is
probably unused. Verify at runtime with `FindObjectsOfType<FPEInteractionManagerScript>()`.

## 1. FirstPersonAIO (walking player)

- `Update()`. It runs only if `enableCameraMovement && !controllerPauseState`:
  - Reads `Input.GetAxis("Mouse X")` and `("Mouse Y")`. A `cameraInputMethod` variant also uses `GetAxis("Horizontal")`.
  - Smooths `targetAngles` into `followAngles` with `Vector3.SmoothDamp` (`cameraSmoothing`).
  - **Pitch:** `playerCamera.transform.localRotation = Euler(-followAngles.x - originalRotation.x, 0, 0)` every frame.
  - **Yaw:** `transform.localRotation = Euler(0, followAngles.y + originalRotation.y, 0)` on the body, every frame. Turning therefore has to go through `targetAngles.y` / `followAngles.y`, or yaw on the body gets overwritten.
  - Jump: `GetButtonDown/GetButton/GetButtonUp("Jump")` (`canJump`, `canHoldJump`).
  - Crouch: `GetKey(_crouchModifiers.crouchKey)` or `GetButton("Crouch")`; toggle with `GetKeyDown(crouchKey)` / `GetKeyDown(306 = LeftControl)`.
  - `GetButtonDown("Cancel")` calls `ControllerPause()`.
- `FixedUpdate()`:
  - Sprint: `Input.GetKey(sprintKey)`, with stamina.
  - Movement input: `inputXY = (GetAxis("Horizontal"), GetAxis("Vertical"))`, normalized if its magnitude is > 1.
  - Direction: `transform.forward * inputXY.y * speed + transform.right * inputXY.x * walkSpeedInternal`, where `transform` is the **body**. In VR, movement should follow the head or controller yaw, so either rotate the body to the HMD yaw or rotate `inputXY`.
  - Applies the result as `fps_Rigidbody.velocity`, only if `playerCanMove && !controllerPauseState`; otherwise velocity = 0. The body is a Rigidbody with a `CapsuleCollider` (`capsule`). There is **no CharacterController**, so room-scale catch-up must move the Rigidbody (e.g. `MovePosition`) or add velocity.
  - Stair step: `transform.position += maxStepHeight` when the step raycasts hit.
  - FOV kick: `playerCamera.fieldOfView` (ignored in VR).
  - **Head bob:** when `useHeadbob`, it writes `head.localPosition` and `head.localRotation` (`HeadJoint`, the camera's parent). This moves the VR view, so turn it off: set `useHeadbob = false`.
- `CameraShake(Duration, Magnitude)` (coroutine `<CameraShake>d__94`) writes `playerCamera.transform.localPosition`. In VR, tracking overwrites this. Disable it via `enableCameraShake = false` anyway.
- `RotateCamera(Vector2 Rotation, bool Snap)` sets `targetAngles` / `followAngles`. Scripts use it to force the view direction.
- `ControllerPause()` toggles `controllerPauseState` and the cursor lock. `ControllerUnpause()` clears it (called by `sleepCamRaycast.fadeWait`).
- `Start()` builds a screen-space `AutoCrosshair` canvas (if `autoCrosshair`) and a stamina meter (if `drawStaminaMeter`), parented to the camera. It also locks the cursor.

Other look scripts (`sofaMouseLook`, `sleepyMouseLook`, `homeworkMouseLook`) all share the same shape. `Update()` calls
`PerformMouseMove()` once the `gameManager.sceneStarted` event has fired (`SceneHasStarted`). It reads `GetAxis("Mouse X/Y")`, writes its own
`transform.localRotation` (pitch, the camera) and `playerBody.localRotation` (yaw). Prefix `PerformMouseMove` to skip or replace it.

`CameraDefault` (orbit camera, Mouse X/Y/ScrollWheel, mouse button) and `FreeCamera` (WASD/QE debug fly cam, Cursor lock) are probably main-menu or debug only.

## 2. Interaction: game scripts use the mouse ray, not FPE

Almost every interactable does the same thing in its own `Update()`:
`ray = cam.ScreenPointToRay(Input.mousePosition); if (Physics.Raycast(ray, out hit, maxDist) && hit.collider == this / tag ...) && Input.GetButtonDown("Fire1")`.
Because the cursor is locked, `mousePosition` is the screen centre.

Camera used, and approximate ray length (the float after `"Fire1"`):
- `Camera.main`: `Door` (2), `DoorHelloGrandpa` (2), `DoorRef` (2), `Oven` (2.5), `food` (2), `waterBottle` (2), `sink` (2.5), `radio` (1.5), `tvScript` (3), `homeworkDesk`, `sleepCamRaycast`, `interactableObjectUI` (the highlight dot), `invaderSeenFromParents` (look detection, no click).
- A serialized camera field: `sofaSwitch.playerCam`, `bedSwitch.playerCam`, `bedSwitchDark.playerCam`, `phone.playerCam`, `bookClickDetector.homeworkCamera`.

Several scripts also check `distance` from `mainPlayer` / `player` to the object.

`interactableObjectUI.Update` raycasts and checks the collider tags `Clickable`, `Door` and `Bed`. It enables `dot` (the `Interactable Dot` Image on `Crosshairs Canvas`) and `crouchText` (`CrouchUI`).

Held items: `food.GetFoodInHand()` and `waterBottle.GetBottleInHand()` call `transform.SetParent(...)` to a hand or camera parent, and `food.FoodToSink()` reparents again.
`Oven.Update` reparents food. `sofaSwitch` reparents food to the sofa and back to `playerFoodParent`. These held objects follow the
camera, so to put them in the VR hand, reparent or offset that parent to the controller.

FPE (likely unused): `FPEInteractionManagerScript.Update` uses `Camera.main.ViewportPointToRay(0.5, 0.5, 0)` + `Physics.Raycast` (`interactionLayerMask`, `interactionRange`).
Interact: `GetKeyDown(E=101)` / `GetMouseButtonDown(0)` / `GetButtonDown("Gamepad Interact")`.
Examine: `LeftShift(304)` / mouse 1 / `"Gamepad Examine"`. Close journal: `X(120)` / `"Gamepad Close"`.
Held object: parented to `GameObject.Find("ObjectPickupLocation")`, tossed along `Camera.main.transform.forward`.

## 3. All input used by game scripts (legacy `UnityEngine.Input`)

| input | used by |
|---|---|
| `GetAxis("Horizontal"/"Vertical")` | FirstPersonAIO (move) |
| `GetAxis("Mouse X"/"Mouse Y")` | FirstPersonAIO, sofa/sleepy/homeworkMouseLook, CameraDefault, FreeCamera, FPE |
| `GetButtonDown("Fire1")` | all interactables (Door*, Oven, food, waterBottle, sink, radio, tvScript, phone, homeworkDesk, sofaSwitch, bedSwitch*, bookClickDetector, sleepCamRaycast) |
| `GetButton*("Fire2")` | `fovZoom` (zoom, sets FOV; ignore in VR) |
| `GetButton*("Jump")`, `GetButtonDown("Cancel")` | FirstPersonAIO |
| `GetButton("Crouch")` / `GetKey(crouchKey)` / `LeftControl(306)` | FirstPersonAIO; `openBlinds` (`GetButtonDown("Crouch")`, peeking under the blinds) |
| `GetKey(sprintKey)` | FirstPersonAIO |
| `GetKeyDown(F=102)` | Door, DoorHelloGrandpa, DoorRef (alternative to Fire1) |
| `GetKeyDown(E=101)` | DoorRef (fridge door) |
| `GetKeyDown(G=103)` | food, waterBottle ("press [G] to ..." eat/drink) |
| `GetKeyDown(Space=32)` | sofaSwitch, homeworkDesk, sleepCamRaycast (get up) |
| `GetKeyDown(Mouse0=324)` | waterBottle |
| `GetKeyDown(Escape=27)` | escPhone (pause / phone menu) |
| `GetKeyUp(P=112)` | EnableLights, EnableSound (debug?) |
| `GetKeyDown(K=107/L=108)` | horrorEventsHandler (debug triggers; don't map) |
| `Input.anyKey` | introSubChain (advance intro text) |
| `Input.mousePosition` | every ScreenPointToRay caller |

Cursor: FirstPersonAIO (`Start`, `ControllerPause/Unpause`), `escPhone` (`Start/Update`), `sofaMouseLook.Start`, `homeworkMouseLook.Start`, `gameManager.StartScene`, FreeCamera.

## 4. UI (screen-space, needs a world-space panel in VR)

Canvases by object name: `Crosshairs Canvas` (`Interactable Dot`), `Intro Canvas` (`gameManager.introCanvas`, intro text by `introSubChain` with
TextMeshProUGUI and `typewriterEffect`), subtitles `showThisSub.tmpText` (TextMeshProUGUI; `ShowSub` / `ShowSubAndClose`), `CrouchUI` text,
`phone.convoCanvas` (mom conversation), `escPhone.phoneCanvas` (pause / phone menu with Scrollbars), the main menu `Canvas`, the black fade
`Image blackPanel` (used by every switch script; must cover both eyes, so place it as a world-space quad in front of the head or as a
camera-attached panel), and FirstPersonAIO's runtime `AutoCrosshair` / `StaminaMeter` canvases.
No game script sets `Canvas.renderMode` except FirstPersonAIO.Start; all others come from the scene (presumably ScreenSpaceOverlay).

## 5. Recommended hook points

- **Interaction ray from the right controller.** Use one Harmony **transpiler** applied to every `Assembly-CSharp` method that calls
  `Camera.ScreenPointToRay(Vector3)` (the classes listed in section 2) and swap that call for `VrAim.ScreenPointToRay(Camera, Vector3)`. This returns
  `new Ray(hand.position, hand.forward)` while VR is on, and otherwise the original. It is safer than patching `Camera.ScreenPointToRay`
  itself (a tiny wrapper that may be inlined; the overload with the eye calls into native code). Add `ViewportPointToRay` for FPE.
  This also makes `interactableObjectUI`'s dot react to the controller. Draw a laser or dot at `hit.point` instead of the screen-centre dot.
- **Input.** Do the same with a transpiler, the way `alyssa_VR_6DOF/LegacyKeys.cs` does: replace `Input.GetAxis/GetButton*/GetKey*/GetMouseButton*/anyKey`
  calls in Assembly-CSharp with wrappers that OR in the VR controller state. `UnityEngine.Input.*` are icalls, so they can't be prefixed reliably.
  Suggested mapping: Horizontal/Vertical → left stick; Fire1 / F / E / Mouse0 → right trigger (or A); G → B (eat/drink); Space → Y (get up);
  Crouch/LeftControl → right stick click or physical crouch; Jump → none; Cancel/Escape → menu button; sprint → left stick click; anyKey → any button.
- **Turning.** Snap or smooth turn by adding to `FirstPersonAIO.targetAngles.y` **and** `followAngles.y` (reflection, or write fields after `Update`).
  For the sofa/bed/homework rigs, use their `yRotation` fields or rotate the VR rig root.
- **Mouse pitch off.** Prefix `FirstPersonAIO.Update` (or postfix it) to keep `targetAngles.x = followAngles.x = 0`, so the camera's base rotation stays level
  and the HMD supplies all pitch. Prefix `sofaMouseLook/sleepyMouseLook/homeworkMouseLook.PerformMouseMove` → `return false` (optionally
  apply only stick yaw to `playerBody`).
- **Head bob / shake off.** Postfix `FirstPersonAIO.Awake/Start`: `useHeadbob = false`, `enableCameraShake = false`, `autoCrosshair = false`,
  `drawStaminaMeter = false`, `advanced.FOVKickAmount = 0`. Skip `fovZoom.Update` (prefix `return false`).
- **Movement follows the view.** Prefix `FirstPersonAIO.FixedUpdate`: rotate the read `inputXY` from the head's yaw into the body's frame, or keep the
  body yaw = HMD yaw (via `followAngles.y`) and counter-rotate the VR rig.
- **Room scale.** In `LateUpdate`, move the `fps_Rigidbody` (`MovePosition`, or a capsule sweep with `Physics.CapsuleCast`, since there is no
  CharacterController) under the HMD and shift the VR rig back by the same amount. Port `RoomScale.cs` / `HeadCollision.cs` from alyssa_VR_6DOF and
  swap `CharacterController.Move` for a sweep plus `Rigidbody.MovePosition`.
- **Rig switching.** Each frame, follow `Camera.main` (all rigs' cameras are presumably tagged MainCamera, since the interactables use
  `Camera.main` while seated) or hook `GameObject.SetActive` targets in the switch coroutines listed above.
