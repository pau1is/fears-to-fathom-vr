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
        private static Camera lastCam;

#if !EP4
        // edges of the view out of focus, the whole view swaying (half asleep), coloured outlines: differs per eye and makes sick in a headset
        private static readonly string[] Unpleasant = { "CameraFilterPack_Blur_BlurHole", "CameraFilterPack_Distortion_Dream", "CameraFilterPack_Color_Chromatic_Plus" };
#endif
        // postVHSPro fields switched off in "Light" mode
        private static readonly string[] vhsOff = {
            "g_showCRT", "g_showNoise", "g_showJitter", "g_showFeedback", "g_showExtra",
            "bleedOn", "fisheyeOn", "vignetteOn", "filmgrainOn", "signalNoiseOn", "tapeNoiseOn", "lineNoiseOn",
            "scanLinesOn", "linesFloatOn", "stretchOn", "twitchHOn", "twitchVOn", "jitterHOn", "jitterVOn", "feedbackOn",
        };

        public static void Update()
        {
            string mode = Plugin.CfgVhs.Value;
            Camera cam0 = VRRig.Cam;
            bool noBlur = Plugin.CfgNoBlurEffects.Value;
            Grain(cam0);
            if (cam0 != lastCam) { lastCam = cam0; nextScan = 0f; }   // at once, not a second later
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

#if EP4
            // cameras that are not part of the player: things held up in front of the view and such
            foreach (postVHSPro v in UnityEngine.Object.FindObjectsOfType<postVHSPro>()) Vhs(v, mode);
#endif
            if (!noBlur) return;
#if !EP4
            foreach (MonoBehaviour b in top.GetComponentsInChildren<MonoBehaviour>(true))
                if (b != null && b.enabled && Array.IndexOf(Unpleasant, b.GetType().Name) >= 0)
                {
                    b.enabled = false;
                    Plugin.Log.LogInfo("Effects: " + Plugin.Path(b.transform) + " " + b.GetType().Name + " off");
                }
#endif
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
                if (p == null || v == grainVolume) continue;
                string off = "";
                off += Off<DepthOfField>(p, "depth of field");
                off += Off<MotionBlur>(p, "motion blur");
                off += Off<LensDistortion>(p, "lens distortion");
                off += Off<ChromaticAberration>(p, "chromatic aberration");
                off += Off<Grain>(p, "grain");
                if (off != "") Plugin.Log.LogInfo("Effects: volume " + Plugin.Path(v.transform) + " off:" + off);
            }
        }

        // ---- film grain of our own: a global volume on a layer the camera's post-processing listens to
        private static PostProcessVolume grainVolume;
        private static Grain grain;

        private static void Grain(Camera cam)
        {
            float amount = Mathf.Clamp01(Plugin.CfgGrain.Value);
            if (amount <= 0f || cam == null)
            {
                if (grainVolume != null) grainVolume.enabled = false;
                return;
            }
            PostProcessLayer layer = cam.GetComponent<PostProcessLayer>();
            if (layer == null || layer.volumeLayer.value == 0) return;
            if (grainVolume == null)
            {
                grain = ScriptableObject.CreateInstance<Grain>();
                grain.enabled.Override(true);
                grain.colored.Override(false);
                PostProcessProfile p = ScriptableObject.CreateInstance<PostProcessProfile>();
                p.settings.Add(grain);
                GameObject go = new GameObject("FTFVR_Grain");
                UnityEngine.Object.DontDestroyOnLoad(go);
                grainVolume = go.AddComponent<PostProcessVolume>();
                grainVolume.isGlobal = true;
                grainVolume.priority = 1000f;
                grainVolume.sharedProfile = p;
                Plugin.Log.LogInfo("Effects: film grain " + amount.ToString("F2"));
            }
            int mask = layer.volumeLayer.value;
            if ((mask & (1 << grainVolume.gameObject.layer)) == 0)
                for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) { grainVolume.gameObject.layer = i; grainVolume.enabled = false; break; }
            grainVolume.enabled = true;
            grain.intensity.Override(amount);
            grain.size.Override(Mathf.Clamp(Plugin.CfgGrainSize.Value, 0.3f, 3f));
            grain.lumContrib.Override(0.6f);     // less grain in bright places, like film
        }

        private static string Off<T>(PostProcessProfile p, string name) where T : PostProcessEffectSettings
        {
            T s;
            if (!p.TryGetSettings(out s) || s == null || !s.enabled.value) return "";
            s.enabled.value = false;
            return " " + name;
        }

        private static readonly HashSet<MonoBehaviour> vhsStopped = new HashSet<MonoBehaviour>();

        private static void Vhs(MonoBehaviour b, string mode)
        {
            bool full = string.Equals(mode, "Full", StringComparison.OrdinalIgnoreCase);
            bool off = string.Equals(mode, "Off", StringComparison.OrdinalIgnoreCase);
            if (!off && vhsStopped.Remove(b)) b.enabled = true;   // switched back in the settings
            if (full) return;
            if (off)
            {
                if (b.enabled) { b.enabled = false; vhsStopped.Add(b); Note(b, "off"); }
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
