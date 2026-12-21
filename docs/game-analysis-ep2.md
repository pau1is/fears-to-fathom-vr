# Fears to Fathom – Episode 2 (Norwood Hitchhike): code analysis for the VR mod

Source: IL of `Fears To Fathom - Norwood Hitchhike_Data/Managed/Assembly-CSharp.dll` read with `tools/dumpil.ps1`
(full dump cached in `.cache/il_ep2.txt`; it was made with `.cache/dumpil2.ps1`, a copy of the tool that also prints the generic arguments of calls such as `GetComponent<T>`).
Object names were grepped from `level0..4`. Unity 2020.3, Mono, **built-in render pipeline**. There is no URP DLL, but
`Unity.Postprocessing.Runtime`, `Unity.Animation.Rigging`, `Unity.Localization`, `Unity.Timeline`, LeanGUI/LeanTransition and PathCreator are present.
UI strings are **English** and come from Unity Localization tables (`F2FLocalizedText.GetLocalizedText("ep2_subs"|"ep2_Controls"|"ep2_dialogues", key)`).

The DLL still contains almost every Ep1 class (FirstPersonAIO, sofaSwitch, homeworkDesk, bedSwitch*, food, waterBottle, Oven, tvScript, phone, ...).
The Ep2 scenes have no house, so these are almost certainly dead code. Ep2 gameplay uses **new** classes (see section 1).
A vehicle-demo asset is also compiled in (`carControl`, `carMenu`, `menu`, `dashBoard`, `cameraControl`, `suspensionLogic`, `lights`, `street`, `gate`, `lamp`, `AxleInfo`), as are
`CameraDefault`, `FreeCamera`, `MoveCamera`, `Rotate`/`Control` and the TMPro/SoftMask/UIObject3D samples. Nothing in the game logic references any of them. Treat them as unused, but verify at runtime.

## Scenes (build order, from `globalgamemanagers`)

| idx | scene | loaded by |
|---|---|---|
| 0 | `main menu EP2` | `ClosetJumpscare.Death`, `FinalHorrorManagerEP2.Death`, `crashOnCollision.Death`, `EndCreditsManager.Roll` → `LoadScene("main menu")` (*sic*, the string is `"main menu"`) |
| 1 | `EP2 First Scene` (drive, gas station, breakdown, truck ride) | `mainMenuManager.NewGame/LoadHitchhike` |
| 2 | `EP2 Motel Scene` | `mainMenuManager.SavedGame`, `motelSceneTrigger.OnTriggerEnter`, `truckerDialoguesInside.SceneOverWait` |
| 3 | `EP2 Dark Motel Scene` | `BedAtMotel.GoToBed` |
| 4 | `credits scene` | `JoeSneak.GameEnd`, `mainMenuManager.Update` (LeftShift+C) |

Leftover: `bedSwitch.fadeWait` → `LoadScene("Scene 1")` (Ep1).

Object names found in the scenes: `PLAYER`, `CameraHolder`, `Main Camera`, `Car Player`, `Truck Player`, `BedPlayer`, `DialogueCam` (not referenced by code),
`interiorCamera`, `seat_left/right`, `Crosshairs Canvas`/`Interactable Dot`, `Dialogues Canvas`, `Intro Canvas`, `Vending Canvas`, `PermanentCanvas`,
`Canvas_Menu`, `cam pos 1`, `cam pos 2`, `EventSystem`, `postVHSPro_*` presets.

## 1. Player rigs and shared-class differences vs Ep1

### Walking player = `FirstPersonController` (NEW; FirstPersonAIO is NOT used)
`gameManager.playerFirstPerson` (object `PLAYER`) has a `FirstPersonController`. Every Ep2 script refers to this class
(`gameManager`, `cashier`, `JoeDialogues`, `TommyDialogues`, `FrontDeskMan`, `gasStationTruckerDialogues`, `pickupTuckAtBreakdown`, `vendingMachine*`,
`CreeperOnDoorDialogues`, `ClosetJumpscare`, `FinalHorrorManagerEP2`, `crashOnCollision`). `FirstPersonAIO` is byte-identical to Ep1, but only Ep1 leftovers
(`jumpscareCube`, `parentsRoomGrandpa`, `sleepCamRaycast`) reference it.

