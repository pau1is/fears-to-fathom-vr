// Fears to Fathom VR - BepInEx 5 plugin. Episode 1: Unity 2018.4 built-in VR + OpenVR; the others: Unity 2020.3 / 2021.3 + OpenVR XR plugin (XRBoot).
using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace FTFVR
{
    [BepInPlugin("ftf.vr", "Fears to Fathom VR", "0.4.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static Harmony Harmony;

        internal static ConfigEntry<string> CfgBindings;
        internal static ConfigEntry<string> CfgVirtualButtons;
        internal static ConfigEntry<bool> CfgLogInputs;
        internal static ConfigEntry<bool> CfgMousePitch;
        internal static ConfigEntry<bool> CfgMouseYaw;
        internal static ConfigEntry<bool> CfgSnapTurn;
        internal static ConfigEntry<float> CfgSnapAngle;
        internal static ConfigEntry<float> CfgSmoothTurnSpeed;
        internal static ConfigEntry<KeyCode> CfgRecenterKey;
        internal static ConfigEntry<float> CfgAimPitch;
        internal static ConfigEntry<bool> CfgShowHands;
        internal static ConfigEntry<bool> CfgLaser;
        internal static ConfigEntry<bool> CfgLogControllers;
        internal static ConfigEntry<bool> CfgLogRig;
        internal static ConfigEntry<bool> CfgNoHeadBob;
#if EP1 || EP2
        internal static ConfigEntry<bool> CfgSteadyView;
#endif
        internal static ConfigEntry<bool> CfgRoomScale;
        internal static ConfigEntry<string> CfgMoveDirection;
        internal static ConfigEntry<bool> CfgLogMove;
        internal static ConfigEntry<float> CfgRenderScale;
        internal static ConfigEntry<int> CfgMsaa;
        internal static ConfigEntry<float> CfgTextResolution;
        internal static ConfigEntry<string> CfgCanvasScale;
        internal static ConfigEntry<string> CfgVhs;
        internal static ConfigEntry<float> CfgGrain, CfgGrainSize;
#if EP4
        internal static ConfigEntry<string> CfgPerformance;
        internal static ConfigEntry<bool> CfgAutoResolution;
        internal static ConfigEntry<bool> CfgZombieVR;
        internal static ConfigEntry<string> CfgZombieGrip;
#endif
        internal static ConfigEntry<bool> CfgNoBlurEffects;
        internal static ConfigEntry<float> CfgHudFollowAngle;
        internal static ConfigEntry<float> CfgScrollSpeed;
        internal static ConfigEntry<bool> CfgDumpUI;
        internal static ConfigEntry<bool> CfgSurfaceDot;
        internal static ConfigEntry<bool> CfgItemsInHand;
        internal static ConfigEntry<string> CfgItemHand;
        internal static ConfigEntry<string> CfgItemOffset;
        internal static ConfigEntry<string> CfgItemRotation;
        internal static ConfigEntry<bool> CfgStopAtWalls;
        internal static ConfigEntry<float> CfgHeadRadius;
        internal static ConfigEntry<float> CfgBlurDim;
        internal static ConfigEntry<float> CfgRoomScaleDeadzone;
        internal static ConfigEntry<bool> CfgAimWithHand;
        internal static ConfigEntry<string> CfgHideUI;
        internal static ConfigEntry<float> CfgHudDistance;
        internal static ConfigEntry<float> CfgHudWidth;
        internal static ConfigEntry<float> CfgHudHeight;

        internal static ConfigEntry<bool> CfgStickMenus;
        internal static ConfigEntry<bool> CfgHints;
        internal static ConfigEntry<string> CfgRuntime;
#if EP4
        internal static ConfigEntry<float> CfgZoomSpeed;
        internal static ConfigEntry<float> CfgScopeSize;
        internal static ConfigEntry<float> CfgScopeSteady;
        internal static ConfigEntry<int> CfgScopeResolution;
        internal static ConfigEntry<float> CfgWipeSize;
#endif

        private float nextCtrlLog;
        private DateTime configTime;
        private float nextConfigCheck;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            CfgBindings = Config.Bind("Input", "Bindings",
#if EP4
                // Ep4: C = crouch, Space = get up / jump, G = throw the held item, F = flashlight, right mouse button = binoculars / second use
                "Mouse0=RightTrigger, Mouse1=RightGrip, Space=A, G=B, F=LeftTrigger, Escape=Y, C=RightStickClick, LeftControl=RightStickClick, LeftShift=LeftStickClick",
#elif EP3
                // Ep3: C / LeftControl = crouch, Space = get up / jump, G = throw, F = flashlight, right mouse button = second use / night vision, W A S D = cameras
                "Mouse0=RightTrigger, Mouse1=RightGrip, Space=A, G=B, F=LeftTrigger, Escape=Y, C=RightStickClick, LeftControl=RightStickClick, LeftShift=LeftStickClick, W=LeftStickUp, S=LeftStickDown, A=LeftStickLeft, D=LeftStickRight",
#elif XRSDK
                // Ep2: Space = get out of the car / get up / jump, G = throw the held item, W = restart the engine
                "Mouse0=RightTrigger, Mouse1=RightGrip, Space=A, G=B, Escape=Y, C=RightStickClick, LeftControl=RightStickClick, LeftShift=LeftStickClick, W=LeftStickUp",
#else
                "Mouse0=RightTrigger, Mouse1=RightGrip, Space=A, E=A, G=B, Escape=Y, C=RightStickClick, LeftControl=RightStickClick, LeftShift=LeftStickClick",
#endif
                "Keyboard / mouse key = VR button(s) that press it. Keys: Unity KeyCode names (Mouse0 = left mouse button). " +
                "VR buttons: " + string.Join(" ", Enum.GetNames(typeof(VRButton))) + ". Several buttons: A|B.");
            CfgVirtualButtons = Config.Bind("Input", "VirtualButtons",
                "Fire1=Mouse0, Fire2=Mouse1, Fire3=Mouse2, Jump=Space, Crouch=LeftControl, Submit=Return, Cancel=Escape",
                "Input.GetButton names -> key (then the key's VR binding applies).");
            CfgLogInputs = Config.Bind("Debug", "LogGameInputs", true,
                "Log every distinct key / axis the game asks for (to find what to bind).");
            CfgMousePitch = Config.Bind("Look", "MousePitch", false, "Let the mouse tilt the view up / down in VR (normally the headset does it).");
            CfgMouseYaw = Config.Bind("Look", "MouseYaw", true, "Let the mouse turn the player in VR.");
            CfgSnapTurn = Config.Bind("Turn", "SnapTurn", true, "Right stick left / right: snap turn (true) or smooth turn (false).");
            CfgSnapAngle = Config.Bind("Turn", "SnapAngle", 30f, "Degrees per snap turn.");
            CfgSmoothTurnSpeed = Config.Bind("Turn", "SmoothSpeed", 120f, "Degrees per second for smooth turning.");
            CfgMoveDirection = Config.Bind("Move", "Direction", "Head", "Left stick forward = where you look (Head), where the left controller points (LeftHand) or where the body faces (Body).");
            CfgLogMove = Config.Bind("Debug", "LogMove", false, "Log movement direction once a second while the stick is pushed.");
            CfgRenderScale = Config.Bind("Graphics", "RenderScale", 1.0f, "Eye texture resolution multiplier (1 = SteamVR's recommended size). Higher = sharper, slower.");
            CfgRuntime = Config.Bind("VR", "Runtime", "Auto", "Auto = Meta Horizon Link directly, SteamVR only if it is already running or Link isn't there; Meta = only Meta Horizon Link; SteamVR = only SteamVR. Takes effect at the next start.");
#if EP4
            CfgPerformance = Config.Bind("Graphics", "Performance", "Balanced", "Original = the game's own settings; Balanced = cheaper landscape and distant shadows, hardly visible; Fast = shorter shadows, simpler trees.");
            CfgZombieVR = Config.Bind("ZombieGame", "InsideVR", true, "The shooter on the tower's computer is played from the inside: 6DOF view, shotgun in the right hand, Y = back to the computer. Off: it stays in its window (left stick walks, right stick looks).");
            CfgZombieGrip = Config.Bind("ZombieGame", "Grip", "0.45,-0.3,0", "Where the hand holds the shotgun: -1..1 along its length (1 = stock), height and width. Takes effect at the next round.");
            CfgAutoResolution = Config.Bind("Graphics", "AutoResolution", false, "Lower the resolution (down to 80% of RenderScale) and use at most 2x MSAA while the graphics card can't keep up, e.g. in tall grass; raise both (up to 112%) where there is time.");
#endif
            CfgMsaa = Config.Bind("Graphics", "MSAA",
4,  "Anti-aliasing samples for the headset image (0, 2, 4, 8). Smoother edges, slower.");
            CfgTextResolution = Config.Bind("UI", "TextResolution", 2000f, "Pixels across the HUD width that menu / dialogue / phone text is drawn with. Higher = sharper text.");
            CfgVhs = Config.Bind("Graphics", "VHS", "Light",
                "The game's VHS screen effect: Full (as on the monitor), Light (colour only, sharper in VR), Off.");
            CfgGrain = Config.Bind("Graphics", "Grain", 0.2f,
                "Film grain over the picture, 0 = none ... 1 = strong. Doesn't blur, unlike VHS.");
            CfgGrainSize = Config.Bind("Graphics", "GrainSize", 1f, "Size of the grains, 0.3 - 3.");
            CfgNoBlurEffects = Config.Bind("Graphics", "NoBlurEffects", true, "Turn off temporal AA, depth of field, motion blur, lens distortion, chromatic aberration and grain in VR.");
            CfgCanvasScale = Config.Bind("UI", "CanvasScale",
#if XRSDK
                "Dialogues Canvas=1.6, Subs=1.3",
#else
                "",
#endif
                "Make single HUD canvases bigger / smaller: name=factor, comma separated (names are in the log: 'UI: ... -> HUD').");
            CfgHudFollowAngle = Config.Bind("UI", "FollowAngle", 50f, "The HUD / menu stays in place until you look this many degrees away from it, then moves in front of you again.");
            CfgRecenterKey = Config.Bind("Tracking", "RecenterKey", KeyCode.F8, "Keyboard key to re-centre the view (also: X on the left controller).");
            CfgAimPitch = Config.Bind("Hands", "AimPitch", 0f, "Tilt (degrees) of the pointing ray relative to the controller. Positive = down.");
            CfgShowHands = Config.Bind("Hands", "ShowHands", true, "Show simple controller models.");
            CfgLaser = Config.Bind("Hands", "Laser", true, "Show a pointing ray from the right controller.");
            CfgNoHeadBob = Config.Bind("Comfort", "DisableHeadBob", true, "Turn off the game's head bobbing / camera shake while in VR.");
#if EP1 || EP2
            CfgSteadyView = Config.Bind("Comfort", "SteadyView", true, "Even out the player's movement: no shaking next to furniture and on stairs.");
#endif
            CfgRoomScale = Config.Bind("Move", "RoomScale", true, "Walking in your room moves the character (walls stop it).");
            CfgRoomScaleDeadzone = Config.Bind("Move", "RoomScaleDeadzone", 0f, "How far (m) the head may move away from the body before the body follows.");
            CfgAimWithHand = Config.Bind("Hands", "AimWithHand", true, "Doors / items / switches are chosen by what the right controller points at (instead of the view centre).");
            CfgHideUI = Config.Bind("UI", "Hide", "Interactable Dot,AutoCrosshair,StaminaMeter", "UI objects (names) hidden in VR. The laser replaces the crosshair dot.");
            CfgHudDistance = Config.Bind("UI", "HudDistance", 1.0f, "Distance (m) of the HUD / menus / subtitles in front of the eyes.");
            CfgHudWidth = Config.Bind("UI", "HudWidth", 1.1f, "Width (m) of the HUD plane.");
            CfgHudHeight = Config.Bind("UI", "HudHeight", -0.05f, "Vertical offset (m) of the HUD plane.");
            CfgLogRig = Config.Bind("Debug", "LogRig", false, "Log camera / head / hand / HUD positions every 2 s.");
            CfgScrollSpeed = Config.Bind("UI", "ScrollSpeed", 150f, "Right stick up / down scrolls lists you point at (phone messages). Higher = faster.");
            CfgItemsInHand = Config.Bind("Items", "InHand", true, "Food / water bottle you pick up is held in a controller instead of floating in front of your face.");
#if EP3 || EP4
            CfgItemHand = Config.Bind("Items", "Hand", "Right", "Controller that holds picked-up items: Left or Right. The flashlight is in the other one.");
#else
            CfgItemHand = Config.Bind("Items", "Hand", "Left", "Controller that holds picked-up items: Left or Right.");
#endif
            CfgItemOffset = Config.Bind("Items", "Offset", "0,-0.02,0.06", "Position (x,y,z metres, controller space: x right, y up, z forward) of a held item.");
            CfgItemRotation = Config.Bind("Items", "Rotation",
#if EP3 || EP4
                "0,0,0",
#else
                "40,0,0",
#endif
                "Rotation (x,y,z degrees) of a held item relative to the controller.");
            CfgStopAtWalls = Config.Bind("Head", "StopAtWalls", true, "Leaning / walking into a wall or door: the view stops at it instead of going through.");
            CfgHeadRadius = Config.Bind("Head", "HeadRadius", 0.12f, "Head size (metres) for the wall check.");
            CfgSurfaceDot = Config.Bind("Hands", "SurfaceDot", false, "Show a small white dot where the ray hits any surface (the yellow dot on usable things is always shown).");
            CfgBlurDim = Config.Bind("UI", "BlurDim", 0.6f, "Darkness of the panel that replaces the phone's background blur (0 = none, 1 = black).");
            CfgDumpUI = Config.Bind("Debug", "DumpUI", false, "Write every HUD canvas's objects to the log once (to find UI problems).");
            CfgLogControllers = Config.Bind("Debug", "LogControllers", false, "Log controller state every second.");

            CfgStickMenus = Config.Bind("UI", "StickMenus", true, "Menus and dialogue answers can be picked with the left stick and pressed with A (pointing with the ray works too).");
            CfgHints = Config.Bind("UI", "ControllerHints", true, "Show controller buttons instead of keys in the game's control hints.");
#if EP4
            CfgZoomSpeed = Config.Bind("Binoculars", "ZoomSpeed", 25f, "Right stick up / down zooms the binoculars and the photo camera: degrees of view per second.");
            CfgScopeSize = Config.Bind("Binoculars", "LensSize", 55f, "How big the round picture is (degrees of your view).");
            CfgScopeSteady = Config.Bind("Binoculars", "Steady", 0.6f, "Calms the trembling of the zoomed picture: 0 = off, 1 = strongest (the picture lags a little behind the head).");
            CfgScopeResolution = Config.Bind("Binoculars", "Resolution", 1536, "Pixels across the zoomed picture. Higher = sharper, slower.");
            CfgWipeSize = Config.Bind("Binoculars", "WipeSize", 1f, "Size of the cloth when wiping the dirty lenses (hold the trigger and move the hand).");
#endif

            Config.ConfigReloaded += (s, e) => InputShim.ReloadBindings();
            // re-read the .cfg when it is saved, so settings can be tuned while playing
            // (FileSystemWatcher isn't implemented in this Unity's Mono: poll the file time instead)
            try { configTime = System.IO.File.GetLastWriteTimeUtc(Config.ConfigFilePath); } catch (Exception) { }
            InputShim.ReloadBindings();

            Harmony = new Harmony("ftf.vr");
            try { InputShim.PatchGame(Harmony); }
            catch (Exception e) { Log.LogError("Input patching failed: " + e); }
            Patches.Apply(Harmony);
#if !EP1
            try { Hints.Apply(Harmony); }
            catch (Exception e) { Log.LogError("Hints: " + e.Message); }
#endif

            VRRig.Init();
            HeldItems.Init();
            VRUI.Init();
            SceneManager.sceneLoaded += OnSceneLoaded;
#if XRSDK
            XRBoot.Start();
#else
            if (FlatRequested()) StartCoroutine(StopBuiltInVR());
            else if (!Track.Sim) StartCoroutine(XRBoot.Start());
#endif
            Log.LogInfo("Loaded. XR enabled=" + XRSettings.enabled + " device='" + XRSettings.loadedDeviceName + "' present=" + VRMod.Present()
                + " model='" + VRMod.Model() + "'");
        }

        // flat-screen start: "-vrmode None" or "-novr" on the command line
        public static bool FlatRequested()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-novr", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(args[i], "-vrmode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length
                    && string.Equals(args[i + 1], "None", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

#if !XRSDK
        // Episode 1's data files switch built-in VR on for good: unload the VR device again
        private System.Collections.IEnumerator StopBuiltInVR()
        {
            XRSettings.LoadDeviceByName("");
            yield return null;
            XRSettings.enabled = false;
            Log.LogInfo("Flat screen mode (command line): VR device unloaded, XR enabled=" + XRSettings.enabled);
        }
#endif

        private void OnSceneLoaded(Scene s, LoadSceneMode mode)
        {
            Log.LogInfo("Scene loaded: " + s.name + " (" + mode + ")");
            if (VRMod.ActiveNow()) VRRig.CaptureBases(s);
#if EP4
            if (mode == LoadSceneMode.Additive) return;     // the zombie game opening on the computer
#endif
#if !EP1
            if (VRMod.ActiveNow()) Cinema.OnSceneLoaded();
#endif
#if !EP4
            if (VRMod.ActiveNow()) VRUI.FindFades();
#endif
            if (VRMod.Active) VRRig.Recenter("scene " + s.name);
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextConfigCheck)
            {
                nextConfigCheck = Time.unscaledTime + 1f;
                try
                {
                    DateTime t = System.IO.File.GetLastWriteTimeUtc(Config.ConfigFilePath);
                    if (t != configTime)
                    {
                        configTime = t;
                        Config.Reload();
                        configTime = System.IO.File.GetLastWriteTimeUtc(Config.ConfigFilePath);
                        Log.LogInfo("Settings re-read from " + Config.ConfigFilePath);
                    }
                }
                catch (Exception e) { Log.LogWarning("Settings reload: " + e.Message); }
            }
            VRMod.Update();
            if (!VRMod.Active) return;
            VRMod.Work.Start();
            Track.UpdateSim();
            VRControllers.Poll();
#if EP4
            ZombieVR.Tick();
#endif
            VRRig.Update();
#if EP1 || EP2
            Locomotion.SteadyView();
#endif
            ScreenEffects.Update();
            VRRig.ApplyHead();
            Episode.Update();
#if EP4
            VRScope.Update();
            Perf.Update();
#endif
            VRUI.Update();
            Locomotion.Update();
            HeldItems.Update();
            VRMod.Work.Stop();

            if (Time.unscaledTime >= nextCtrlLog)
            {
                nextCtrlLog = Time.unscaledTime + 2f;
                if (CfgLogControllers.Value) Log.LogInfo(VRControllers.Describe());
                if (CfgLogRig.Value) Log.LogInfo(VRRig.Describe());
#if EP4
                if (CfgLogRig.Value && VRScope.Active) Log.LogInfo(VRScope.Describe());
#endif
            }
        }

#if EP1 || EP2
        private void FixedUpdate() { if (VRMod.Active) Locomotion.FixedUpdate(); }
#endif

        private void LateUpdate()
        {
            if (!VRMod.Active) return;
            VRMod.Work.Start();
            Locomotion.LateUpdate();
#if EP1 || EP2
            Locomotion.SteadyView();
#endif
            VRRig.ApplyHead();
            HeldItems.LateUpdate();
#if EP4
            VRScope.Place();
            ZombieVR.Place();
#endif
            VRUI.LateUpdate();
            VRMod.Work.Stop();
            VRMod.EndFrame();
            Track.AfterFrame();
        }

        internal static Vector3 ParseVector(string s)
        {
            Vector3 v = Vector3.zero;
            if (string.IsNullOrEmpty(s)) return v;
            string[] p = s.Split(',');
            for (int i = 0; i < 3 && i < p.Length; i++)
            {
                float f;
                if (float.TryParse(p[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) v[i] = f;
            }
            return v;
        }

        internal static string Path(Transform t)
        {
            string p = t.name;
            for (Transform x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
            return p;
        }
    }

    internal static class VRMod
    {
        public static bool Active;
        private static bool wasActive;

        public static bool ActiveNow() { return Track.Sim || (XRSettings.enabled && Present()); }

#if XRSDK
        public static bool Present() { return XRBoot.Display != null && XRBoot.Display.running; }
        public static string Model()
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return head.isValid ? head.name : "";
        }
#else
        public static bool Present() { return XRDevice.isPresent; }
        public static string Model() { return XRDevice.model; }
#endif

        private static float xDown = -1f;
        private static float appliedScale = -1f;
        private static int appliedMsaa = -1;
        private static float nextPerfLog;

        // what the frames were like since the last log line
        public static readonly System.Diagnostics.Stopwatch Work = new System.Diagnostics.Stopwatch();   // this mod's own code
        private static int frames, late, timed;
        private static float time, longest, gpuSum, cpuSum, workMax;
        private static double workSum;

        public static void EndFrame()
        {
            float dt = Time.unscaledDeltaTime * 1000f, w = (float)Work.Elapsed.TotalMilliseconds;
            Work.Reset();
            frames++; time += dt; workSum += w;
            if (dt > longest) longest = dt;
            if (w > workMax) workMax = w;
            if (dt > 16f) late++;
            float gpu, cpu;
            bool measured = false;
            gpu = cpu = 0f;
#if XRSDK
            if (XRBoot.Meta)
            {
                measured = XRBoot.Display != null && XRBoot.Display.TryGetAppGPUTimeLastFrame(out gpu) && gpu > 0f;
                if (gpu < 0.2f) gpu *= 1000f;   // seconds
            }
            else
#endif
            measured = !Track.Sim && !XRBoot.Meta && OpenVR.FrameTiming(out gpu, out cpu);
            if (measured)
            {
                timed++; gpuSum += gpu; cpuSum += cpu;
#if EP4
                float hz;
                if (XRBoot.Display == null || !XRBoot.Display.TryGetDisplayRefreshRate(out hz) || hz < 30f) hz = 72f;
                Perf.Frame(gpu, 1000f / hz);
#endif
            }
            else gpu = cpu = 0f;
#if EP4
            Perf.Diagnose(gpu, cpu);
#endif
        }

        private static string FrameReport()
        {
            if (frames == 0) return "";
            string s = ", fps " + (frames * 1000f / time).ToString("F0") + ", late frames " + (100 * late / frames) + "%, longest " + longest.ToString("F0") + " ms, mod " + (workSum / frames).ToString("F2") + " (max " + workMax.ToString("F1") + ") ms";
            bool meta = XRBoot.Meta;
            if (timed > 0) s += (meta ? ", Meta: GPU " : ", SteamVR: GPU ") + (gpuSum / timed).ToString("F1") + " CPU " + (cpuSum / timed).ToString("F1") + " ms";
            frames = late = timed = 0; time = longest = gpuSum = cpuSum = workMax = 0f; workSum = 0;
            return s;
        }

        // render scale / MSAA (re-applied when the .cfg changes)
        private static void ApplyGraphics()
        {
            float scale = Mathf.Clamp(Plugin.CfgRenderScale.Value, 0.5f, 2.5f);
#if EP4
            scale *= Perf.Scale * Perf.TestScale;
#endif
            if (scale != appliedScale)
            {
                appliedScale = scale;
                XRSettings.eyeTextureResolutionScale = scale;
                Plugin.Log.LogInfo("Render scale " + scale.ToString("F2"));
                nextPerfLog = Time.unscaledTime + 1f;
            }
            int msaa = Plugin.CfgMsaa.Value;
            msaa = msaa >= 8 ? 8 : msaa >= 4 ? 4 : msaa >= 2 ? 2 : 1;
#if EP4
            msaa = Mathf.Min(msaa, Perf.MaxMsaa);
#endif
            // the game sets its own quality level (without anti-aliasing) when a scene loads
            if (msaa != appliedMsaa || QualitySettings.antiAliasing != (msaa > 1 ? msaa : 0))
            {
                appliedMsaa = msaa;
                QualitySettings.antiAliasing = msaa > 1 ? msaa : 0;
#if XRSDK
                if (XRBoot.Display != null) XRBoot.Display.SetMSAALevel(msaa);
#endif
                Plugin.Log.LogInfo("MSAA " + msaa + "x");
            }
            if (Time.unscaledTime >= nextPerfLog)
            {
                nextPerfLog = Time.unscaledTime + 10f;
                string perf = "Graphics: eye texture " + XRSettings.eyeTextureWidth + "x" + XRSettings.eyeTextureHeight
                    + " (scale " + XRSettings.eyeTextureResolutionScale.ToString("F2") + "), MSAA " + QualitySettings.antiAliasing
                    + FrameReport();
#if XRSDK
                float hz; int dropped;
                if (XRBoot.Display != null)
                {
                    if (XRBoot.Display.TryGetDisplayRefreshRate(out hz)) perf += ", display " + hz.ToString("F0") + " Hz";
                    if (XRBoot.Display.TryGetDroppedFrameCount(out dropped)) perf += ", dropped " + dropped;
                }
#endif
                Plugin.Log.LogInfo(perf);
            }
        }

        public static void Update()
        {
            Active = ActiveNow();
            if (Active && !wasActive)
            {
                Plugin.Log.LogInfo("VR active: " + XRSettings.loadedDeviceName + " / " + Model() + " refresh " + XRDevice.refreshRate.ToString("F0")
                    + " Hz, eye texture " + XRSettings.eyeTextureWidth + "x" + XRSettings.eyeTextureHeight + ", stereo " + XRSettings.stereoRenderingMode);
                OpenVR.AllowRetry();
                Application.runInBackground = true;
                appliedScale = -1f;
                appliedMsaa = -1;
                nextPerfLog = Time.unscaledTime + 5f;
                VRRig.SetupTracking();
            }
            if (!Active && wasActive) Plugin.Log.LogInfo("VR inactive");
            wasActive = Active;
            if (!Active) return;

            ApplyGraphics();
            if (Input.GetKeyDown(Plugin.CfgRecenterKey.Value)) VRRig.Recenter("key");
            // X: view and place; the height too unless you are ducking or kneeling right now. Held for a second: the height in any case.
            if (VRControllers.Down(VRButton.X)) { xDown = Time.unscaledTime; VRRig.Recenter("X button", true); }
            if (xDown > 0f && !VRControllers.Get(VRButton.X)) xDown = -1f;
            if (xDown > 0f && Time.unscaledTime - xDown > 1f) { xDown = -1f; VRRig.Recenter("X held"); }
        }
    }
}
