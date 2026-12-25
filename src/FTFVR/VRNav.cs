// Menus and dialogue answers without pointing: the left stick steps between the buttons on screen, A presses the marked one.
// The marked element gets the EventSystem's "mouse" (VRUI.PointerScreen), so hover effects and clicks are the game's own.
// Touching the ray again (moving it over a button or pulling the trigger on one) hands control back to the pointer.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FTFVR
{
    internal static class VRNav
    {
        public static bool Captures;      // a menu with something to pick is open: left stick and A belong to it
        public static bool HasTarget { get { return Captures && target != null; } }
        public static Vector2 Screen;     // where the marked element is on the pointer camera's screen

        private static GameObject target;
        private static readonly List<GameObject> items = new List<GameObject>();
        private static readonly List<MonoBehaviour> scratch = new List<MonoBehaviour>();
        private static readonly List<RaycastResult> hits = new List<RaycastResult>();
        private static PointerEventData probe;
        private static EventSystem probeOwner;
        private static float nextScan, nextStep;
        private static bool stepped, rayMode;
        private static Vector3 rayDir;
        private static LineRenderer frame;
        private static readonly Vector3[] corners = new Vector3[4];

        public static void Update()
        {
            if (!Plugin.CfgStickMenus.Value || VRUI.PointerCam == null || EventSystem.current == null || !Context()) { Clear(); return; }
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.2f;
                bool had = Captures;
                Collect();
                Captures = AnyVisible();
                if (!Captures) { target = null; }
                else
                {
                    if (!had) { rayMode = false; rayDir = VRAim.Use ? VRAim.Current.direction : Vector3.forward; }
                    if (target != null && (!items.Contains(target) || !Visible(target))) target = null;
                    if (target == null && !rayMode) target = had && SameScreen() ? Nearest(lastPlace) : First();
                    if (preferred != null)
                    {
                        if (Time.unscaledTime > preferredUntil) preferred = null;
                        else
                        {
                            // the item on top at that place of its window (invisible buttons lie over pictures)
                            GameObject top = Visible(preferred) || hits.Count > 0 ? hits[0].gameObject : null;
                            if (top != null && top.transform.IsChildOf(preferred.transform.parent))
                                foreach (GameObject g in items)
                                    if (g != null && top.transform.IsChildOf(g.transform) && g.transform.IsChildOf(preferred.transform.parent)) { target = g; preferred = null; rayMode = false; break; }
                        }
                    }
                    known.Clear();
                    foreach (GameObject g in items) known.Add(g.GetInstanceID());
                }
            }
            if (!Captures) { ShowFrame(false); return; }

            // the hand's ray takes over when it is moved onto something usable
            if (VRUI.Hovering && VRAim.Use && (VRControllers.Down(VRButton.RightTrigger) || Vector3.Angle(rayDir, VRAim.Current.direction) > 4f))
            {
                rayMode = true;
                target = null;
            }

            Vector2 s = VRControllers.Left.Stick;
            bool horizontal = Mathf.Abs(s.x) > Mathf.Abs(s.y);
            float push = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
            if (push < 0.4f) stepped = false;
            else if (push > 0.6f && (!stepped || Time.unscaledTime >= nextStep))
            {
                nextStep = Time.unscaledTime + (stepped ? 0.14f : 0.4f);
                stepped = true;
                Vector2 dir = horizontal ? new Vector2(Mathf.Sign(s.x), 0f) : new Vector2(0f, Mathf.Sign(s.y));
                if (rayMode || target == null)
                {
                    rayMode = false;
                    rayDir = VRAim.Use ? VRAim.Current.direction : Vector3.forward;
                    target = First();
                }
                else if (!Adjust(target, dir)) Step(dir);
            }
            if (target == null && VRControllers.Down(VRButton.A) && !VRUI.Hovering)
            {
                rayMode = false;
                target = First();
            }
            if (target != null) { Screen = ScreenOf(target); lastPlace = Flat(target); }
            ShowFrame(target != null);
        }

        private static void Clear()
        {
            Captures = false;
            target = null;
            stepped = true;    // a stick still held when the menu opens doesn't count
            nextStep = Time.unscaledTime + 0.4f;
            nextScan = 0f;
            ShowFrame(false);
        }

        // is this a moment where the game expects the mouse to be used on the screen?
        private static bool Context()
        {
            bool? c = Episode.MenuContext();
            if (c.HasValue) return c.Value;
            return VRUI.GameCursorFree;
        }

        // A clicks: the marked element, or what the ray points at
        public static bool Click(VRClick what)
        {
            if (!Captures || !(HasTarget || VRUI.Hovering)) return false;
            if (target != null && target.GetComponent<Slider>() != null) return false;
            return what == VRClick.Down ? VRControllers.Down(VRButton.A) : what == VRClick.Up ? VRControllers.Up(VRButton.A) : VRControllers.Get(VRButton.A);
        }

        private static void Collect()
        {
            items.Clear();
            foreach (Canvas c in VRUI.ActiveCanvases())
            {
                scratch.Clear();
                c.GetComponentsInChildren(false, scratch);
                foreach (MonoBehaviour m in scratch)
                {
                    if (m == null || !m.isActiveAndEnabled || m is Scrollbar || m is ScrollRect) continue;
                    Selectable sel = m as Selectable;
                    if (sel != null ? !sel.IsInteractable() : !(m is IPointerClickHandler)) continue;
                    if (!items.Contains(m.gameObject)) items.Add(m.gameObject);
                }
            }
        }

        private static bool AnyVisible()
        {
            foreach (GameObject g in items) if (Visible(g)) return true;
            return false;
        }

        // the point that gets clicked: a slider's handle, otherwise the middle of the part that is on the screen
        // (some texts have a box that reaches far past the edge)
        private static Vector3 Point(GameObject g)
        {
            Slider sl = g.GetComponent<Slider>();
            RectTransform rt = sl != null && sl.handleRect != null ? sl.handleRect : g.transform as RectTransform;
            return rt != null ? rt.TransformPoint(OnScreen(rt).center) : g.transform.position;
        }

        // the element's rectangle (own space) cut to its canvas
        private static Rect OnScreen(RectTransform rt)
        {
            Rect r = rt.rect;
            Canvas c = rt.GetComponentInParent<Canvas>();
            if (c == null) return r;
            RectTransform root = (RectTransform)c.rootCanvas.transform;
            if (root == rt) return r;
            Rect o = root.rect;
            Vector3 a = rt.InverseTransformPoint(root.TransformPoint(new Vector3(o.xMin, o.yMin))), b = rt.InverseTransformPoint(root.TransformPoint(new Vector3(o.xMax, o.yMax)));
            float x0 = Mathf.Max(r.xMin, Mathf.Min(a.x, b.x)), x1 = Mathf.Min(r.xMax, Mathf.Max(a.x, b.x));
            float y0 = Mathf.Max(r.yMin, Mathf.Min(a.y, b.y)), y1 = Mathf.Min(r.yMax, Mathf.Max(a.y, b.y));
            return x1 > x0 && y1 > y0 ? Rect.MinMaxRect(x0, y0, x1, y1) : r;
        }

        private static Vector2 ScreenOf(GameObject g)
        {
            Vector3 p = VRUI.PointerCam.WorldToScreenPoint(Point(g));
            return p.z > 0f ? new Vector2(p.x, p.y) : new Vector2(-1000f, -1000f);
        }

        // not covered by another window, not faded out, not scrolled away
        private static bool Visible(GameObject g)
        {
            if (g == null || !g.activeInHierarchy) return false;
            Vector2 sp = ScreenOf(g);
            if (sp.x < 0f || sp.y < 0f) return false;
            EventSystem es = EventSystem.current;
            if (probe == null || probeOwner != es) { probe = new PointerEventData(es); probeOwner = es; }
            probe.Reset();
            probe.position = sp;
            hits.Clear();
            es.RaycastAll(probe, hits);
            if (hits.Count == 0 || hits[0].gameObject == null) return false;
            Transform top = hits[0].gameObject.transform;
            if (!top.IsChildOf(g.transform)) return false;
            foreach (CanvasGroup cg in g.GetComponentsInParent<CanvasGroup>()) if (cg.alpha < 0.05f) return false;
            return true;
        }

        // position on the HUD plane: x to the right, y up (metres)
        private static Vector2 Flat(GameObject g)
        {
            Vector3 l = VRUI.HudAnchor.InverseTransformPoint(Point(g));
            return new Vector2(l.x, l.y);
        }

        // a list closed or a window changed on the same screen (some items are still there): stay near the last place.
        // Otherwise (next dialogue answers, another menu) start from the top.
        private static readonly HashSet<int> known = new HashSet<int>();
        private static Vector2 lastPlace;
        private static bool SameScreen()
        {
            foreach (GameObject g in items) if (g != null && known.Contains(g.GetInstanceID()) && Visible(g)) return true;
            return false;
        }

        private static GameObject Nearest(Vector2 to)
        {
            GameObject best = null;
            float bestD = float.MaxValue;
            foreach (GameObject g in items)
            {
                if (g == null || VRKeyboard.IsKey(g)) continue;
                float d = (Flat(g) - to).sqrMagnitude;
                if (d < bestD && Visible(g)) { best = g; bestD = d; }
            }
            return best;
        }

        private static GameObject preferred;   // to be marked as soon as it shows up
        private static float preferredUntil;
        public static void Prefer(GameObject g) { preferred = g; preferredUntil = Time.unscaledTime + 2f; }

        private static GameObject First()
        {
            GameObject best = null;
            float bestScore = float.MaxValue;
            foreach (GameObject g in items)
            {
                if (g == null || VRKeyboard.IsKey(g)) continue;
                Vector2 p = Flat(g);
                float score = -p.y * 10f + p.x + (g.GetComponent<Selectable>() is Dropdown || g.GetComponent("TMP_Dropdown") != null ? 1000f : 0f);   // not the language list
                if (score < bestScore && Visible(g)) { best = g; bestScore = score; }
            }
            return best;
        }

        private static readonly List<KeyValuePair<float, GameObject>> ranked = new List<KeyValuePair<float, GameObject>>();

        private static void Step(Vector2 dir)
        {
            Vector2 from = Flat(target);
            ranked.Clear();
            foreach (GameObject g in items)
            {
                if (g == null || g == target) continue;
                Vector2 d = Flat(g) - from;
                float along = Vector2.Dot(d, dir), side = Mathf.Abs(d.x * dir.y - d.y * dir.x);
                if (along < 0.004f) continue;
                if (dir.x != 0f && side > along * 1.5f) continue;     // left / right stays in the row
                ranked.Add(new KeyValuePair<float, GameObject>(along + side * 2f, g));
            }
            if (ranked.Count == 0 && dir.y != 0f)
            {
                // past the end of a list: go round to the other end
                foreach (GameObject g in items)
                {
                    if (g == null || g == target || VRKeyboard.IsKey(g)) continue;
                    Vector2 d = Flat(g) - from;
                    if (d.y * dir.y < 0f) ranked.Add(new KeyValuePair<float, GameObject>(d.y * dir.y * 4f + Mathf.Abs(d.x), g));
                }
            }
            ranked.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < ranked.Count && i < 25; i++)
                if (Visible(ranked[i].Value) || ScrollTo(ranked[i].Value))
                {
                    target = ranked[i].Value;
                    nextScan = Time.unscaledTime + 0.2f;
                    return;
                }
        }

        // the next item is in the same list as the marked one, but scrolled out of sight: bring it in
        private static bool ScrollTo(GameObject g)
        {
            ScrollRect sr = g.GetComponentInParent<ScrollRect>();
            if (sr == null || !sr.vertical || sr.content == null || target == null || target.GetComponentInParent<ScrollRect>() != sr) return false;
            RectTransform view = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
            float span = sr.content.rect.height - view.rect.height;
            if (span <= 1f) return false;
            RectTransform rt = g.transform as RectTransform;
            if (rt == null) return false;
            Vector3 a = view.InverseTransformPoint(rt.TransformPoint(new Vector3(0f, rt.rect.yMin))), b = view.InverseTransformPoint(rt.TransformPoint(new Vector3(0f, rt.rect.yMax)));
            const float margin = 10f;
            float move = a.y < view.rect.yMin + margin ? view.rect.yMin + margin - a.y : b.y > view.rect.yMax - margin ? view.rect.yMax - margin - b.y : 0f;
            if (move == 0f) return false;       // in the window already: something else covers it
            float was = sr.verticalNormalizedPosition;
            sr.velocity = Vector2.zero;
            sr.verticalNormalizedPosition = Mathf.Clamp01(was - move / span);
            return true;
        }

        // left / right on a slider moves it
        private static bool Adjust(GameObject g, Vector2 dir)
        {
            Slider s = g.GetComponent<Slider>();
            if (s == null) return false;
            bool vertical = s.direction == Slider.Direction.BottomToTop || s.direction == Slider.Direction.TopToBottom;
            float d = vertical ? dir.y : dir.x;
            if (d == 0f) return false;
            if (s.direction == Slider.Direction.RightToLeft || s.direction == Slider.Direction.TopToBottom) d = -d;
            s.value += d * (s.wholeNumbers ? 1f : (s.maxValue - s.minValue) * 0.05f);
            return true;
        }

        private static void ShowFrame(bool on)
        {
            if (frame == null)
            {
                if (!on) return;
                GameObject go = new GameObject("FTFVR_MenuFrame");
                Object.DontDestroyOnLoad(go);
                go.layer = VRUI.UILayer;
                frame = go.AddComponent<LineRenderer>();
                frame.useWorldSpace = true;
                frame.loop = true;
                frame.positionCount = 4;
                frame.widthMultiplier = 0.003f;
                frame.numCornerVertices = 2;
                frame.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                frame.material = new Material(Shader.Find("Sprites/Default"));
                frame.startColor = frame.endColor = new Color(1f, 0.85f, 0.3f, 0.95f);
                frame.sortingOrder = 32000;
            }
            if (frame.enabled != on) frame.enabled = on;
            if (!on || target == null) return;
            RectTransform rt = target.transform as RectTransform;
            if (rt == null) { frame.enabled = false; return; }
            Rect box = OnScreen(rt);
            corners[0] = rt.TransformPoint(new Vector3(box.xMin, box.yMin));
            corners[1] = rt.TransformPoint(new Vector3(box.xMin, box.yMax));
            corners[2] = rt.TransformPoint(new Vector3(box.xMax, box.yMax));
            corners[3] = rt.TransformPoint(new Vector3(box.xMax, box.yMin));
            Vector3 mid = (corners[0] + corners[2]) * 0.5f;
            for (int i = 0; i < 4; i++) corners[i] += (corners[i] - mid).normalized * 0.006f - VRUI.HudAnchor.forward * 0.002f;
            frame.SetPositions(corners);
        }

        private static string Filters(GameObject g)
        {
            string r = "";
            for (Transform t = g.transform; t != null; t = t.parent)
                foreach (Component c in t.GetComponents<Component>())
                {
                    ICanvasRaycastFilter f = c as ICanvasRaycastFilter;
                    if (f != null) r += "[" + t.name + " " + c.GetType().Name + " " + f.IsRaycastLocationValid(ScreenOf(g), VRUI.PointerCam) + "]";
                    CanvasGroup cg = c as CanvasGroup;
                    if (cg != null) r += "[" + t.name + " group blocks " + cg.blocksRaycasts + " interactable " + cg.interactable + " alpha " + cg.alpha + "]";
                }
            return r;
        }

        // for the log: every item, where it is and what covers it
        public static string Dump()
        {
            string r = Describe() + "\n";
            foreach (GameObject g in items)
            {
                if (g == null) continue;
                bool v = Visible(g);
                r += (v ? "  + " : "  - ") + Plugin.Path(g.transform) + " at " + ScreenOf(g) + (v || hits.Count == 0 || hits[0].gameObject == null ? "" : " under " + Plugin.Path(hits[0].gameObject.transform));
                Graphic gr = g.GetComponent<Graphic>();
                RectTransform rt = g.transform as RectTransform;
#if XRSDK
                if (!v && gr != null && rt != null)
                    r += " raycast " + gr.raycastTarget + " depth " + gr.depth + " cull " + gr.canvasRenderer.cull + " rect " + rt.rect + " scale " + rt.lossyScale.ToString("F4") + " padding " + gr.raycastPadding
                        + " inside " + RectTransformUtility.RectangleContainsScreenPoint(rt, ScreenOf(g), VRUI.PointerCam) + " alpha " + gr.canvasRenderer.GetInheritedAlpha()
                        + " direct " + gr.Raycast(ScreenOf(g), VRUI.PointerCam) + " registered " + GraphicRegistry.GetRaycastableGraphicsForCanvas(gr.canvas).Contains(gr) + " canvas " + gr.canvas.name
                        + " z " + VRUI.PointerCam.WorldToScreenPoint(rt.position) + " far " + VRUI.PointerCam.farClipPlane + " " + Filters(g);
#endif
                r += "\n";
            }
            return r;
        }

        public static string Describe() { return "menu items " + items.Count + (target != null ? ", marked " + Plugin.Path(target.transform) : "") + (Captures ? "" : " (closed)"); }
    }

    internal enum VRClick { Down, Up, Held }
}