- It uses a **`CharacterController`** (not a Rigidbody). `playerCamera = GetComponentInChildren<Camera>()` in `Awake`. There is **no HeadJoint**: bob and sway write the camera itself.
- `Update()` does nothing if `!CanMove || escPhoneManager.isPaused`. Otherwise it runs, in order: `HandleMovementInput`, `HandleMouseLook`, `HandleJump`*, `HandleCrouch`*,
  `HandleHeadbob`*, `HandleZoomIn`*, `HandleSway`*, `ApplyFinalMovement` (* = gated by `canJump/canCrouch/canUseHeadBop/canZoomIn/canCameraSway`; all default to true).
  In test mode (`gm.test`), `I` calls `Intoxicate()`.
- **`HandleMouseLook`**:
  - Pitch: `rotationX -= GetAxis("Mouse Y")*lookSpeedY`, clamped to `[-lowerLookLimit, upperLookLimit]` (90/90).
    `playerCamera.transform.localRotation = Euler(rotationX*moveAbs, 0, rotationZ)`. This is written **every frame** and includes **roll** (`rotationZ`, from sway).
  - Yaw: `transform.rotation *= Euler(0, GetAxis("Mouse X")*lookSpeedX*moveAbs, 0)`. This is **incremental** on the body (no stored yaw angle), so snap turn can just rotate the body.
- `HandleMovementInput`: `currentInput = (speed*GetAxisRaw("Vertical"), speed*GetAxisRaw("Horizontal"))`.
  `moveDirection = TransformDirection(forward)*x*moveAbs + TransformDirection(right)*y*moveAbs`, keeping `moveDirection.y`. Movement is relative to the **body** yaw.
  Speed is crouch 1.5, sprint 6 (when `GetKey(sprintKey)` and Vertical > 0), or walk 3.
- `ApplyFinalMovement`: gravity, slope slide, then `characterController.Move(moveDirection*dt)`.
  Room-scale catch-up can use `characterController.Move` directly, as alyssa_VR_6DOF does.
- `HandleHeadbob`: `playerCamera.localPosition = (x, defaultYPos + sin(timer)*bobAmount, z)`. Disable it with `canUseHeadBop = false` (private field).
- `HandleSway`: `rotationZ = Lerp(rotationZ, ±GetAxis("Horizontal")*leanAmount, ...)`. This is camera roll; disable it with `canCameraSway = false`.
- `HandleZoomIn`: `GetKey(zoomKey)` (ctor default 324 = Mouse0; the scene may override it) lerps `playerCamera.fieldOfView`. Set `canZoomIn = false`.
- `HandleJump`/`HandleCrouch`: `GetKeyDown(jumpKey)` (default Space) and `GetKeyDown(crouchKey)` (default LeftControl, coroutine `CrouchStand` changes CC height/center).
  **Space is also "get out" / "get up" elsewhere.**
- `Intoxicate()` (from `VendingMachineCoffee.ToxicatePlayer`) sets `moveAbs = -1`, which **inverts movement and look**, sets `leanAmount = 4`, and calls `SedateManager.Intoxicated`
  (enables CameraFilterPack effects on the camera).
- `pickupTuckAtBreakdown.FilteredDialogue1` writes `sprintSpeed`. `vendingMachine` adds sprint speed on buy (`sprintAddOnBuy`, `UnSpeedPlayer`).
- Dialogue, vending and jumpscare scripts disable it with `controller.enabled = false` and re-enable it on exit.
- The `PLAYER` object also has a `UnityStandardAssets...MouseLook` component (disabled on death). It has no Update and nothing calls `LookRotation`, so it is inert.

