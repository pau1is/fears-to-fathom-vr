// Screen-space UI in VR.
//  * Every screen-space root canvas is switched to world space and kept on a "HUD" plane in front of the eyes.
//  * A second stereo camera (same tracking as the game camera) draws only the UI layer on top, so walls never hide it.
//  * The game fades with full-screen black Images ("blackPanel"): their opacity drives a full-view fade in front of the eyes.
//  * UI buttons / scroll bars are used with the right controller (pointer camera on the hand + EventSystem input override).
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;

namespace FTFVR
{
    internal static class VRUI
    {
        public const int UILayer = 5;
        private static Camera uiCam, pointerCam;
        private static Transform hudAnchor;
        private static Renderer fade;
        private static Material fadeMat;
        private static Camera ownerCam;

        private class Converted
        {
            public Canvas Canvas;
            public RectTransform Rect;
            public Vector2 Size;
            public int Order;
        }
        private static int convertedCount;
        private static readonly List<Converted> canvases = new List<Converted>();
        private static readonly HashSet<int> seen = new HashSet<int>();
        private static readonly List<Image> fadeImages = new List<Image>();
        private static readonly List<Transform> hidden = new List<Transform>();
        private static float nextScan;
        private static bool hudPlaced, hudMoving;
        private static Vector3 hudPos;
        private static Quaternion hudRot;
        private static readonly HashSet<int> camsFixed = new HashSet<int>();
        private static string[] hideNames = new string[0];
        private static string hideRaw;

        public static void Init()
        {
            Application.onBeforeRender += OnBeforeRender;
        }

        public static void Update()
        {
            Camera cam = VRRig.Cam;
            if (cam == null) return;
            if (ownerCam != cam || uiCam == null || hudAnchor == null || pointerCam == null) Setup(cam);
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                Scan();
                if (textResApplied != Plugin.CfgTextResolution.Value)
                {
                    textResApplied = Plugin.CfgTextResolution.Value;
                    foreach (Converted cv in canvases) if (cv.Canvas != null) SetTextResolution(cv.Canvas, cv.Size);
                }
            }
            SetupEvents();
            UpdatePointer();
            // the game window usually isn't focused while you're in the headset: don't let the EventSystem ignore the controller
            if (eventSystem != null && fHasFocus != null) fHasFocus.SetValue(eventSystem, true);
        }

        // The EventSystem "mouse": a (non-rendering) camera at the head, the mouse = where the right hand's ray hits a HUD canvas
        // on that camera's screen. Moving the hand moves the mouse, so clicks, drags and scrolls all work.
        internal static bool Hovering;
        internal static float HoverDistance = -1f;   // along the right hand's ray, only over something usable
        private static readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private static PointerEventData probe;
        private static EventSystem probeOwner;
        private static bool captured;            // trigger went down over a usable element: follow the ray until release
        private static Plane capturePlane;
        internal static Vector2 PointerScreen = new Vector2(-1000f, -1000f);
        internal static Vector2 LastPointer;     // last valid pointer position (Input.mousePosition for the game)
        // did the game itself free the cursor (= it expects mouse clicks)?
        internal static bool GameCursorFree { get { return (unlockedCursor ? savedLock : Cursor.lockState) != CursorLockMode.Locked; } }
        private static bool unlockedCursor;
        private static CursorLockMode savedLock;
        private static bool savedVisible;

        private static void UpdatePointer()
        {
            Vector3 hp; Quaternion hr;
            Hovering = false;
            HoverDistance = -1f;
            if (pointerCam != null && VRRig.HeadPose(out hp, out hr))
            {
                pointerCam.transform.SetPositionAndRotation(hp, hr);
                if (VRAim.Use && captured)
                {
                    // dragging: keep following the ray on the panel's plane, even off the element / panel
                    Ray ray = VRAim.Current;
                    float d;
                    if (VRControllers.Get(VRButton.RightTrigger) && capturePlane.Raycast(ray, out d) && d > 0f)
                    {
                        Vector3 sp = pointerCam.WorldToScreenPoint(ray.GetPoint(d));
                        if (sp.z > 0f) PointerScreen = new Vector2(sp.x, sp.y);
                        Hovering = true;
                        HoverDistance = d;
                    }
                    else captured = false;
                }
                if (VRAim.Use && !captured)
                {
                    Ray ray = VRAim.Current;
                    float d = RayHit(ray);
                    if (d > 0f)
                    {
                        Vector3 sp = pointerCam.WorldToScreenPoint(ray.GetPoint(d));
                        if (sp.z > 0f)
                        {
                            PointerScreen = new Vector2(sp.x, sp.y);
                            // the HUD planes (subtitles, intro...) are mostly empty: only count it when there is a
                            // button / list / slider under the pointer
                            if (OverUsable(PointerScreen))
                            {
                                Hovering = true;
                                HoverDistance = d;
                                if (VRControllers.Down(VRButton.RightTrigger))
                                {
                                    captured = true;
                                    capturePlane = new Plane(hudAnchor.forward, ray.GetPoint(d));
                                }
                            }
                        }
                    }
                }
            }
            VRNav.Update();
            bool marked = VRNav.HasTarget;      // an element picked with the left stick
            if (marked) PointerScreen = VRNav.Screen;
            else if (!Hovering) PointerScreen = new Vector2(-1000f, -1000f);
            if (PointerScreen.x > -999f) LastPointer = PointerScreen;
            // a locked cursor makes Unity's UI ignore the pointer: unlock it while the hand points at a menu
            if ((Hovering || marked) && Cursor.lockState != CursorLockMode.None)
            {
                if (!unlockedCursor) { savedLock = Cursor.lockState; savedVisible = Cursor.visible; unlockedCursor = true; }
                Cursor.lockState = CursorLockMode.None;
            }
            else if (!Hovering && !marked && unlockedCursor)
            {
                unlockedCursor = false;
                Cursor.lockState = savedLock;
                Cursor.visible = savedVisible;
            }
        }

