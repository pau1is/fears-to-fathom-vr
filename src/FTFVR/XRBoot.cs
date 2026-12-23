// Unity 2019.3+ (Episode 2): there is no built-in VR any more and the game ships without XR Management.
// Starts Valve's OpenVR XR plugin by hand - what OpenVRLoader (com.valvesoftware.unity.openvr) does:
// the native XRSDKOpenVR.dll + its UnitySubsystemsManifest.json are copied into the game by tools/patch_vr.py,
// Unity registers the subsystem descriptors from the manifest at startup, and here we create + start them.
#if XRSDK
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR;

namespace FTFVR
{
    internal static class XRBoot
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct UserDefinedSettings
        {
            public ushort stereoRenderingMode;   // 0 multi pass, 1 single pass instanced
            public ushort initializationType;    // 1 scene, 2 overlay
            public ushort mirrorViewMode;        // 0 none, 1 left, 2 right, 3 OpenVR composite
            [MarshalAs(UnmanagedType.LPStr)] public string editorAppKey;
            [MarshalAs(UnmanagedType.LPStr)] public string actionManifestPath;
            [MarshalAs(UnmanagedType.LPStr)] public string applicationName;
        }

        [DllImport("XRSDKOpenVR", CharSet = CharSet.Ansi)]
        private static extern void SetUserDefinedSettings(UserDefinedSettings settings);

        [DllImport("XRSDKOpenVR", CharSet = CharSet.Ansi)]
        private static extern int GetInitializationResult();

        public static XRDisplaySubsystem Display;
        public static XRInputSubsystem InputSub;

