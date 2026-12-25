// Binoculars and the photo camera in VR.
//
// The game zooms by narrowing its camera's field of view. In VR the headset owns that value (Unity ignores changes), so
//  * the game's scripts read and write a virtual field of view per camera instead (InputShim redirects Camera.fieldOfView),
//    which also keeps the story checks working ("looking at the camp with fov < 12");
//  * while the binoculars are up, a second camera at the head renders the zoomed picture with that field of view, and it is
//    shown on a round lens (photo camera: a rectangular screen) fixed in front of the eyes with everything around it black;
//  * right stick up / down replaces the mouse wheel.
#if EP4
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ScratchCardAsset;
using UnityEngine;
using UnityEngine.XR;

namespace FTFVR
{
    internal static class VRScope
    {
        private enum Mode { None, Round, Photo }

        private static readonly Dictionary<int, float> fovs = new Dictionary<int, float>();
        private static Mode mode;
        private static Camera source, cam;
        private static RenderTexture rt;
        private static GameObject lens, surround;
        private static Mesh discMesh, ringMesh, quadMesh, frameMesh;
        private static Material lensMat, blackMat;
        private static int layer = -1;
        private static float shownFov = 40f;
        private static Quaternion steady = Quaternion.identity;
        private static bool steadyValid;

        private static Binoculars bino;
        private static BinocularsSeq6 bino6;
        private static PictureMode[] photos = new PictureMode[0];
        private static float nextFind;

        public static bool Active { get { return mode != Mode.None; } }
        public static bool Photo { get { return mode == Mode.Photo; } }
        public static string Describe() { return "scope " + mode + " fov " + (source != null ? GetFov(source).ToString("F1") : "-") + " shown " + shownFov.ToString("F1"); }

        // ---------------------------------------------------------------- replacements for Camera members in game code

        private static bool Virtual(Camera c) { return VRMod.Active && c != null && c.targetTexture == null && c.stereoTargetEye != StereoTargetEyeMask.None; }

        public static float GetFov(Camera c)
        {
            if (!Virtual(c)) return c.fieldOfView;
            float v;
            return fovs.TryGetValue(c.GetInstanceID(), out v) ? v : 60f;
        }

        public static void SetFov(Camera c, float v)
        {
            if (!Virtual(c)) c.fieldOfView = v;
            else fovs[c.GetInstanceID()] = v;
        }

        public static Vector3 WorldToViewportPoint(Camera c, Vector3 p)
        {
            return Active && c == source && cam != null ? cam.WorldToViewportPoint(p) : c.WorldToViewportPoint(p);
        }

        // ---------------------------------------------------------------- mouse wheel

        private static int tickFrame = -1;
        private static float tickSum;
        private static int tick;

        // -1 / 0 / +1: one notch of the mouse wheel, repeated while the right stick is pushed
        public static int WheelTick()
        {
            if (tickFrame == Time.frameCount) return tick;
            tickFrame = Time.frameCount;
            tick = 0;
            float y = VRControllers.Right.Stick.y;
            if (!Active || Mathf.Abs(y) < 0.3f || Mathf.Abs(VRControllers.Right.Stick.x) > Mathf.Abs(y)) { tickSum = 1f; return 0; }
            // a notch changes the game's zoom by 200 degrees/s * frame time: keep the zoom speed the same at any frame rate
            float perNotch = 200f * Mathf.Max(Time.deltaTime, 0.001f);
            tickSum += Time.deltaTime * Plugin.CfgZoomSpeed.Value * Mathf.Abs(y) / perNotch;
            if (tickSum < 1f) return 0;
            tickSum = Mathf.Min(tickSum - 1f, 1f);
            tick = y > 0f ? 1 : -1;
            return tick;
        }

        // ---------------------------------------------------------------- state

