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
        private sealed class TerrainOriginal { public Terrain Terrain; public bool Instanced; public float PixelError; }

        private static readonly List<TerrainOriginal> terrains = new List<TerrainOriginal>();
        private static float shadowOrg = -1f, lodOrg, shadowSet, lodSet;
        private static int cascadesOrg, cascadesSet;
        private static float nextScan;
        private static string mode;
        private static bool scope;

        // ---------------------------------------------------------------- automatic resolution
        // Tall grass and trees up close are pure pixel work: draw fewer pixels there, all of them again where there is time.

        private static readonly float[] steps = { 1f, 0.9f, 0.8f, 0.7f };
        private static int step;
        private static float sum, windowStart, changed;
        private static int count;
        public static float Scale { get { return steps[step]; } }

        // gpu: what the last frame cost the graphics card, budget: time between two pictures of the headset (ms)
        public static void Frame(float gpu, float budget)
        {
            float now = Time.unscaledTime;
            if (!Plugin.CfgAutoResolution.Value) { if (step != 0) Go(0, 0f, budget); return; }
            if (now - changed < 1f || Time.timeSinceLevelLoad < 2f) { sum = 0f; count = 0; windowStart = now; return; }   // loading / new textures
            sum += gpu; count++;
            if (now - windowStart < 1f || count < 10) return;
            float avg = sum / count;
            sum = 0f; count = 0; windowStart = now;
            if (avg > 0.8f * budget)
            {
                int s = step;
                while (s < steps.Length - 1) { s++; if (Predict(avg, s) < 0.72f * budget) break; }
                if (s != step) Go(s, avg, budget);
            }
            else if (step > 0 && now - changed > 6f && Predict(avg, step - 1) < 0.7f * budget) Go(step - 1, avg, budget);
        }

        // about a quarter of the cost doesn't depend on the number of pixels
        private static float Predict(float gpu, int s) { float r = steps[s] / steps[step]; return gpu * (0.25f + 0.75f * r * r); }

        private static void Go(int s, float gpu, float budget)
        {
            Plugin.Log.LogInfo("Resolution " + (steps[s] * 100f).ToString("F0") + "% (was " + (steps[step] * 100f).ToString("F0") + "%, GPU " + gpu.ToString("F1") + " of " + budget.ToString("F1") + " ms)");
            step = s;
            changed = Time.unscaledTime;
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
                    o = new TerrainOriginal { Terrain = t, Instanced = t.drawInstanced, PixelError = t.heightmapPixelError };
                    terrains.Add(o);
                    Plugin.Log.LogInfo("Performance " + m + ": terrain " + Plugin.Path(t.transform) + ", shadows " + shadowSet + " m x" + cascadesSet + ", LOD " + lodSet);
                }
                bool inst = on || o.Instanced;
                float err = on ? Mathf.Max(o.PixelError, fast ? 20f : 10f) : o.PixelError;
                if (t.drawInstanced != inst) t.drawInstanced = inst;
                if (t.heightmapPixelError != err) t.heightmapPixelError = err;
            }
            if (mode != null && mode != m) Plugin.Log.LogInfo("Performance " + m + ": shadows " + shadowSet + " m x" + cascadesSet + ", LOD " + lodSet);
            mode = m;
        }
    }
}
#endif
