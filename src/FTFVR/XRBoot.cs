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
            if (InputSub != null) InputSub.TryRecenter();
        }
    }
}
#endif