        public static bool Start()
        {
            if (Track.Sim)
            {
                Plugin.Log.LogInfo("VR simulation without a headset (-vrsim)");
                return false;
            }
            if (Plugin.FlatRequested())
            {
                Plugin.Log.LogInfo("Flat screen mode (command line): VR not started");
                return false;
            }
#if EP4
            string want = Plugin.CfgRuntime.Value;
            bool steam = string.Equals(want, "SteamVR", StringComparison.OrdinalIgnoreCase), meta = string.Equals(want, "Meta", StringComparison.OrdinalIgnoreCase);
            if (!steam && !meta && SteamVRRunning()) { steam = true; Plugin.Log.LogInfo("SteamVR is already running: using it"); }
            if (!steam)
            {
                if (StartMeta()) return true;
                if (meta) return false;
            }
#endif
            try
            {
                if (!OpenVR.IsHmdPresent())
                {
                    Plugin.Log.LogInfo("No headset found by SteamVR: flat screen mode");
                    return false;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("VR_IsHmdPresent: " + e.Message); }
            try
            {
                var displays = new List<XRDisplaySubsystemDescriptor>();
                SubsystemManager.GetSubsystemDescriptors(displays);
                var inputs = new List<XRInputSubsystemDescriptor>();
                SubsystemManager.GetSubsystemDescriptors(inputs);
                string names = "";
                foreach (var d in displays) names += " display:" + d.id;
                foreach (var d in inputs) names += " input:" + d.id;
                Plugin.Log.LogInfo("XR descriptors:" + (names == "" ? " none" : names));

                XRDisplaySubsystemDescriptor dd = null;
                foreach (var d in displays) if (d.id == "OpenVR Display") dd = d;
                XRInputSubsystemDescriptor id = null;
                foreach (var d in inputs) if (d.id == "OpenVR Input") id = d;
                if (dd == null)
                {
                    Plugin.Log.LogError("OpenVR XR plugin not found - run tools/patch_vr.py for this game (UnitySubsystems/XRSDKOpenVR + Plugins/x86_64/XRSDKOpenVR.dll)");
                    return false;
                }

                UserDefinedSettings s;
                s.stereoRenderingMode = 0;
                s.initializationType = 1;
                s.mirrorViewMode = 2;
                s.editorAppKey = null;
                s.actionManifestPath = null;
                s.applicationName = null;
                SetUserDefinedSettings(s);

                Display = dd.Create();
                int err = GetInitializationResult();
                if (err != 0)
                {
                    Plugin.Log.LogError("OpenVR init failed, error " + err + (err == 108 ? " (HmdNotFound: headset off / SteamVR not running?)" : ""));
                    try { Display.Destroy(); } catch (Exception) { }
                    Display = null;
                    return false;
                }
                if (id != null) InputSub = id.Create();
                Display.Start();
                if (InputSub != null) InputSub.Start();
                Plugin.Log.LogInfo("OpenVR XR started: display running=" + Display.running + " input=" + (InputSub != null && InputSub.running));
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("XR start failed: " + e);
                return false;
            }
        }

        public static void Recenter()
        {
            if (Meta) Track.SoftRecenter();
            else if (InputSub != null) InputSub.TryRecenter();
        }

        // ---------------------------------------------------------------- Meta Horizon Link without SteamVR (Unity's Oculus XR plugin)

        public static bool Meta;    // running on Meta's own runtime

#if EP4
        [StructLayout(LayoutKind.Sequential)]
        private struct MetaSettings
        {
            public ushort sharedDepthBuffer, dashSupport, stereoRenderingMode, colorSpace, lowOverheadMode, optimizeBufferDiscards, phaseSync, symmetricProjection,
                subsampledLayout, lateLatching, lateLatchingDebug, enableTrackingOriginStageMode, spaceWarp, depthSubmission, foveatedRenderingMethod;
        }
        [DllImport("OculusXRPlugin", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool LoadOVRPlugin(string path);
        [DllImport("OculusXRPlugin", EntryPoint = "SetUserDefinedSettings")]
        private static extern void SetMetaSettings(MetaSettings settings);
        [DllImport("OculusXRPlugin")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool GetAppShouldQuit();
        [DllImport("OculusXRPlugin")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool GetShouldRestartSession();

        [DllImport("OculusXRPlugin")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool GetAppHasInputFocus();

        [StructLayout(LayoutKind.Sequential)]
        private struct RawControllers    // ovrpControllerState4
        {
            public uint connected, buttons, touches, nearTouches;
            public float leftTrigger, rightTrigger, leftGrip, rightGrip;
            public Vector2 leftStick, rightStick, leftPad, rightPad;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 96)] public byte[] rest;   // 32 bytes used, the others are a reserve
        }
        [DllImport("OVRPlugin", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ovrp_GetControllerState4(uint mask, ref RawControllers state);
        [DllImport("OVRPlugin", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr ovrp_GetVersion();

        // where controller data gets lost: Meta's library itself or Unity's input devices
        public static string InputState()
        {
            string s = "";
            try
            {
                s = "input focus " + GetAppHasInputFocus();
                RawControllers r = new RawControllers();
                r.rest = new byte[96];
                int e = ovrp_GetControllerState4(3, ref r);    // both Touch controllers
                s += ", library: result " + e + " connected " + r.connected.ToString("X") + " buttons " + r.buttons.ToString("X") + " touches " + r.touches.ToString("X")
                    + " triggers " + r.leftTrigger.ToString("F1") + "/" + r.rightTrigger.ToString("F1") + " sticks " + r.leftStick.ToString("F1") + r.rightStick.ToString("F1");
            }
            catch (Exception ex) { s += " (" + ex.Message + ")"; }
            var all = new List<InputDevice>();
            InputDevices.GetDevices(all);
            foreach (InputDevice d in all)
            {
                bool t; Vector3 p; InputTrackingState ts;
                s += " | " + d.name + " [" + d.characteristics + "] tracked " + (d.TryGetFeatureValue(CommonUsages.isTracked, out t) ? t.ToString() : "?")
                    + " state " + (d.TryGetFeatureValue(CommonUsages.trackingState, out ts) ? ts.ToString() : "?")
                    + " at " + (d.TryGetFeatureValue(CommonUsages.devicePosition, out p) ? p.ToString("F2") : "?");
            }
            return s;
        }

        private static bool SteamVRRunning()
        {
            try { return System.Diagnostics.Process.GetProcessesByName("vrserver").Length > 0; }
            catch (Exception) { return false; }
        }

        // OVRPlugin talks to the system's active OpenXR runtime. If that is SteamVR's, point this process (only) to Meta's.
        private static void UseMetaOpenXR()
        {
            const string var = "XR_RUNTIME_JSON", key = @"SOFTWARE\Khronos\OpenXR\1";
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(var))) return;
            try
            {
                string active, meta = null;
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key)) active = k == null ? "" : k.GetValue("ActiveRuntime") as string ?? "";
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key + @"\AvailableRuntimes"))
                    if (k != null) foreach (string n in k.GetValueNames()) if (n.EndsWith("oculus_openxr_64.json", StringComparison.OrdinalIgnoreCase)) meta = n;
                Plugin.Log.LogInfo("Meta: OpenXR runtime " + active + (meta == null ? " (Meta's is not registered)" : ""));
                if (meta != null && !string.Equals(active, meta, StringComparison.OrdinalIgnoreCase)) Environment.SetEnvironmentVariable(var, meta);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Meta: OpenXR runtime: " + e.Message); }
        }

        private static bool StartMeta()
        {
            try
            {
                var displays = new List<XRDisplaySubsystemDescriptor>();
                SubsystemManager.GetSubsystemDescriptors(displays);
                var inputs = new List<XRInputSubsystemDescriptor>();
                SubsystemManager.GetSubsystemDescriptors(inputs);
                XRDisplaySubsystemDescriptor dd = displays.Find(d => d.id == "oculus display");
                XRInputSubsystemDescriptor id = inputs.Find(d => d.id == "oculus input");
                if (dd == null || id == null) { Plugin.Log.LogInfo("Meta: Oculus XR plugin is not installed in the game folder"); return false; }
                UseMetaOpenXR();
                if (!LoadOVRPlugin("")) { Plugin.Log.LogWarning("Meta: OVRPlugin.dll did not load"); return false; }

                MetaSettings s = new MetaSettings();
                s.dashSupport = 1;                 // the Meta menu opens over the game
                s.stereoRenderingMode = 0;         // multi pass, as with SteamVR
                s.colorSpace = (ushort)(QualitySettings.activeColorSpace == ColorSpace.Linear ? 1 : 0);
                s.optimizeBufferDiscards = 1;
                SetMetaSettings(s);

                Display = dd.Create();
                if (Display != null) InputSub = id.Create();
                if (Display == null || InputSub == null)
                {
                    Plugin.Log.LogInfo("Meta: no headset (is Link connected?)");
                    StopMeta();
                    return false;
                }
                Display.Start();
                InputSub.Start();
                if (!Display.running)
                {
                    Plugin.Log.LogInfo("Meta: the display did not start");
                    StopMeta();
                    return false;
                }
                Meta = true;
                try { Plugin.Log.LogInfo("Meta: OVRPlugin " + Marshal.PtrToStringAnsi(ovrp_GetVersion())); } catch (Exception) { }
                Application.onBeforeRender += MetaSession;
                Plugin.Log.LogInfo("Meta Horizon Link started, without SteamVR: display running=" + Display.running + " input=" + InputSub.running);
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Meta start failed: " + e);
                StopMeta();
                return false;
            }
        }

        private static void StopMeta()
        {
            try { if (InputSub != null) InputSub.Destroy(); } catch (Exception) { }
            try { if (Display != null) Display.Destroy(); } catch (Exception) { }
            InputSub = null; Display = null;
        }

        private static bool lost;
        private static float nextInputLog = 5f;
        private static int inputLogs;
        private static void MetaSession()
        {
            if (GetAppShouldQuit()) { Plugin.Log.LogInfo("Meta: closed from the Meta menu"); Application.Quit(); }
            if (inputLogs < 40 && Time.unscaledTime > nextInputLog)
            {
                bool ok = VRControllers.Left.Connected && VRControllers.Right.Connected;
                nextInputLog = Time.unscaledTime + (ok ? 30f : 5f);
                inputLogs++;
                Plugin.Log.LogInfo("Meta: " + InputState());
            }
            bool l = GetShouldRestartSession();
            if (l != lost) { lost = l; Plugin.Log.LogWarning(l ? "Meta: the Link session was lost, restart the game" : "Meta: the Link session is back"); }
        }
#endif
    }
}
#endif
