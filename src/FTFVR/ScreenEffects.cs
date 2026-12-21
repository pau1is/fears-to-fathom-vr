// Full-screen effects made for a flat screen smear the headset image:
//  * postVHSPro (VHS look): colour bleed, ghosting feedback, jitter, CRT line pixelation, noise that differs per eye.
//    "Light" keeps only its colour / signal tweak, "Off" removes it, "Full" leaves it alone.
//  * Post Processing v2: temporal anti-aliasing, depth of field, motion blur, lens distortion, chromatic aberration, grain.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace FTFVR
{
    internal static class ScreenEffects
    {
        private static float nextScan;
        private static readonly HashSet<int> logged = new HashSet<int>();
        private static string lastMode;
        private static bool lastNoBlur;

        // postVHSPro fields switched off in "Light" mode
        private static readonly string[] vhsOff = {
            "g_showCRT", "g_showNoise", "g_showJitter", "g_showFeedback", "g_showExtra",
            "bleedOn", "fisheyeOn", "vignetteOn", "filmgrainOn", "signalNoiseOn", "tapeNoiseOn", "lineNoiseOn",
            "scanLinesOn", "linesFloatOn", "stretchOn", "twitchHOn", "twitchVOn", "jitterHOn", "jitterVOn", "feedbackOn",
        };

        public static void Update()
        {
            string mode = Plugin.CfgVhs.Value;
            bool noBlur = Plugin.CfgNoBlurEffects.Value;
            if (mode != lastMode || noBlur != lastNoBlur) { lastMode = mode; lastNoBlur = noBlur; nextScan = 0f; logged.Clear(); }
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            Camera cam = VRRig.Cam;
            if (cam == null) return;

            // the game turns its effects on / off on whatever camera it uses: check all of the rig
            Transform top = cam.transform.parent != null ? cam.transform.parent : cam.transform;
            foreach (MonoBehaviour b in top.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (b == null) continue;
                if (b.GetType().Name == "postVHSPro") Vhs(b, mode);
            }

            if (!noBlur) return;
            foreach (PostProcessLayer l in top.GetComponentsInChildren<PostProcessLayer>(true))
            {
                if (l.antialiasingMode == PostProcessLayer.Antialiasing.TemporalAntialiasing)
                {
                    l.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
                    Plugin.Log.LogInfo("Effects: " + Plugin.Path(l.transform) + " temporal AA -> SMAA");
                }
            }
            foreach (PostProcessVolume v in UnityEngine.Object.FindObjectsOfType<PostProcessVolume>())
            {
                PostProcessProfile p = v.sharedProfile;
                if (p == null) continue;
                string off = "";
                off += Off<DepthOfField>(p, "depth of field");
                off += Off<MotionBlur>(p, "motion blur");
                off += Off<LensDistortion>(p, "lens distortion");
                off += Off<ChromaticAberration>(p, "chromatic aberration");
                off += Off<Grain>(p, "grain");
                if (off != "") Plugin.Log.LogInfo("Effects: volume " + Plugin.Path(v.transform) + " off:" + off);
            }
        }

        private static string Off<T>(PostProcessProfile p, string name) where T : PostProcessEffectSettings
        {
            T s;
            if (!p.TryGetSettings(out s) || s == null || !s.enabled.value) return "";
            s.enabled.value = false;
            return " " + name;
        }

        private static void Vhs(MonoBehaviour b, string mode)
        {
            bool full = string.Equals(mode, "Full", StringComparison.OrdinalIgnoreCase);
            bool off = string.Equals(mode, "Off", StringComparison.OrdinalIgnoreCase);
            if (full) return;
            if (off)
            {
                if (b.enabled) { b.enabled = false; Note(b, "off"); }
                return;
            }
            // Light
            Type t = b.GetType();
            int changed = 0;
            foreach (string f in vhsOff)
            {
                FieldInfo fi = t.GetField(f, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (fi == null || fi.FieldType != typeof(bool)) continue;
                if ((bool)fi.GetValue(b)) { fi.SetValue(b, false); changed++; }
            }
            if (changed > 0) Note(b, "light (" + changed + " smearing parts off)");
        }

        private static void Note(MonoBehaviour b, string what)
        {
            if (logged.Add(b.GetInstanceID() * 31 + what.Length)) Plugin.Log.LogInfo("Effects: " + Plugin.Path(b.transform) + " VHS " + what);
        }
    }
}