        private static bool OverUsable(Vector2 screen)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            if (probe == null || probeOwner != es) { probe = new PointerEventData(es); probeOwner = es; }
            probe.Reset();
            probe.position = screen;
            uiHits.Clear();
            es.RaycastAll(probe, uiHits);
            foreach (RaycastResult r in uiHits)
            {
                GameObject g = r.gameObject;
                if (g == null) continue;
                if (ExecuteEvents.GetEventHandler<IPointerClickHandler>(g) != null || ExecuteEvents.GetEventHandler<IPointerDownHandler>(g) != null
                    || ExecuteEvents.GetEventHandler<IScrollHandler>(g) != null || ExecuteEvents.GetEventHandler<IDragHandler>(g) != null)
                    return true;
            }
            return false;
        }

        private static readonly FieldInfo fHasFocus = typeof(EventSystem).GetField("m_HasFocus", BindingFlags.Instance | BindingFlags.NonPublic);

        public static void LateUpdate()
        {
            if (uiCam == null) return;
            if (Track.Sim && VRRig.Cam != null) VRRig.Cam.fieldOfView = uiCam.fieldOfView = 70f;   // a headset gives both its own lens, whatever the game asks for
            FollowHead();
            PlaceCanvases();
#if EP3 || EP4
            VRKeyboard.Update();
            VRKeyboard.Place();
#endif
            float a = 0f;
            Color tint = Color.black;
#if !EP4
            opaque.Clear();
#endif
            for (int i = fadeImages.Count - 1; i >= 0; i--)
            {
                Image im = fadeImages[i];
                if (im == null) { fadeImages.RemoveAt(i); continue; }
#if !EP4
                if (im.transform.childCount == 0) im.transform.localScale = Vector3.zero;   // the whole view fades: no dark rectangle on the HUD as well
#endif
                if (!im.isActiveAndEnabled) continue;
                float al = im.color.a * im.canvasRenderer.GetAlpha();
                CanvasGroup g = im.GetComponentInParent<CanvasGroup>();
#if EP4
                if (g != null) al *= g.alpha;
#else
                if (g != null && !covers.Contains(g)) al *= g.alpha;
#endif
                if (al > a) { a = al; tint = im.color; }
#if !EP4
                if (al > 0.98f) opaque.Add(im);
#endif
            }
#if !EP4
            CoverByFades();
#endif
            if (fade != null)
            {
                fade.enabled = a > 0.003f;
                fadeMat.color = new Color(tint.r, tint.g, tint.b, a);
            }
            VRRig.CaptureGameDot();   // read the game's crosshair state before hiding it
            for (int i = hidden.Count - 1; i >= 0; i--)
            {
                if (hidden[i] == null) { hidden.RemoveAt(i); continue; }
                hidden[i].localScale = Vector3.zero;
#if !EP4   // Ep4 scripts read dot.enabled to tell "use" from "spray"
                foreach (Graphic g in hidden[i].GetComponents<Graphic>()) g.enabled = false;
#endif
            }
        }

        private static void OnBeforeRender()
        {
            try
            {
                if (!VRMod.Active || uiCam == null) return;
#if EP4
                if (VRScope.Photo) FollowHead();
#endif
                PlaceCanvases();
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------- cameras

        private static void Setup(Camera cam)
        {
            ownerCam = cam;
            if (uiCam == null)
            {
                GameObject g = new GameObject("FTFVR_UICamera");
                UnityEngine.Object.DontDestroyOnLoad(g);
                uiCam = g.AddComponent<Camera>();
                uiCam.clearFlags = CameraClearFlags.Depth;
                uiCam.cullingMask = 1 << UILayer;
                uiCam.nearClipPlane = 0.01f;
                uiCam.farClipPlane = 10f;
                uiCam.stereoTargetEye = StereoTargetEyeMask.Both;
                uiCam.useOcclusionCulling = false;
                uiCam.allowHDR = false;
                uiCam.allowMSAA = false;


                GameObject f = GameObject.CreatePrimitive(PrimitiveType.Quad);
                f.name = "Fade";
                UnityEngine.Object.Destroy(f.GetComponent<Collider>());
                f.layer = UILayer;
                f.transform.SetParent(g.transform, false);
                f.transform.localPosition = new Vector3(0f, 0f, 0.05f);
                f.transform.localScale = new Vector3(1f, 1f, 1f);
                fade = f.GetComponent<Renderer>();
                fade.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fade.receiveShadows = false;
                fadeMat = new Material(Shader.Find("Hidden/Internal-Colored"));
                fadeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                fadeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                fadeMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                fadeMat.SetInt("_ZWrite", 0);
                fadeMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                fadeMat.renderQueue = 5000;
                fadeMat.color = new Color(0, 0, 0, 0);
                fade.material = fadeMat;
                fade.enabled = false;

                GameObject p = new GameObject("FTFVR_PointerCamera");
                UnityEngine.Object.DontDestroyOnLoad(p);
                pointerCam = p.AddComponent<Camera>();
                pointerCam.enabled = false;
                pointerCam.stereoTargetEye = StereoTargetEyeMask.None;
                pointerCam.fieldOfView = 120f;
                pointerCam.nearClipPlane = 0.01f;
                pointerCam.farClipPlane = 20f;
                pointerCam.cullingMask = 0;
            }
            if (hudAnchor == null) hudAnchor = new GameObject("FTFVR_HUD").transform;
            if (pointerCam == null)
            {
                pointerCam = new GameObject("FTFVR_PointerCamera").AddComponent<Camera>();
                pointerCam.enabled = false;
                pointerCam.stereoTargetEye = StereoTargetEyeMask.None;
                pointerCam.fieldOfView = 120f;
                pointerCam.nearClipPlane = 0.01f;
                pointerCam.farClipPlane = 20f;
                pointerCam.cullingMask = 0;
                UnityEngine.Object.DontDestroyOnLoad(pointerCam.gameObject);
                foreach (Converted cv in canvases) if (cv.Canvas != null) cv.Canvas.worldCamera = pointerCam;
            }
            // sibling of the game camera = gets exactly the same head tracking
            uiCam.transform.SetParent(cam.transform.parent, false);
            hudAnchor.SetParent(cam.transform.parent, false);
            hudPlaced = false;
            uiCam.depth = cam.depth + 1;
            XRDevice.DisableAutoXRCameraTracking(uiCam, true);
            cam.cullingMask &= ~(1 << UILayer);
            Plugin.Log.LogInfo("UI camera attached next to " + Plugin.Path(cam.transform));
        }

        // ---------------------------------------------------------------- canvases

        private static void Scan()
        {
#if !EP4
            if (Time.unscaledTime > fadesAgain) FindFades();
#endif
            if (hideRaw != Plugin.CfgHideUI.Value)
            {
                hideRaw = Plugin.CfgHideUI.Value;
                hideNames = Array.ConvertAll(hideRaw.Split(','), s => s.Trim());
                seen.Clear();
            }
            foreach (Canvas c in UnityEngine.Object.FindObjectsOfType<Canvas>())
            {
                if (c == null || !c.isRootCanvas) continue;
                if (seen.Contains(c.GetInstanceID())) continue;
                if (c.renderMode == RenderMode.ScreenSpaceCamera && c.worldCamera != null && c.worldCamera.targetTexture != null)
                {
                    // drawn into a texture (zombie game); its buttons are pressed through the window showing it, so it must not catch clicks itself
                    GraphicRaycaster own = c.GetComponent<GraphicRaycaster>();
                    if (own != null && own.enabled) { own.enabled = false; Plugin.Log.LogInfo("UI: " + Plugin.Path(c.transform) + " is drawn into a texture: no clicks"); }
                    continue;
                }
                seen.Add(c.GetInstanceID());
                if (c.renderMode != RenderMode.WorldSpace) Convert(c);
                FindFadesAndHidden(c.transform);
            }
            // UI created later (phone messages...) may come in on another layer: the game camera would draw it with its
            // post effects (noise / flicker) instead of the UI camera
            foreach (Converted cv in canvases)
            {
                if (cv.Canvas == null || !cv.Canvas.isActiveAndEnabled) continue;
                int moved = 0;
#if !EP4
                Hints.Labels(cv.Canvas);
#endif
                foreach (Transform t in cv.Canvas.GetComponentsInChildren<Transform>(true))
                    if (t.gameObject.layer != UILayer) { t.gameObject.layer = UILayer; moved++; }
                if (moved > 0) ReplaceScreenEffects(cv.Canvas.transform);
                if (moved > 0 && Plugin.CfgDumpUI.Value) Plugin.Log.LogInfo("UI: " + moved + " objects of " + cv.Canvas.name + " moved to the UI layer");
                if (Plugin.CfgDumpUI.Value && dumped.Add(cv.Canvas.GetInstanceID())) Dump(cv.Canvas);
            }
            foreach (KeyValuePair<Camera, Camera> kv in new List<KeyValuePair<Camera, Camera>>(covered))
            {
                if (kv.Key != null && kv.Value != null && kv.Value.isActiveAndEnabled) continue;
                if (kv.Key != null) kv.Key.enabled = true;
                covered.Remove(kv.Key);
            }
            float top = float.MinValue;
            foreach (Camera c in Camera.allCameras)
            {
                if (c == uiCam || c == pointerCam || c.targetTexture != null) continue;
                if ((c.cullingMask & (1 << UILayer)) != 0)
                {
                    c.cullingMask &= ~(1 << UILayer);
                    if (camsFixed.Add(c.GetInstanceID()))
                    {
                        string comps = "";
                        foreach (Component k in c.GetComponents<Component>()) if (!(k is Transform)) comps += " " + k.GetType().Name + (k is Behaviour && !((Behaviour)k).enabled ? "(off)" : "");
                        Plugin.Log.LogInfo("UI: camera " + Plugin.Path(c.transform) + " (depth " + c.depth + ", eye " + c.stereoTargetEye + ") no longer draws the UI layer; has" + comps);
                    }
                }
                Camera main = VRRig.Cam;
                if (main != null && c != main && c.transform.parent == main.transform.parent && c.depth <= main.depth
                    && (c.clearFlags == CameraClearFlags.Skybox || c.clearFlags == CameraClearFlags.SolidColor))
                {
                    // a leftover camera next to the real one (photo mode's "SnapShot Camera"): on the screen it is painted over,
                    // in VR it would cover the view
                    c.enabled = false;
                    covered[c] = main;
                    Plugin.Log.LogInfo("Camera " + Plugin.Path(c.transform) + " switched off: painted over by " + main.name);
                    continue;
                }
                if (c.cullingMask == 0 && c != VRRig.Cam)
                {
                    // it only drew the HUD; left on, it would run the tape effect a second time over the whole view
                    c.enabled = false;
                    continue;
                }
                top = Mathf.Max(top, c.depth);
            }
            // the HUD comes last: cameras stacked on the main one run their own screen effects over everything drawn before
            if (uiCam != null && top > float.MinValue && uiCam.depth != top + 1f) uiCam.depth = top + 1f;

        }

        private static void Convert(Canvas c)
        {
            RectTransform rt = c.GetComponent<RectTransform>();
            Vector2 size = ScreenLayoutSize(c.GetComponent<CanvasScaler>());
            // panels parked outside the screen (slide-in menus) must stay invisible: clip to the canvas
            if (c.GetComponent<RectMask2D>() == null) c.gameObject.AddComponent<RectMask2D>();
            ReplaceSoftMasks(c.transform);
            MuteMeters(c.transform);
            ReplaceScreenEffects(c.transform);
            string was = c.renderMode.ToString();
            c.renderMode = RenderMode.WorldSpace;
            c.worldCamera = pointerCam;
            // on a screen overlay this setting has no effect; in the world, scenery nearer than the HUD would swallow the clicks
            GraphicRaycaster caster = c.GetComponent<GraphicRaycaster>();
            if (caster != null)
            {
                if (caster.blockingObjects != GraphicRaycaster.BlockingObjects.None) Plugin.Log.LogInfo("UI: " + Plugin.Path(c.transform) + ": scenery no longer blocks clicks (was " + caster.blockingObjects + ")");
                caster.blockingObjects = GraphicRaycaster.BlockingObjects.None;
            }
            rt.sizeDelta = size;
            rt.pivot = new Vector2(0.5f, 0.5f);
            SetLayer(c.transform, UILayer);
            // canvases on the same plane with the same sorting order are drawn in a random order each frame (flicker):
            // make the order unique (game order first, then conversion order)
            int order = c.sortingOrder * 64 + (convertedCount++ % 64);
            c.sortingOrder = order;
            canvases.Add(new Converted { Canvas = c, Rect = rt, Size = size, Order = order });
            SetTextResolution(c, size);
            Plugin.Log.LogInfo("UI: " + Plugin.Path(c.transform) + " " + was + " -> HUD (" + size.x + "x" + size.y + ", order " + c.sortingOrder + ")");
        }

        // A world-space canvas draws (non-TextMeshPro) text glyphs at 1 pixel per canvas unit: blurry when the HUD is
        // bigger in the headset than the layout size (e.g. 800x450 canvases). Render them at a higher density.
        private static void SetTextResolution(Canvas c, Vector2 size)
        {
            CanvasScaler sc = c.GetComponent<CanvasScaler>();
            if (sc == null) sc = c.gameObject.AddComponent<CanvasScaler>();
            float dpu = Mathf.Clamp(Plugin.CfgTextResolution.Value / Mathf.Max(size.x, 1f), 1f, 6f);
            sc.dynamicPixelsPerUnit = dpu;
            c.scaleFactor = 1f;
        }

        private static float textResApplied;

        // The size the canvas would have on a 1920x1080 screen (what the game was laid out for), like CanvasScaler computes it.
        private static Vector2 ScreenLayoutSize(CanvasScaler sc)
        {
            Vector2 screen = new Vector2(1920f, 1080f);
            if (sc == null) return screen;
            float f = 1f;
            if (sc.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize && sc.referenceResolution.x > 1f && sc.referenceResolution.y > 1f)
            {
                float lw = Mathf.Log(screen.x / sc.referenceResolution.x, 2f), lh = Mathf.Log(screen.y / sc.referenceResolution.y, 2f);
                switch (sc.screenMatchMode)
                {
                    case CanvasScaler.ScreenMatchMode.Expand: f = Mathf.Min(screen.x / sc.referenceResolution.x, screen.y / sc.referenceResolution.y); break;
                    case CanvasScaler.ScreenMatchMode.Shrink: f = Mathf.Max(screen.x / sc.referenceResolution.x, screen.y / sc.referenceResolution.y); break;
                    default: f = Mathf.Pow(2f, Mathf.Lerp(lw, lh, sc.matchWidthOrHeight)); break;
                }
            }
            else if (sc.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize) f = sc.scaleFactor;
            if (f <= 0.0001f) f = 1f;
            return screen / f;
        }

        // A slider whose handle is switched off only shows a value (the microphone level while hiding): it must not be picked like a menu item,
        // or A presses it instead of getting out.
        private static void MuteMeters(Transform root)
        {
            foreach (Slider s in root.GetComponentsInChildren<Slider>(true))
            {
                if (s.handleRect == null || s.handleRect.gameObject.activeSelf) continue;
                foreach (Graphic g in s.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
                Plugin.Log.LogInfo("UI: " + Plugin.Path(s.transform) + " only shows a value: not a menu item");
            }
        }

        // SoftMask (asset used by the phone UI) works in screen space and smears in VR: use a plain rectangular mask instead
        private static void ReplaceSoftMasks(Transform root)
        {
            foreach (SoftMasking.SoftMask m in root.GetComponentsInChildren<SoftMasking.SoftMask>(true))
            {
                m.enabled = false;
                if (m.GetComponent<RectMask2D>() == null && m.GetComponent<Mask>() == null) m.gameObject.AddComponent<RectMask2D>();
                Plugin.Log.LogInfo("UI: SoftMask -> RectMask2D on " + Plugin.Path(m.transform));
            }
        }

        private static readonly HashSet<int> dumped = new HashSet<int>();

        private static void Dump(Canvas c)
        {
            int n = 0;
            Plugin.Log.LogInfo("UI dump of " + Plugin.Path(c.transform) + ":");
            foreach (Transform t in c.GetComponentsInChildren<Transform>(true))
            {
                if (++n > 250) { Plugin.Log.LogInfo("  ..."); break; }
                string comps = "";
                foreach (Component k in t.GetComponents<Component>())
                {
                    if (k == null || k is Transform || k is CanvasRenderer) continue;
                    comps += k.GetType().Name;
                    Graphic g = k as Graphic;
                    if (g != null) comps += "[" + (g.enabled ? "" : "off ") + (g.material != null && g.material.shader != null ? g.material.shader.name : "-") + " a=" + g.color.a.ToString("F2") + "]";
                    Canvas cc = k as Canvas;
                    if (cc != null) comps += "[" + cc.renderMode + " ord " + cc.sortingOrder + (cc.overrideSorting ? " override" : "") + "]";
                    Behaviour b = k as Behaviour;
                    if (b != null && g == null && !b.enabled) comps += "(off)";
                    comps += " ";
                }
                Plugin.Log.LogInfo("  " + (t.gameObject.activeInHierarchy ? "" : "(inactive) ") + Plugin.Path(t) + " L" + t.gameObject.layer + " " + comps);
            }
        }

        // Background blur behind the phone grabs the screen (GrabPass): in VR it shows a flickering smeared copy of the view.
        // Use a plain dark see-through panel instead.
        private static void ReplaceScreenEffects(Transform root)
        {
            foreach (Graphic g in root.GetComponentsInChildren<Graphic>(true))
            {
                Material m = g.material;
                string sh = m != null && m.shader != null ? m.shader.name : "";
                if (sh.IndexOf("Grab", StringComparison.OrdinalIgnoreCase) < 0 && sh.IndexOf("Blur", StringComparison.OrdinalIgnoreCase) < 0) continue;
                g.material = null;
                g.color = new Color(0f, 0f, 0f, Mathf.Clamp01(Plugin.CfgBlurDim.Value));
                Plugin.Log.LogInfo("UI: screen blur (" + sh + ") -> dark panel on " + Plugin.Path(g.transform));
            }
        }

        private static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer);
        }

        private static readonly Dictionary<Camera, Camera> covered = new Dictionary<Camera, Camera>();    // switched off -> by whom

#if !EP4
        // the panels the game's scripts fade with ("blackPanel" fields), whatever the objects are called
        private static float fadesAgain = float.MaxValue;
        public static void FindFades()
        {
            fadesAgain = fadesAgain == float.MaxValue ? Time.unscaledTime + 1f : float.MaxValue;     // once more when the scripts have started
            foreach (MonoBehaviour b in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (b == null || !b.gameObject.scene.IsValid() || Array.IndexOf(GameCode.Assemblies, b.GetType().Assembly) < 0) continue;
                foreach (FieldInfo f in b.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (f.FieldType != typeof(Image) || f.Name.IndexOf("black", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Image im = f.GetValue(b) as Image;
                    if (im == null || fadeImages.Contains(im) || im.color.maxColorComponent > 0.1f || im.name.IndexOf("dialogue", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    Canvas cv = im.GetComponentInParent<Canvas>();
                    foreach (Canvas up in im.GetComponentsInParent<Canvas>(true)) cv = up;
                    if (cv == null) continue;
                    Vector2 all = ((RectTransform)cv.transform).rect.size, size = im.rectTransform.rect.size;
                    Vector3 rel = cv.transform.InverseTransformVector(im.transform.TransformVector(new Vector3(size.x, size.y, 0f)));
                    if (Mathf.Abs(rel.x) < all.x * 0.9f || Mathf.Abs(rel.y) < all.y * 0.9f) continue;     // a panel behind some text, not the whole screen
                    fadeImages.Add(im);
                    Plugin.Log.LogInfo("UI: fade image " + Plugin.Path(im.transform) + " (" + b.GetType().Name + "." + f.Name + ")");
                }
            }
        }
#endif

#if !EP4
        // What the game draws under an opaque black panel (key hints during an intro) must not show on the black view.
        private static readonly List<Image> opaque = new List<Image>();
        private static readonly List<CanvasGroup> covers = new List<CanvasGroup>();     // ours; alpha 0 = covered
        private static int coveredBy;
        private static float coverAgain;
        private static void CoverByFades()
        {
            int key = 0;
            foreach (Image im in opaque) key = key * 31 + im.GetInstanceID();
            if (key == coveredBy && (key == 0 || Time.unscaledTime < coverAgain)) return;
            coveredBy = key;
            coverAgain = Time.unscaledTime + 0.1f;      // objects that appear meanwhile
            covers.RemoveAll(g => g == null);
            foreach (CanvasGroup g in covers) g.alpha = 1f;
            foreach (Image im in opaque)
            {
                Converted own = canvases.Find(c => c.Canvas != null && im.transform.IsChildOf(c.Canvas.transform));
                if (own == null) continue;
                foreach (Converted cv in canvases)
                    if (cv.Canvas != null && cv.Order >> 6 < own.Order >> 6) Cover(cv.Canvas.gameObject);
                // in its own canvas: everything that comes before it
                for (Transform t = im.transform; t != own.Canvas.transform; t = t.parent)
                    for (int i = 0; i < t.GetSiblingIndex(); i++) Cover(t.parent.GetChild(i).gameObject);
            }
        }

        private static void Cover(GameObject o)
        {
            CanvasGroup g = o.GetComponent<CanvasGroup>();
            if (g == null) covers.Add(g = o.AddComponent<CanvasGroup>());
            else if (!covers.Contains(g)) return;       // the game's own
            g.alpha = 0f;
        }
#endif

        private static void FindFadesAndHidden(Transform root)
        {
            foreach (Image im in root.GetComponentsInChildren<Image>(true))
            {
                string n = im.name.ToLowerInvariant();
                RectTransform r = im.rectTransform;
                bool stretched = r.anchorMin == Vector2.zero && r.anchorMax == Vector2.one;
#if EP4
                UIManager ui = GameManager.instance != null ? GameManager.instance.uIManager : null;
                if (ui != null && (im == ui.transitionImage || im == ui.flashImage) && !fadeImages.Contains(im))
                {
                    fadeImages.Add(im);
                    Plugin.Log.LogInfo("UI: fade image " + Plugin.Path(im.transform) + (im == ui.flashImage ? " (flash)" : ""));
                }
#endif
                if (stretched && (n.Contains("black") || n.Contains("fade")) && im.color.r < 0.1f && im.color.g < 0.1f && im.color.b < 0.1f)
                {
                    if (!fadeImages.Contains(im))
                    {
                        fadeImages.Add(im);
                        Plugin.Log.LogInfo("UI: fade image " + Plugin.Path(im.transform));
                    }
                }
            }
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                foreach (string h in hideNames)
                {
                    if (h.Length > 0 && string.Equals(t.name, h, StringComparison.OrdinalIgnoreCase) && !hidden.Contains(t))
                    {
                        hidden.Add(t);
                        Plugin.Log.LogInfo("UI: hiding " + Plugin.Path(t));
                    }
                }
            }
        }

        // The HUD stays where it is (so it can be pointed at) until you look far enough away; then it glides in front of you.
        private static void FollowHead()
        {
#if !EP1
            if (Cinema.On)
            {
                // the credits are part of the picture on the screen
                hudAnchor.localPosition = new Vector3(0f, 0f, Cinema.Distance);
                hudAnchor.localRotation = Quaternion.identity;
                return;
            }
#endif
            Vector3 hp; Quaternion hr;
            if (!VRRig.HeadPose(out hp, out hr)) return;
            Transform space = hudAnchor.parent;
            Vector3 up = space != null ? VRRig.SpaceRot * Vector3.up : Vector3.up;
            float dist = Mathf.Max(0.3f, Plugin.CfgHudDistance.Value);
            Vector3 fwd = hr * Vector3.forward;
            Vector3 targetPos = hp + fwd * dist + up * Plugin.CfgHudHeight.Value;
            Quaternion targetRot = Quaternion.LookRotation(fwd, up);
            if (!hudPlaced)
            {
                hudPlaced = true;
                hudAnchor.position = targetPos;
                hudAnchor.rotation = targetRot;
                return;
            }
#if EP4
            if (VRScope.Photo)
            {
                // the viewfinder overlay belongs on the photo screen, which is fixed to the head
                hudAnchor.SetPositionAndRotation(hp + fwd * dist, hr);
                return;
            }
#endif
            Vector3 toHud = hudAnchor.position - hp;
            float angle = Vector3.Angle(fwd, toHud);
            float off = Mathf.Abs(toHud.magnitude - dist);
            bool aimedAt = Hovering;
            if (!aimedAt && (angle > Plugin.CfgHudFollowAngle.Value || off > 0.35f)) hudMoving = true;
            if (!hudMoving) return;
            float k = 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime);
            hudAnchor.position = Vector3.Lerp(hudAnchor.position, targetPos, k);
            hudAnchor.rotation = Quaternion.Slerp(hudAnchor.rotation, targetRot, k);
            if (Vector3.Distance(hudAnchor.position, targetPos) < 0.01f && Quaternion.Angle(hudAnchor.rotation, targetRot) < 1f) hudMoving = false;
        }

        // Re-place the HUD in front of the view right now (re-centre, scene change).
        public static void ResetHud() { hudPlaced = false; }
        public static void Rescan() { nextScan = 0f; }

        // back to being drawn by the game's own camera
        public static void Release(Canvas c, Camera cam)
        {
            canvases.RemoveAll(x => x.Canvas == c);
            seen.Remove(c.GetInstanceID());
            c.renderMode = RenderMode.ScreenSpaceCamera;
            c.worldCamera = cam;
            CanvasScaler sc = c.GetComponent<CanvasScaler>();
            if (sc != null) { sc.enabled = false; sc.enabled = true; }   // sets the screen's scale again
        }

        // distance along the ray to the nearest visible HUD canvas, or -1
        public static float RayHit(Ray ray)
        {
            float best = -1f;
            foreach (Converted cv in canvases)
            {
                if (cv.Canvas == null || !cv.Canvas.isActiveAndEnabled) continue;
                if (cv.Canvas.GetComponent<GraphicRaycaster>() == null) continue;
                RectTransform rt = cv.Rect;
                Plane pl = new Plane(rt.forward, rt.position);
                float d;
                if (!pl.Raycast(ray, out d) || d <= 0f) continue;
                Vector3 local = rt.InverseTransformPoint(ray.GetPoint(d));
                if (!rt.rect.Contains(new Vector2(local.x, local.y))) continue;
                if (best < 0f || d < best) best = d;
            }
#if EP3 || EP4
            if (VRKeyboard.Open)
            {
                RectTransform rt = (RectTransform)VRKeyboard.Canvas.transform;
                float d;
                if (new Plane(rt.forward, rt.position).Raycast(ray, out d) && d > 0f && (best < 0f || d < best))
                {
                    Vector3 local = rt.InverseTransformPoint(ray.GetPoint(d));
                    if (rt.rect.Contains(new Vector2(local.x, local.y))) best = d;
                }
            }
#endif
            return best;
        }

        private static void PlaceCanvases()
        {
            if (hudAnchor == null) return;
            float width = Mathf.Max(0.1f, Plugin.CfgHudWidth.Value);
#if !EP1
            if (Cinema.On) width = Cinema.Width;
#endif
            for (int i = canvases.Count - 1; i >= 0; i--)
            {
                Converted cv = canvases[i];
                if (cv.Canvas == null) { canvases.RemoveAt(i); continue; }
                if (!cv.Canvas.isActiveAndEnabled) continue;
                RectTransform rt = cv.Rect;
                if (rt.sizeDelta != cv.Size) rt.sizeDelta = cv.Size;
                // later (higher order) canvases slightly closer so they don't z-fight
                if (cv.Canvas.sortingOrder != cv.Order) cv.Canvas.sortingOrder = cv.Order;
                rt.position = hudAnchor.position;
                rt.rotation = hudAnchor.rotation;
                float s = width / cv.Size.x * CanvasScale(cv.Canvas.name);
                Vector3 ps = rt.parent != null ? rt.parent.lossyScale : Vector3.one;
                rt.localScale = new Vector3(s / NonZero(ps.x), s / NonZero(ps.y), s / NonZero(ps.z));
            }
        }

        private static float NonZero(float v) { return Mathf.Abs(v) < 1e-6f ? 1f : v; }

        // extra size for single canvases ("Dialogues Canvas=1.6, Subs=1.3")
        private static string scaleRaw;
        private static readonly Dictionary<string, float> scales = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private static float CanvasScale(string name)
        {
            if (scaleRaw != Plugin.CfgCanvasScale.Value)
            {
                scaleRaw = Plugin.CfgCanvasScale.Value;
                scales.Clear();
                foreach (string part in scaleRaw.Split(','))
                {
                    string[] kv = part.Split('=');
                    float f;
                    if (kv.Length == 2 && float.TryParse(kv[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) && f > 0.05f)
                        scales[kv[0].Trim()] = f;
                }
            }
            float v;
            return scales.TryGetValue(name, out v) ? v : 1f;
        }

        // ---------------------------------------------------------------- UI clicks with the controller

        private static EventSystem eventSystem;

        private static void SetupEvents()
        {
            EventSystem es = EventSystem.current;
            if (es == null || es == eventSystem) return;
            eventSystem = es;
            VRPointerInput inp = es.GetComponent<VRPointerInput>() ?? es.gameObject.AddComponent<VRPointerInput>();
            foreach (BaseInputModule m in es.GetComponents<BaseInputModule>())
            {
                m.inputOverride = inp;
                StandaloneInputModule sm = m as StandaloneInputModule;
                if (sm != null) sm.forceModuleActive = true;
            }
            Plugin.Log.LogInfo("UI: controller pointer on " + es.name);
        }

        public static string Describe()
        {
            string r = VRNav.Describe() + " | HUD " + (hudAnchor != null ? hudAnchor.position.ToString("F2") : "-");
            foreach (Converted cv in canvases)
                if (cv.Canvas != null && cv.Canvas.isActiveAndEnabled)
                    r += " | " + cv.Canvas.name + " " + cv.Canvas.renderMode + " at " + cv.Rect.position.ToString("F2") + " cam " + (cv.Canvas.worldCamera != null ? cv.Canvas.worldCamera.name : "null");
            return r;
        }

        internal static Transform HudAnchor { get { return hudAnchor; } }

        internal static IEnumerable<Canvas> ActiveCanvases()
        {
            foreach (Converted cv in canvases)
                if (cv.Canvas != null && cv.Canvas.isActiveAndEnabled) yield return cv.Canvas;
#if EP3 || EP4
            if (VRKeyboard.Open) yield return VRKeyboard.Canvas;
#endif
        }

        internal static Camera UICam { get { return uiCam; } }

        internal static Camera PointerCam { get { return pointerCam; } }
    }

    // EventSystem input: the "mouse" is the centre of the pointer camera on the right hand, the trigger clicks.
    internal class VRPointerInput : BaseInput
    {
        private bool UseVR { get { return VRMod.Active && VRControllers.Right.Connected && VRUI.PointerCam != null; } }

        // while the left stick marks an element, the trigger must not press it
        private static bool TriggerClicks { get { return VRUI.Hovering || !VRNav.HasTarget; } }

        public override Vector2 mousePosition
        {
            get
            {
                if (!UseVR) return base.mousePosition;
                return VRUI.PointerScreen;
            }
        }

        // A and the stick reach the menus through VRNav only
        public override bool GetButtonDown(string name) { return VRMod.Active ? InputShim.KeyboardButtonDown(name) : base.GetButtonDown(name); }
        public override float GetAxisRaw(string name) { return VRMod.Active ? InputShim.KeyboardAxis(name) : base.GetAxisRaw(name); }

        public override bool GetMouseButtonDown(int button)
        {
            return base.GetMouseButtonDown(button) || (UseVR && button == 0 && ((TriggerClicks && VRControllers.Down(VRButton.RightTrigger)) || VRNav.Click(VRClick.Down)));
        }

        public override bool GetMouseButtonUp(int button)
        {
            return base.GetMouseButtonUp(button) || (UseVR && button == 0 && (VRControllers.Up(VRButton.RightTrigger) || VRNav.Click(VRClick.Up)));
        }

        public override bool GetMouseButton(int button)
        {
            return base.GetMouseButton(button) || (UseVR && button == 0 && ((TriggerClicks && VRControllers.Get(VRButton.RightTrigger)) || VRNav.Click(VRClick.Held)));
        }

        public override Vector2 mouseScrollDelta
        {
            get
            {
                Vector2 d = base.mouseScrollDelta;
                if (UseVR && (VRUI.Hovering || VRNav.HasTarget) && Mathf.Abs(VRControllers.Right.Stick.y) > 0.2f) d.y += VRControllers.Right.Stick.y * Plugin.CfgScrollSpeed.Value * Time.unscaledDeltaTime;
                return d;
            }
        }
    }
}
