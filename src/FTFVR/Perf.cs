// Episode 4: a big forest is drawn twice (once per eye), which a processor barely manages in 1/72 s; every frame that is a little late
// halves the headset's frame rate. "Balanced" saves where it can't be seen; the numbers are in docs/game-analysis-ep4.md.
#if EP4
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FTFVR
{
    internal static class Perf
    {
        private sealed class TerrainOriginal { public Terrain Terrain; public bool Instanced; public float PixelError, Base; }

        private static readonly List<TerrainOriginal> terrains = new List<TerrainOriginal>();
        private static float shadowOrg = -1f, lodOrg, shadowSet, lodSet;
        private static int cascadesOrg, cascadesSet;
        private static float nextScan;
        private static string mode;
        private static bool scope;

        // ---------------------------------------------------------------- automatic resolution
        // Tall grass and trees up close are pure pixel work: draw fewer pixels there, all of them again where there is time.

        private static readonly float[] steps = { 1.12f, 1f, 1f, 0.9f, 0.8f };
        private static readonly int[] smooth = { 8, 8, 2, 2, 2 };                      // most anti-aliasing samples at this step
        private static readonly float[] pixelCost = { 1.88f, 1.5f, 1f, 0.81f, 0.64f }; // measured: 4x costs half as much again as 2x
        private const int Normal = 2;
        private static int step = Normal;
        private static float sum, windowStart, changed;
        private static int count;
        private static float expect, blocked;   // after a step down: what it should cost now; no steps down before this time
        private static int stepBefore;
        public static float Scale { get { return steps[step]; } }
        public static int Step { get { return step; } }
        public static int MaxMsaa { get { return TestNoMsaa ? 1 : Plugin.CfgAutoResolution.Value ? smooth[step] : 8; } }

        // gpu: what the last frame cost the graphics card, budget: time between two pictures of the headset (ms)
        public static void Frame(float gpu, float budget)
        {
            float now = Time.unscaledTime;
            if (testing) return;
            if (!Plugin.CfgAutoResolution.Value) { if (step != Normal) Go(Normal, 0f, budget); return; }
            if (now - changed < 1f || Time.timeSinceLevelLoad < 2f) { sum = 0f; count = 0; windowStart = now; return; }   // loading / new textures
            sum += gpu; count++;
            if (now - windowStart < 1f || count < 10) return;
            float avg = sum / count;
            sum = 0f; count = 0; windowStart = now;
            if (expect > 0f)
            {
                // The card's time also grows when it waits for the processor. Fewer pixels didn't help then: take them back.
                bool helped = avg < expect;
                expect = 0f;
                if (!helped) { blocked = now + 30f; Plugin.Log.LogInfo("Lower resolution doesn't help here (GPU " + avg.ToString("F1") + " ms): the processor is the limit"); Go(stepBefore, avg, budget); return; }
            }
            if (avg > 0.84f * budget && now > blocked)
            {
                int s = step;
                while (s < steps.Length - 1) { s++; if (Predict(avg, s) < 0.78f * budget) break; }
                if (s != step) { stepBefore = step; float e = avg - 0.35f * (avg - Predict(avg, s)); Go(s, avg, budget); expect = e; }
            }
            else if (step > 0 && avg <= 0.84f * budget && now - changed > 6f && Predict(avg, step - 1) < 0.76f * budget) Go(step - 1, avg, budget);
        }

        // about a quarter of the cost doesn't depend on the number of pixels
        private static float Predict(float gpu, int s) { return gpu * (0.25f + 0.75f * pixelCost[s] / pixelCost[step]); }

        private static void Go(int s, float gpu, float budget)
        {
            Plugin.Log.LogInfo("Resolution " + (steps[s] * 100f).ToString("F0") + "% x" + smooth[s] + " (was " + (steps[step] * 100f).ToString("F0") + "% x" + smooth[step] + ", GPU " + gpu.ToString("F1") + " of " + budget.ToString("F1") + " ms)");
            step = s;
            changed = Time.unscaledTime;
        }

        // ---------------------------------------------------------------- where does the time go? (in the headset, both sticks pressed for 2 s)

        private static readonly string[] tests = { "as it is", "half resolution", "no anti-aliasing", "no shadows", "no landscape", "no trees and grass", "no post-processing", "no VHS", "no interface", "no objects", "as it is" };
        private static bool testing;
        private static int test;
        private static float held, testStart, gpuT, cpuT, realT;
        private static int nT, framesT;
        private static readonly List<Component> hidden = new List<Component>();
        private static ShadowQuality shadowsWere;

        public static void Diagnose(float gpu, float cpu)
        {
            float now = Time.unscaledTime;
            if (!testing)
            {
                bool both = VRControllers.Get(VRButton.LeftStickClick) && VRControllers.Get(VRButton.RightStickClick);
                if (!both) { held = 0f; return; }
                if (held == 0f) held = now;
                if (now - held < 2f) return;
                held = 0f; testing = true; test = -1;
                shadowsWere = QualitySettings.shadows;
                Plugin.Log.LogInfo("DIAG start, scale " + Scale + ", at " + (VRRig.Cam != null ? VRRig.Cam.transform.position + " " + VRRig.Cam.transform.forward : ""));
                Next(now);
                return;
            }
            if (now - testStart < 0.8f) return;       // let it settle
            framesT++; realT += Time.unscaledDeltaTime;
            if (gpu > 0f) { nT++; gpuT += gpu; cpuT += cpu; }
            if (now - testStart < 2.6f) return;
            Plugin.Log.LogInfo("DIAG " + tests[test] + ": fps " + (framesT / realT).ToString("F0") + ", GPU " + (gpuT / Mathf.Max(1, nT)).ToString("F1") + ", CPU " + (cpuT / Mathf.Max(1, nT)).ToString("F1") + " ms");
            Next(now);
        }

        private static void Next(float now)
        {
            Restore();
            test++;
            testStart = now; gpuT = cpuT = realT = 0f; nT = framesT = 0;
            if (test >= tests.Length) { testing = false; Plugin.Log.LogInfo("DIAG end"); return; }
            switch (tests[test])
            {
                case "half resolution": TestScale = 0.5f; break;
                case "no anti-aliasing": TestNoMsaa = true; break;
                case "no shadows": QualitySettings.shadows = ShadowQuality.Disable; break;
                case "no landscape": foreach (Terrain t in Terrain.activeTerrains) Hide(t); break;
                case "no trees and grass": foreach (Terrain t in Terrain.activeTerrains) t.drawTreesAndFoliage = false; break;
                case "no post-processing": Hide(VRRig.Cam != null ? VRRig.Cam.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>() : null); break;
                case "no VHS": Hide(VRRig.Cam != null ? VRRig.Cam.GetComponent<postVHSPro>() : null); break;
                case "no interface": Hide(VRUI.UICam); break;
                case "no objects": foreach (MeshRenderer r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>()) Hide(r); break;
            }
        }

        public static float TestScale = 1f;
        public static bool TestNoMsaa;

        private static void Hide(Component c)
        {
            Behaviour b = c as Behaviour; Renderer r = c as Renderer;
            if (b != null && b.enabled) { b.enabled = false; hidden.Add(c); }
            else if (r != null && r.enabled) { r.enabled = false; hidden.Add(c); }
        }

        private static void Restore()
        {
            foreach (Component c in hidden)
            {
                Behaviour b = c as Behaviour; Renderer r = c as Renderer;
                if (b != null) b.enabled = true; else if (r != null) r.enabled = true;
            }
            hidden.Clear();
            QualitySettings.shadows = shadowsWere;
            foreach (Terrain t in Terrain.activeTerrains) t.drawTreesAndFoliage = true;
            TestScale = 1f; TestNoMsaa = false;
        }

        // ---------------------------------------------------------------- cheaper scene

        public static void Update()
        {
            string m = Plugin.CfgPerformance.Value;
            if (m == mode && scope == VRScope.Active && Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            scope = VRScope.Active;
            bool fast = string.Equals(m, "Fast", StringComparison.OrdinalIgnoreCase), on = fast || !string.Equals(m, "Original", StringComparison.OrdinalIgnoreCase);

            // the options menu can change the quality level: whatever isn't ours is the game's new value
            if (shadowOrg < 0f || QualitySettings.shadowDistance != shadowSet) shadowOrg = QualitySettings.shadowDistance;
            if (mode == null || QualitySettings.shadowCascades != cascadesSet) cascadesOrg = QualitySettings.shadowCascades;
            if (mode == null || QualitySettings.lodBias != lodSet) lodOrg = QualitySettings.lodBias;
            // far things are looked at through the binoculars: full shadow distance then
            QualitySettings.shadowDistance = shadowSet = !on || scope ? shadowOrg : Mathf.Min(shadowOrg, fast ? 40f : 80f);
            QualitySettings.shadowCascades = cascadesSet = on ? Mathf.Min(cascadesOrg, 2) : cascadesOrg;
            QualitySettings.lodBias = lodSet = on ? Mathf.Min(lodOrg, fast ? 1f : 1.5f) : lodOrg;

            terrains.RemoveAll(t => t.Terrain == null);
            foreach (Terrain t in Terrain.activeTerrains)
            {
                TerrainOriginal o = terrains.Find(x => x.Terrain == t);
                if (o == null)
                {
                    o = new TerrainOriginal { Terrain = t, Instanced = t.drawInstanced, PixelError = t.heightmapPixelError, Base = t.basemapDistance };
                    terrains.Add(o);
                    Plugin.Log.LogInfo("Performance " + m + ": terrain " + Plugin.Path(t.transform) + ", shadows " + shadowSet + " m x" + cascadesSet + ", LOD " + lodSet);
                }
                bool inst = on || o.Instanced;
                float err = on ? Mathf.Max(o.PixelError, fast ? 20f : 10f) : o.PixelError;
                if (t.drawInstanced != inst) t.drawInstanced = inst;
                if (t.heightmapPixelError != err) t.heightmapPixelError = err;
                float full = on ? Mathf.Min(o.Base, fast ? 60f : 100f) : o.Base;   // beyond it 14 texture layers are replaced by one baked picture
                if (t.basemapDistance != full) t.basemapDistance = full;
            }
            if (mode != null && mode != m) Plugin.Log.LogInfo("Performance " + m + ": shadows " + shadowSet + " m x" + cascadesSet + ", LOD " + lodSet);
            mode = m;
        }
    }
}
#endif
