// The end credits of Episode 4 are composed for a fixed camera behind the RV. In VR they are shown as in a cinema: that camera's picture on a big
// screen that stands still in the dark, with the credits' text on it. (Drawn straight into the headset the road was glued to the face while
// the text stayed behind, because the scene has two cameras on top of each other and only the upper one followed the head.)
// Episode 3's credits glide along the street with a narrow lens (27 degrees), Episode 2's follow the tow truck (49 degrees): the same.
#if !EP1
using UnityEngine;

namespace FTFVR
{
    internal static class Gfx
    {
        // a layer the game has no name for
        internal static int FreeLayer
        {
            get
            {
                for (int i = 31; i >= 8; i--) if (LayerMask.LayerToName(i) == "") return i;
                return 31;
            }
        }

        internal static Material Mat(int queue)
        {
            Material m = new Material(Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default"));
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);   // never hidden by walls
            m.renderQueue = queue;
            return m;
        }
    }

    internal static class Cinema
    {
        public const float Distance = 3f, Width = 3.6f;

        private static GameObject room;      // holds the headset's camera and the screen, far away from the scenery; gone with the scene
        private static RenderTexture rt;

        public static bool On { get { return room != null; } }

        public static void OnSceneLoaded()
        {
            EndCreditsManager credits = Object.FindObjectOfType<EndCreditsManager>();
#if EP2 || EP3
#if EP2
            Camera from = credits != null ? Camera.main : null;
            const float lens = 49f;
#else
            CreditsCameraHolder film = credits != null ? Object.FindObjectOfType<CreditsCameraHolder>() : null;
            Camera from = film != null ? film.GetComponentInChildren<Camera>() : null;
            const float lens = 27f;
#endif
            if (from == null) return;
            Camera eyes = new GameObject("FTFVR_Eyes").AddComponent<Camera>();
            eyes.nearClipPlane = 0.03f;
            eyes.tag = "MainCamera";
            from.tag = "Untagged";
#else
            Transform film = credits != null && credits.RV != null ? credits.RV.transform.Find("Credits Camera") : null;
            Camera from = film != null ? film.GetComponent<Camera>() : null;
            Transform upper = film != null ? film.Find("Camera") : null;      // drew only the text over it: becomes the headset's camera
            Camera eyes = upper != null ? upper.GetComponent<Camera>() : null;
            if (from == null || eyes == null) return;
            const float lens = 60f;
#endif

            if (rt == null)
            {
                RenderTextureFormat f = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.Default;
                rt = new RenderTexture(1920, 1080, 24, f) { antiAliasing = 4, name = "FTFVR_Cinema" };
            }
            from.stereoTargetEye = StereoTargetEyeMask.None;
            from.targetTexture = rt;
            from.ResetAspect();
            from.ResetProjectionMatrix();
            from.fieldOfView = lens;         // the game's own; a headset camera reports the lens's

            room = new GameObject("FTFVR_Cinema");
            room.transform.position = new Vector3(0f, -1000f, 0f);
            eyes.transform.SetParent(room.transform, false);
            eyes.transform.localPosition = Vector3.zero;
            eyes.transform.localRotation = Quaternion.identity;
            eyes.clearFlags = CameraClearFlags.SolidColor;
            eyes.backgroundColor = Color.black;
            eyes.cullingMask = 1 << Gfx.FreeLayer;
            // the sound is heard from the road, not from here
            AudioListener here = eyes.GetComponent<AudioListener>(), there = from.GetComponent<AudioListener>();
            if (here != null && there != null) { here.enabled = false; there.enabled = true; }

            GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "Screen";
            screen.layer = Gfx.FreeLayer;
            Object.Destroy(screen.GetComponent<Collider>());
            screen.transform.SetParent(room.transform, false);
            screen.transform.localPosition = new Vector3(0f, 0f, Distance);
            screen.transform.localScale = new Vector3(Width, Width * 9f / 16f, 1f);
            Material m = Gfx.Mat(3000);
            m.mainTexture = rt;
            screen.GetComponent<Renderer>().sharedMaterial = m;
            Plugin.Log.LogInfo("Credits: " + Plugin.Path(from.transform) + " on a cinema screen");
        }
    }
}
#endif