### Seated rigs (`SetActive` swaps; the VR rig must follow the active camera)
| rig (object) | switched by | look script | notes |
|---|---|---|---|
| `Car Player` (`carEP2.carPlayer`, `gameManager.playerCar`) | `carEP2.GetIn/GetOut` (fade `BlackPanel`) | `idleCam` on `crashOnCollision.carCam1` | **player is the driver**; the rig has 2 cameras (`carCam1` + `carCam2`) |
| `Truck Player` (`pickupTuckAtBreakdown.truckPlayer`) | `pickupTuckAtBreakdown.GetIn` (one-way) | `idleCam` + `fovZoom` on `truckerDialoguesInside.playerCamera1` | **passenger**; 2 cameras (`playerCamera1`, `playerCamera2`) |
| `BedPlayer` (`BedAtMotel(DarkScene).bedPlayer`, `gameManager.bedPlayer`) | `BedAtMotel*.GoToBed/GetUp`; `gameManager.Awake` starts the dark scene in bed | presumably `idleCam` (verify) | Space = get up |

The Ep1 rigs (`sofaSwitch`, `homeworkDesk`, `bedSwitch*`, `sleepCamRaycast`) remain in code only.

Start of the game: `carEP2.SceneStarted` (on the `gameManager.sceneStarted` event) sets `inCar = canDrive = true`, so **EP2 First Scene starts in the driver's seat**.
`gameManager.Awake` teleports `playerFirstPerson` to `EP2StarPos` (scene 2) or `darkSceneStartPos` (scene 3).
Other teleports of `PLAYER`: `carEP2.GetOut` (position = `getOutHere`, yaw = `getOutHere.y`), `storeDoor.GetInStore/GetOutStore` (SetActive false → set position → SetActive true,
needed because of the CharacterController).

### `idleCam` (car / truck / bed look)
`Update` → `PerformMouseMove()` only if (`ss` [sceneStarted event] or `testMode` or `dontRelyOnStartScene`) and `!escPhone.isPaused`.
`xRotation -= MouseY*sens*dt`, clamped to ±30. `yRotation += MouseX*sens*dt`, clamped to `[yMin, yMax]` (default ±55).
It writes `transform.localRotation = Euler(xRotation,0,0)` (camera) and `playerBody.localRotation = Euler(0,yRotation,0)`.
In VR, prefix `PerformMouseMove` and return false. `truckerDialoguesInside.BeginConversation` disables it (and `fovZoom`) during the truck dialogue, and `crashOnCollision` disables it on death.

### Other shared classes
- **fovZoom**: as in Ep1 (`Fire2` hold → lerp FOV), plus `affectChildCam` (`childCam = transform.GetChild(0).GetComponent<Camera>()`, given the same FOV). Skip in VR.
- **interactableObjectUI**: Ep1 had hard-coded tags. Ep2 uses a configurable `string[] interactableTags`, and the dot is enabled if
  `Physics.Raycast(Camera.main.ScreenPointToRay(mousePosition))` hits a collider with one of the tags **and** `Distance(hit.collider.position, Camera.main.position) < 4`. There is no crouch text.