        public static void Update()
        {
            if (Time.unscaledTime >= nextFind)
            {
                nextFind = Time.unscaledTime + 1f;
                if (bino == null) bino = Object.FindObjectOfType<Binoculars>();
                if (bino6 == null) bino6 = Object.FindObjectOfType<BinocularsSeq6>();
                photos = Object.FindObjectsOfType<PictureMode>();
            }
            Mode m = Mode.None;
            Camera src = null;
            if (bino != null && bino.isActiveAndEnabled && bino.binocularsActive && !bino.inTransition) { m = Mode.Round; src = bino.GetComponent<Camera>(); }
            else if (bino6 != null && bino6.isActiveAndEnabled && bino6.binocularsActive && !bino6.inTransition) { m = Mode.Photo; src = bino6.GetComponent<Camera>(); }   // comes with its own mask and dirt as screen UI
            else foreach (PictureMode p in photos)
                if (p != null && p.inPictureMode && p.cameraPicture != null && p.cameraPicture.isActiveAndEnabled) { m = Mode.Photo; src = p.cameraPicture; }
            if (src == null) src = m != Mode.None ? VRRig.Cam : null;
            if (src != VRRig.Cam) m = Mode.None;
            if (m != mode || src != source)
            {
                mode = m;
                source = m != Mode.None ? src : null;
                if (m != Mode.None) Begin(); else End();
                Plugin.Log.LogInfo("Scope: " + mode + (source != null ? " on " + Plugin.Path(source.transform) : ""));
            }
            if (!Active) return;
            shownFov = Mathf.Lerp(shownFov, GetFov(source), 1f - Mathf.Exp(-10f * Time.deltaTime));
            // the game's own flat-screen lens effects would cover the whole view
            foreach (MonoBehaviour b in source.GetComponents<MonoBehaviour>())
                if (b is CameraFilterPack_Blur_BlurHole || b is CameraFilterPack_Distortion_FishEye || b is CameraFilterPack_Blur_Movie) b.enabled = false;
            Clean();
        }

        private static void Begin()
        {
            Build();
            bool photo = mode == Mode.Photo;
            int w = Mathf.Clamp(Plugin.CfgScopeResolution.Value, 256, 4096), h = photo ? w * 9 / 16 : w;
            if (rt == null || rt.width != w || rt.height != h)
            {
                if (rt != null) { cam.targetTexture = null; rt.Release(); Object.Destroy(rt); }
                // no alpha channel: whatever the game's shaders write there would make the picture see-through
                RenderTextureFormat f = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.Default;
                rt = new RenderTexture(w, h, 24, f);
                rt.antiAliasing = 4;
                rt.name = "FTFVR_Scope";
            }
            cam.CopyFrom(source);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.targetTexture = rt;
            cam.rect = new Rect(0f, 0f, 1f, 1f);
            cam.ResetAspect();
            cam.ResetProjectionMatrix();
            cam.ResetWorldToCameraMatrix();
            cam.depth = source.depth - 10f;
            cam.nearClipPlane = 0.25f;        // not the player's own hands and items
            cam.allowMSAA = true;
            cam.cullingMask = source.cullingMask & ~(1 << layer) & ~(1 << VRUI.UILayer);
            source.cullingMask |= 1 << layer;
            shownFov = GetFov(source);
            cam.fieldOfView = shownFov;
            cam.enabled = true;
            lensMat.mainTexture = rt;
            lens.GetComponent<MeshFilter>().sharedMesh = photo ? quadMesh : discMesh;
            surround.GetComponent<MeshFilter>().sharedMesh = photo ? frameMesh : ringMesh;
            lens.SetActive(true);
            surround.SetActive(true);
            steadyValid = false;
            wiping = false;
            Place();
        }

        private static void End()
        {
            if (cam != null) cam.enabled = false;
            if (lens != null) { lens.SetActive(false); surround.SetActive(false); }
        }