- **itemPick** (NEW, on `PLAYER`; this is Ep2's hold system):
  - Fire1 + ray hit within 1.8 m of the player of a collider tagged `StoreItem` (type 0, shoplift), `BootItem` (1) or `BuyItem` (2).
  - `GetItemInHand`: `item.SetParent(itemHere)`, `localPosition = 0`, `localRotation = 0`. The Rigidbody becomes kinematic or is destroyed, and the collider is disabled.
  - `canCarryMultiple`: two BootItems, the second at `localPosition = (-0.5*inHandCount, 0, 0)`. A third gives the "OnlyHadTwoHands" sub.
  - **G throws**: `SetParent(null)`, adds a Rigidbody (ContinuousDynamic), `AddForce(playerCam.forward*200)`.
  - In VR, reparent or offset `itemHere` to the controller and throw along `hand.forward`. `itemHere` is presumably a child of the camera, but it is a scene reference.
  - Side effects: picking more than 10 or more than 60 items starts cashier dialogues 50/60.
- **food / waterBottle**: same as Ep1 apart from English strings (food dropped the `autoFoodAndHomeWork` check). Probably unused.
- **escPhone** (changed): it no longer toggles the seated-rig behaviours. `Update`: `Escape` opens or closes the phone only if `!gm.isConversing && gm.ss`.
  `OpenPhone` shows `phoneCanvas`, sets the cursor to Confined and visible, calls `notifCallerEP2.PhoneOpened`, sets network bars, and sets `isPaused = true`.
  `isPaused` is polled by `FirstPersonController`, `idleCam`, `carEP2` and the interactables. **timeScale is not changed.**
  Conversations, vending and jumpscares call `ClosePhone()` and set `escPhone.enabled = false`.
- **phone** (Ep1 mom call): unchanged, unused.
- **mainMenuManager**: `camPos1`/`camPos2` still exist. `Update` calls `CamPos1()` or `CamPos2()` **every frame**:
  `mainCamera.position = Lerp(.., camPosN.position, uiSpeed*dt)` and `mainCamera.localRotation = Lerp(.., camPosN.localRotation, ..)`.
  `isCamPos2` is set by `EpisodePanelShow/CreditsPanelShow/OptionsPanelShow`. Panels slide via `RectTransform.anchoredPosition` lerps.
  The cursor is visible and unlocked (`Start`), and all buttons are uGUI clicks. LeftShift+C → credits scene.
- **gameManager** (expanded): fields `playerFirstPerson`, `playerCar`, `bedPlayer`, `dialogueUI`, `isConversing`, `usingVending`, `isDead`, `ss`, `test`, `introCanvas`, `anyKeyText`,
  `blackPanel`, `blackPanel2`, `introBlackPanel`.
  - `Awake`: if `test && spawnFirstPerson`, it enables walking and disables the car rig, hides the intro and calls `StartScene`. Otherwise it shows `introCanvas` with the cursor visible and Confined.
  - `StartScene()` (from `introSubChain.NextText` at the end of the intro): locks the cursor, then `startWait` → invokes the static `sceneStarted` event and fades `introBlackPanel`.

## 2. Scripts that move or rotate a camera (or the player's view)

| class.method | transform written | driven by |
|---|---|---|
| `FirstPersonController.HandleMouseLook` | camera `localRotation` (pitch+roll), body `rotation` (yaw) | `Mouse X/Y` |
| `FirstPersonController.HandleHeadbob` / `HandleSway` | camera `localPosition` / roll | movement / `Horizontal` |
| `idleCam.PerformMouseMove` | own `localRotation` (pitch), `playerBody.localRotation` (yaw) | `Mouse X/Y` |
| `cashier`, `JoeDialogues`, `TommyDialogues`, `FrontDeskMan`, `gasStationTruckerDialogues`, `pickupTuckAtBreakdown`, `CreeperOnDoorDialogues` `.Update` | `playerCamera.transform.rotation = Lerp(rot, LookRotation(lookHere - cam), dt*lerpSpeed)` **every frame while `conversing`** (+ FOV lerp to iFOV-20) | script (forced look at NPC) |
| `truckerDialoguesInside.Update` | same on `playerCamera1` (FOV of cams 1 and 2 to iFOV-10) | script |
| `vendingMachine/VendingMachineCoffee.Update` | FOV lerp to iFOV+20 while using | script |
| `mainMenuManager.CamPos1/CamPos2` | menu `mainCamera` position and localRotation (lerp every frame) | UI state |
| `CameraShake.Update` | `camTransform.localPosition` (random) | script (scene usage unknown) |
| `fovZoom.Update` | FOV of camera + child camera | `Fire2` |
| `sofaMouseLook/sleepyMouseLook/homeworkMouseLook.PerformMouseMove` | as in Ep1 (Ep2: sleepy has no clamps, homework uses `FixedUpdate`, ±30 / 305..415) | `Mouse X/Y`, unused |
| `cameraControl.LateUpdate`, `CameraDefault`, `FreeCamera`, `MoveCamera.Update` | orbit/free/debug cams | mouse buttons, Mouse X/Y/ScrollWheel, WASDQE/arrows/PgUp/PgDn/Shift |

Not a camera: `truckDriverAimTargetMotion.Update` lerps the **NPC's** Animation Rigging aim target toward `lookForward/lookPlayer/lookLeft` (driver head).
`OnDoorCreeper.Update` moves the creeper to `playerT.position + playerT.forward*0.7` (jumpscare). Jumpscares (`ClosetJumpscare.PerformJumpscare`,
`FinalHorrorManagerEP2.PerformJumpscareAtDoor/AtRun`) disable `FirstPersonController` and `MouseLook`, enable CameraFilterPack effects on `playerCamera` and move the monster, not the camera.
**There is no Timeline/PlayableDirector usage and no cutscene camera in code.** The only `Animation.Play` calls are on doors.

### Car (`carEP2`): the player drives
- `FixedUpdate` (if `canDrive && !escPhone.isPaused`): `GetInput`, `HandleSteer`, then (after a 3 s delay, `initiateCarControls`) `AccelerateMotor` and `HandleMotor`.
- `GetInput` (if `startDelayDone`):
  - `horizontalInput = GetAxis("Horizontal")`, `verticalInput = GetAxis("Vertical")`.
  - `inBreaking = GetKey(Space)` (unused).
  - Engine start: if `engineStartPlay` and Vertical > 0 → start sound plus `EngineStartDelay`.
  - After the breakdown (`PlayerPrefs LogsSettled == 1`): **`GetKeyDown(W=119)`** tries to restart the engine (it fails, smoke; the first try calls `carBreakdownEventManager.CarNoStart`).
    This is a **real KeyCode.W, not the axis**, so the VR mapping must synthesise W from stick-forward.
- `AccelerateMotor`: `currentMotorForce` ramps toward `motorForce*vertical` or `-reverseMotorForce`.
- `HandleMotor`: `carRB.MovePosition(pos + forward*force*fixedDt)`.
- `HandleSteer`: `carRB.MoveRotation(Euler(up*horizontal*|force|*handelingFactor*3*dt) * rot)`. It turns only while moving, and the steering wheel mesh rotates by `horizontal*-3*...`.
- `Update`:
  - Collision slowdown; when `|force| < 1` the "carGetOut" control text is shown and **`GetKeyDown(Space)` → `GetOut`**.
  - When on foot: Fire1 + ray hit on the car within 4 m → `CarClicked` → `GetIn`. Item, boot and log checks apply.
- In VR the car rig moves in **FixedUpdate**, so update the VR rig in LateUpdate from the active camera to avoid jitter. Motor force changes: `slowAfterBridge`, `gasPump4`, `lowFuel*`.
- In-car interactables raycast from `Camera.main` (car cam): `carHorn` (Fire1 down/up = hold horn), `carLightToggle` (lights, radio `NextSong`).

### Truck: passenger, path driven
`pickupTuckAtBreakdown.GetIn` swaps `PLAYER` for `Truck Player` and activates `truckerDialoguesInside`. The truck moves along a PathCreator path in
`carBreakdownEventManager.Update` (`transform.position/rotation = path.GetPointAtDistance/GetRotationAtDistance(dstTravelled)`, in **Update**).
`truckerDialoguesInside.SceneOverWait` → `EP2 Motel Scene`. Traffic/NPC vehicles (`carScript`, `van`, `BadGuysVan`, `startVanAtGasStation`, `StartTowTruck`, `pickupTruckAtMotel`,
`civilianCarManager`) are path- or Translate-driven, with no input (except the debug keys below).

## 3. All Input.* calls (legacy `UnityEngine.Input`; no new Input System)

| input | used by |
|---|---|
| `GetAxisRaw("Horizontal"/"Vertical")` | `FirstPersonController.HandleMovementInput`, `get_IsSprinting` (Vertical) |
| `GetAxis("Horizontal")` | `FirstPersonController.HandleSway`, `carEP2.GetInput` (steer), `suspensionLogic` (demo) |
| `GetAxis("Vertical")` | `carEP2.GetInput` (throttle/reverse, engine start), `suspensionLogic` (demo) |
| `GetAxis("Mouse X"/"Mouse Y")` | `FirstPersonController.HandleMouseLook`, `idleCam`, Ep1 look scripts, `CameraDefault`, `FreeCamera`, `cameraControl`; `MouseLook` via CrossPlatformInputManager (+ `"Gamepad Look"`, inert) |
| `GetAxis("Mouse ScrollWheel")`, `GetMouseButton*`, `mousePosition` | `CameraDefault`, `FreeCamera`, `cameraControl`, `MoveCamera`, `colorpicker` (demo/debug) |
| `GetButtonDown("Fire1")` | all interactables (table in section 4), `carHorn` (also `GetButtonUp("Fire1")`) |
| `GetButton/Down/Up("Fire2")` | `fovZoom` (truck camera) |
| `GetKey(sprintKey)` (LeftShift 304) | `FirstPersonController.get_IsSprinting` |
| `GetKeyDown(jumpKey)` (Space 32) | `FirstPersonController.get_ShouldJump` |
| `GetKeyDown(crouchKey)` (LeftControl 306) | `FirstPersonController.get_ShouldCrouch` |
| `GetKey(zoomKey)` (default Mouse0 324, scene may differ) | `FirstPersonController.HandleZoomIn` |
| `GetKeyDown(Space)` | `carEP2.Update` (get out of car), `BedAtMotel(DarkScene).Update` (get up); test-only: exit conversation in all dialogue scripts and vending |
| `GetKey(Space)` | `carEP2.GetInput` (`inBreaking`, unused) |
| `GetKeyDown(W=119)` | `carEP2.GetInput` (restart engine after breakdown) |
| `GetKeyDown(G=103)` | `itemPick` (throw held item); `GasStationBadGuy.Update` (**not test-gated**: sends bad guy to tamper with the car); food/waterBottle (unused) |
| `GetKeyDown(Escape=27)` | `escPhone` (phone/pause) |
| `Input.anyKey` | `introSubChain`, `outroSubChain` (advance intro/outro text) |
| `GetKey(LeftShift)+GetKeyDown(G)` | **`GameMenuController.Update` → `DeletePlayerprefs()` (wipes saves!)**. Never send Shift and G together; better, exclude this method from the input transpiler |
| `GetKey(LeftShift)+GetKeyDown(C=99)` | `mainMenuManager.Update` → credits scene |
| `GetKeyDown(V=118)` | `startVanAtGasStation.Update` → `SetVanPos` (not test-gated, debug; don't map V) |
| test-only (`gm.test`) | `I`(105) `FirstPersonController` intoxicate; `H`(104) `ClosetCreeperFleeTrigger`; `B`(98) `CreeperOnDoorDialogues`; `J/K`(106/107) `FinalHorrorManagerEP2`; `F`(102) `FlashManager`; `Y`(121) `StartTowTruck`; `T`(116) `carBreakdownEventManager`; `R`(114) `truckerDialoguesInside` |
| debug | `P`(112) `GetKeyUp` in `EnableLights/EnableSound`; `K/L` `horrorEventsHandler` (Ep1); `F/E` Door/DoorRef (Ep1); `FreeCamera` WASDQER/arrows/PgUp/PgDn/Shift/Mouse0 |

Cursor lock/visible is set by: `gameManager.Awake/StartScene`, `escPhone.Open/ClosePhone`, `mainMenuManager.Start`, every dialogue script's
`ShowCursor` (visible + Confined) / `HideCursor` (`cashier`, `JoeDialogues`, `TommyDialogues`, `FrontDeskMan`, `gasStationTruckerDialogues`, `truckerDialoguesInside`,
`pickupTuckAtBreakdown`, `CreeperOnDoorDialogues`, `vendingMachine`, `VendingMachineCoffee`), and `JoeSneak.LoadConclusion`.

Suggested VR mapping:
- left stick → Horizontal/Vertical (also synthesise `W` keydown on stick-forward edge when in the car);
- right trigger → Fire1 (+ mouse click for UI);
- B → G (throw);
- A or right-stick-click → Space (get out / get up);
- left-stick-click → LeftShift (sprint);
- Y → Escape (phone);
- crouch → LeftControl or physical;
- any button → anyKey;
- never map I/H/B/J/K/F/Y/T/R/V/P and never combine Shift+G / Shift+C.

## 4. Interaction raycasts

All game interactables use `cam.ScreenPointToRay(Input.mousePosition)` + `Physics.Raycast(ray, out hit)` (no length; the distance check is
**player-to-object**, `Vector3.Distance(transform.position, mainPlayer.position)`), then `hit.collider.gameObject == gameObject` (or a tag), then `GetButtonDown("Fire1")`.
No game script uses `ViewportPointToRay` or a ray from `camera.forward`.

Camera source `Camera.main` (approx. distance limit):
- `BedAtMotel(DarkScene)` 3.8
- `CarBoot` 2.8
- `DrawerAtMotel` 2
- `DrawerItem` 2
- `MotelMainDoor`
- `MotelRoomCloset` 2
- `PhoneAtMotel` 2
- `SinkAtMotel` 1.5
- `TV_EP2` 2.5
- `VendingMachineCoffee` 4
- `VendingMachineNotUsable` 4
- `vendingMachine` 4
- `cashier` 2.8
- `JoeDialogues` 2
- `TommyDialogues` 2.8
- `FrontDeskMan` 2.8
- `CreeperOnDoorDialogues`
- `gasStationTruckerDialogues` 2
- `truckerDialoguesInside`
- `pickupTuckAtBreakdown` 2.8
- `carEP2` 4
- `carHorn`
- `carLightToggle`
- `gasPump4` 4 (tag `Clickable`)
- `logBarrier` 4/3.6
- `storeDoor` 2
- `itemPick` 1.8 (tags `StoreItem`/`BootItem`/`BuyItem`)
- `interactableObjectUI` 4 (dot)
- `invaderSeenFromParents`
- Ep1 leftovers: `Door*`, `Oven`, `food`, `waterBottle`, `sink`, `radio`, `tvScript`, `homeworkDesk`, `sleepCamRaycast`.

Serialized camera: Ep1 leftovers only (`sofaSwitch.playerCam`, `bedSwitch*.playerCam`, `phone.playerCam`, `bookClickDetector.homeworkCamera`, `food.sofaCamera`).

Look detection: `ViewTrigger.Update` uses `viewCamera.WorldToViewportPoint` (onScreen test, used by `FlashManager`, `FinalHorrorManagerEP2.jumpscareAtDoorViewTrigger`).
In VR this works with the eye camera, but the per-eye viewport is narrower, so verify.

The Ep1 hook still applies: one transpiler replacing `Camera.ScreenPointToRay(Vector3)` in all Assembly-CSharp methods with a controller ray.
`interactableObjectUI` measures its 4 m distance from `Camera.main.position`, which is fine.

## 5. Cameras

- `Camera.main` is used by all the interactables above plus `MoveCamera`, `lights.Start` (demo). No script creates cameras at runtime, apart from UIObject3D, which renders 3D objects into UI via its own camera (vending machine `window3D`).
  No `Camera.enabled`, `depth`, `targetTexture` or `cullingMask` writes in game code. Camera switching happens **only via rig `SetActive`** (section 1).
- **Two-camera rigs**: the car (`crashOnCollision.carCam1/carCam2`) and the truck (`truckerDialoguesInside.playerCamera1/2`, and `fovZoom.affectChildCam` = child camera 0).
  Probably a layered overlay or interior camera. In VR both need stereo rendering, or the second one must be disabled or merged. Check depth and cullingMask at runtime.
- Dialogue look-at (section 2) writes `playerCamera.transform.rotation`, which conflicts with HMD tracking. Skip it in VR (transpile or prefix the `set_rotation` in those `Update`s, or apply it to the rig yaw only).
  FOV lerps are harmless in stereo.
- Main menu: the menu camera lerps to `cam pos 1`/`cam pos 2` every frame. Parent the VR rig under it, or reset its pitch and roll.

## 6. UI and screen-space effects

All canvases come from the scenes, presumably ScreenSpaceOverlay. No game code sets `Canvas.renderMode` (only FirstPersonAIO, unused). An `EventSystem` and uGUI buttons exist in every scene.
- **Dialogues** (`Dialogues Canvas`, `gameManager.dialogueUI`):
  - Each NPC script shows `dialogueUI`, disables `FirstPersonController` (or `idleCam` in the truck), sets `gm.isConversing`, shows the cursor and types NPC text via `dialogueType.StartTyping` (TMP reveal).
  - Choices are 3 TMP texts `d1/d2/d3` on **uGUI Buttons**. Their OnClick → `dialogueManager.Dialogue1/2/3()` → static `dialogueManager.current.onDialogue1/2/3` events, which each NPC subscribes in `Start`.
  - **Choices require a mouse click on screen-space UI.** There is no keyboard alternative (Space exit is test-only).
  - VR needs a world-space dialogue panel with a laser pointer, or call `dialogueManager.current.Dialogue1/2/3()` directly from controller buttons.
- Subtitles: `showThisSub` (TMP, `ShowSub`/`ShowSubAndClose(text, time)`, `FindObjectOfType`).
- Control hints: TMP tagged `ControlsText` (set by `itemPick`, `carEP2`, `BedAtMotel`, `truckerDialoguesInside`). `carEP2.toDriveControlsText`.
- Intro and outro: `Intro Canvas` (`introSubChain` TMP chain, `anyKey`, tag `IntroSubText`; `gameManager.anyKeyText`), `outroSubChain` (ending), `typewriterEffect` (car-breakdown texts, `timeText`).
- Fades: `Image` tagged `BlackPanel` (`Graphic.CrossFadeAlpha`, used by every rig switch, SedateManager, scene ends). Also `gameManager.blackPanel2` and `introBlackPanel`.
  This must cover the HMD view (world-space quad in front of the head or a camera-attached canvas).
- Crosshair: `Crosshairs Canvas` / `Interactable Dot` (`interactableObjectUI`; hidden by `vendingMachine.crosshairsCanvas`).
- Phone: `escPhone.phoneCanvas` (Scrollbars, mouse) plus `notifCallerEP2` notifications (LeanPulse `notif`, `Text senderNameText/notificationText`, `escInfoText`, message panels using `setAsLastSibling`).
- Vending: `Vending Canvas` (`vendingMachine.vendingMachineCanvas`). The `vendingMachineLogic` buttons `NextItem/PrevItem/Buy` (uGUI, mouse) show a UIObject3D item preview. `CameraFilterPack_Blur_GaussianBlur gBlur` is enabled on the camera while it is open.
- Menus: main menu `Canvas_Menu` (mainMenuManager panels, Graphics/Audio settings sliders), `GameMenuController.menuCanvasObj` (DontDestroyOnLoad; `ButtonToggleMenu` sets `timeScale = 0`; button-only),
  `PermanentCanvas`, `EndCreditsManager`.
- Screen-space image effects (`OnRenderImage`; costly in VR and possibly wrong per eye):
  - `postVHSPro` (VHS look, presets `postVHSPro_First..Tape`, presumably on the player cameras in all scenes);
  - CameraFilterPack components toggled at runtime on the player camera:
    - `SedateManager` (3D_Anomaly, Blur_Focus, Distortion_Dream, Real_VHS, Film_Grain, Color_RGB + `intoxicatedBlur` object);
    - `ClosetJumpscare` and `FinalHorrorManagerEP2` (the same set + AAA_Blood_Hit);
    - `crashOnCollision` (on carCam1/carCam2 or playerCamera);
    - `SinkAtMotel` (Blood_Hit);
    - `vendingMachine*` (GaussianBlur);
  - also `FXAA`, `GlobalFog`, `ContrastStretch`, and a PostProcessing v2 volume (`Volume` in scenes).
  - If the effects break stereo, disable them or patch their `OnRenderImage`.