        // zoomed picture: from the headset, a little steadied (more when zoomed in); the lens itself is glued to the head
        public static void Place()
        {
            Vector3 hp; Quaternion hr;
            if (!Active || cam == null || !VRRig.HeadPose(out hp, out hr)) return;
            hp = source.transform.position;   // includes "walls stop the head"
            if (placedFrame != Time.frameCount)
            {
                placedFrame = Time.frameCount;
                float hold = Mathf.Clamp01(Plugin.CfgScopeSteady.Value) * Mathf.Lerp(0.16f, 0.03f, Mathf.InverseLerp(5f, 40f, shownFov));
                steady = steadyValid && hold > 0.001f ? Quaternion.Slerp(steady, hr, 1f - Mathf.Exp(-Time.unscaledDeltaTime / hold)) : hr;
                steadyValid = true;
            }
            cam.transform.SetPositionAndRotation(hp, steady);
            cam.fieldOfView = Mathf.Clamp(shownFov, 1f, 120f);
            float dist = LensDistance, half = LensHalf;
            Transform[] parts = { lens.transform, surround.transform };
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].SetPositionAndRotation(hp + hr * Vector3.forward * (dist - i * 0.001f), hr);
                parts[i].localScale = Vector3.one * half;
            }
            PlaceCloth();
        }
        private static int placedFrame = -1;

        // the photo screen has the size and place of the HUD, so the game's viewfinder overlay fits it
        private static float LensDistance { get { return mode == Mode.Photo ? Mathf.Max(0.3f, Plugin.CfgHudDistance.Value) : 0.6f; } }
        private static float LensHalf
        {
            get
            {
                return mode == Mode.Photo ? Plugin.CfgHudWidth.Value * 0.5f
                    : LensDistance * Mathf.Tan(Mathf.Clamp(Plugin.CfgScopeSize.Value, 15f, 100f) * 0.5f * Mathf.Deg2Rad);
            }
        }

        // ---------------------------------------------------------------- wiping the dirty lenses (chapter 6)

        private static bool wiping;
        private static Vector2 lastWipe;

        // Trigger held: the hand's ray wipes the dirt where it crosses the picture (the game does it with the mouse in screen coordinates).
        private static readonly FieldInfo fSound = AccessTools.Field(typeof(BinocularsSeq6), "binoCleaningAS");
        private static readonly FieldInfo fCloth = AccessTools.Field(typeof(BinocularsSeq6), "cleaningCircle");
        private static Vector3 cloth;
        private static float clothMoved;

        private static void Clean()
        {
            bool six = mode == Mode.Photo && bino6 != null && source == bino6.GetComponent<Camera>();
            ScratchCard card = six && bino6.scratchCardManager != null ? bino6.scratchCardManager.Card : null;
            RectTransform face = card != null ? card.SurfaceTransform as RectTransform : null;
            Vector2 uv;
            if (face == null || !card.Initialized || !bino6.cleaningActive || !VRControllers.Get(VRButton.RightTrigger) || !HandOn(face, out uv, out cloth)) { wiping = false; return; }
            Vector2 p = Vector2.Scale(uv, card.ScratchData.TextureSize);
            float size = Mathf.Max(0.2f, Plugin.CfgWipeSize.Value);
            if (wiping && (p - lastWipe).sqrMagnitude > 4f) clothMoved = Time.unscaledTime;
            if (wiping) card.ScratchLine(lastWipe, p, size, size); else card.ScratchHole(p, size);
            wiping = true;
            lastWipe = p;
            AudioSource squeak = fSound != null ? fSound.GetValue(bino6) as AudioSource : null;
            if (squeak != null && !squeak.isPlaying && Time.unscaledTime - clothMoved < 0.2f) squeak.Play();
        }

        // the game puts the cloth at mouse coordinates: move it to the hand's ray
        private static void PlaceCloth()
        {
            if (!wiping || bino6 == null || fCloth == null) return;
            RectTransform c = fCloth.GetValue(bino6) as RectTransform;
            if (c != null) c.position = cloth;
        }

        private static bool HandOn(RectTransform face, out Vector2 uv, out Vector3 at)
        {
            uv = Vector2.zero;
            at = Vector3.zero;
            if (VRRig.AimRight == null) return false;
            Ray r = new Ray(VRRig.AimRight.position, VRRig.AimRight.forward);
            float d;
            if (!new Plane(face.forward, face.position).Raycast(r, out d) || d <= 0f) return false;
            at = r.GetPoint(d);
            Vector3 l = face.InverseTransformPoint(at);
            Rect q = face.rect;
            uv = new Vector2((l.x - q.xMin) / q.width, (l.y - q.yMin) / q.height);
            return uv.x >= 0f && uv.x <= 1f && uv.y >= 0f && uv.y <= 1f;
        }

        // ---------------------------------------------------------------- objects

        // a layer the game has no name for
        internal static int FreeLayer
        {
            get
            {
                for (int i = 31; i >= 8; i--) if (LayerMask.LayerToName(i) == "") return i;
                return 31;
            }
        }

        private static void Build()
        {
            if (cam == null)
            {
                GameObject g = new GameObject("FTFVR_ScopeCamera");
                Object.DontDestroyOnLoad(g);
                cam = g.AddComponent<Camera>();
                cam.enabled = false;
                if (!Track.Sim) XRDevice.DisableAutoXRCameraTracking(cam, true);
            }
            layer = FreeLayer;
            if (lens != null) return;
            discMesh = Disc();
            ringMesh = Ring();
            quadMesh = Quad();
            frameMesh = Frame();
            lensMat = Mat(4900);
            blackMat = Mat(4901);
            blackMat.color = Color.black;
            lens = Part("FTFVR_Lens", lensMat);
            surround = Part("FTFVR_LensSurround", blackMat);
        }

        internal static Material Mat(int queue)
        {
            Material m = new Material(Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default"));
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);   // never hidden by walls
            m.renderQueue = queue;
            return m;
        }

        private static GameObject Part(string name, Material m)
        {
            GameObject g = new GameObject(name);
            Object.DontDestroyOnLoad(g);
            g.layer = layer;
            g.AddComponent<MeshFilter>();
            MeshRenderer r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            g.SetActive(false);
            return g;
        }

        private static Mesh Make(Vector3[] v, Vector2[] uv, int[] t)
        {
            Mesh m = new Mesh();
            m.vertices = v;
            m.uv = uv;
            m.triangles = t;
            Color[] c = new Color[v.Length];
            for (int i = 0; i < c.Length; i++) c[i] = Color.white;
            m.colors = c;
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);
            return m;
        }

        private const int Seg = 96;

        private static Mesh Disc()
        {
            Vector3[] v = new Vector3[Seg + 1];
            Vector2[] uv = new Vector2[Seg + 1];
            int[] t = new int[Seg * 3];
            uv[Seg] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < Seg; i++)
            {
                float a = i * Mathf.PI * 2f / Seg;
                v[i] = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                uv[i] = new Vector2(v[i].x * 0.5f + 0.5f, v[i].y * 0.5f + 0.5f);
                t[i * 3] = Seg; t[i * 3 + 1] = i; t[i * 3 + 2] = (i + 1) % Seg;
            }
            return Make(v, uv, t);
        }

        private static Mesh Ring()
        {
            Vector3[] v = new Vector3[Seg * 2];
            int[] t = new int[Seg * 6];
            for (int i = 0; i < Seg; i++)
            {
                float a = i * Mathf.PI * 2f / Seg;
                v[i * 2] = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * 0.985f;
                v[i * 2 + 1] = v[i * 2] * 30f;
                int j = (i + 1) % Seg;
                t[i * 6] = i * 2; t[i * 6 + 1] = i * 2 + 1; t[i * 6 + 2] = j * 2 + 1;
                t[i * 6 + 3] = i * 2; t[i * 6 + 4] = j * 2 + 1; t[i * 6 + 5] = j * 2;
            }
            return Make(v, new Vector2[v.Length], t);
        }

        private const float H = 9f / 16f;

        private static Mesh Quad()
        {
            return Make(new[] { new Vector3(-1f, -H, 0f), new Vector3(-1f, H, 0f), new Vector3(1f, H, 0f), new Vector3(1f, -H, 0f) },
                new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) }, new[] { 0, 1, 2, 0, 2, 3 });
        }

        private static Mesh Frame()
        {
            const float o = 30f;
            Vector3[] v = { new Vector3(-1f, -H, 0f), new Vector3(-1f, H, 0f), new Vector3(1f, H, 0f), new Vector3(1f, -H, 0f),
                            new Vector3(-o, -o, 0f), new Vector3(-o, o, 0f), new Vector3(o, o, 0f), new Vector3(o, -o, 0f) };
            int[] t = new int[24];
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                t[i * 6] = i; t[i * 6 + 1] = i + 4; t[i * 6 + 2] = j + 4;
                t[i * 6 + 3] = i; t[i * 6 + 4] = j + 4; t[i * 6 + 5] = j;
            }
            return Make(v, new Vector2[8], t);
        }
    }
}
#endif
