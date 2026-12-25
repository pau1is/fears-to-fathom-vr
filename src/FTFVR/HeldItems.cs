// Food / water bottle in the hand.
// The game puts a picked-up item at local position 0 under "foodParent", a child of the player camera. In VR that
// parent is moved onto the controller every frame, so whatever the game puts there is held in your hand.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FTFVR
{
    // game offsets differ per item and pivots can be anywhere: an item is held by the middle of its mesh, a hanging one by the middle of its top
    internal static class ItemMesh
    {
        public static Vector3 Centre(Transform item, Transform space, bool top, out Vector3 size)
        {
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            bool any = false;
            foreach (MeshFilter mf in top && item.GetComponent<MeshFilter>() != null ? item.GetComponents<MeshFilter>() : item.GetComponentsInChildren<MeshFilter>())
            {
                Mesh m = mf.sharedMesh;
                if (m == null) continue;
                Bounds b = m.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    c = space.InverseTransformPoint(mf.transform.TransformPoint(c));
                    min = Vector3.Min(min, c);
                    max = Vector3.Max(max, c);
                    any = true;
                }
            }
            size = any ? Vector3.Scale(max - min, space.lossyScale) : Vector3.zero;
            return !any ? space.InverseTransformPoint(item.position) : top ? new Vector3((min.x + max.x) * 0.5f, max.y, (min.z + max.z) * 0.5f) : (min + max) * 0.5f;
        }
    }

#if EP1 || EP2
    internal static class HeldItems
    {
        private static readonly List<Transform> parents = new List<Transform>();
        private static float nextFind;

        public static void Init()
        {
            Application.onBeforeRender += OnBeforeRender;
        }

        public static void Update()
        {
            if (Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 2f;
            parents.RemoveAll(t => t == null);
            foreach (food f in UnityEngine.Object.FindObjectsOfType<food>()) Add(f.foodParent);
            foreach (waterBottle w in UnityEngine.Object.FindObjectsOfType<waterBottle>()) Add(w.foodParent);
#if XRSDK
            foreach (itemPick ip in UnityEngine.Object.FindObjectsOfType<itemPick>()) Add(ip.itemHere);   // Ep2: shop / boot items
#endif
        }

        private static void Add(Transform t)
        {
            if (t == null || parents.Contains(t)) return;
            parents.Add(t);
            Plugin.Log.LogInfo("Held items: " + Plugin.Path(t) + " follows the " + Plugin.CfgItemHand.Value + " controller");
        }

        public static Transform Hand
        {
            get
            {
                bool left = !string.Equals(Plugin.CfgItemHand.Value, "Right", System.StringComparison.OrdinalIgnoreCase);
                VRHand h = left ? VRControllers.Left : VRControllers.Right;
                if (!h.Connected) return null;
                return left ? VRRig.LeftHand : VRRig.RightHand;
            }
        }

        public static bool Holding
        {
            get
            {
                foreach (Transform t in parents)
                    if (t != null && t.gameObject.activeInHierarchy && t.childCount > 0) return true;
                return false;
            }
        }

        public static void LateUpdate() { Place(); }

        private static void OnBeforeRender()
        {
            try { if (VRMod.Active) Place(); }
            catch (System.Exception) { }
        }

        private static void Place()
        {
            if (!Plugin.CfgItemsInHand.Value) return;
            Transform hand = Hand;
            if (hand == null) return;
            Vector3 off = Plugin.ParseVector(Plugin.CfgItemOffset.Value);
            Quaternion rot = Quaternion.Euler(Plugin.ParseVector(Plugin.CfgItemRotation.Value));
            foreach (Transform t in parents)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                // only the walking player's camera carries it; the sofa etc. have their own parents
                Camera cam = VRRig.Cam;
                if (cam == null || !t.IsChildOf(cam.transform)) continue;
                Transform item = t.childCount > 0 ? t.GetChild(0) : null;
                if (item == null) { t.position = hand.TransformPoint(off); t.rotation = hand.rotation * rot; continue; }
                if (item != current || t != holder)
                {
                    current = item;
                    holder = t;
                    Vector3 size;
                    centre = ItemMesh.Centre(item, t, false, out size);
                    hangs = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 0.5f;
                    if (hangs) centre = ItemMesh.Centre(item, t, true, out size);
                    Plugin.Log.LogInfo("Held items: " + item.name + ", size " + size.ToString("F2") + (hangs ? ", hanging" : ""));
                }
                if (hangs)
                {
                    // suitcases: carried upright below the hand, else they fill the view
                    Vector3 ahead = Vector3.ProjectOnPlane(hand.forward, Vector3.up);
                    if (ahead.sqrMagnitude > 0.01f) t.rotation = Quaternion.LookRotation(ahead);     // pointing straight up or down: keep the last direction
                    t.position += hand.position - t.TransformPoint(centre);
                }
                else
                {
                    t.rotation = hand.rotation * rot;
                    t.position += hand.TransformPoint(off) - t.TransformPoint(centre);
                }
            }
        }
        private static Transform current, holder;
        private static Vector3 centre;
        private static bool hangs;
    }
#else
    // Episodes 3 and 4: the picked-up item hangs under "itemHere" (a child of the player camera) with its own offset, and the flashlight
    // is there too. The item goes to one controller, the flashlight to the other, both turned as on the flat screen when the
    // controller points forward, so the flashlight shines where you point it.
    internal static class HeldItems
    {
        private sealed class Slot
        {
            public Transform Parent;          // the game's itemHere
            public Quaternion Rel;            // its rotation relative to the camera
            public Func<GameObject> Item;     // the item in it now, or null
            public GameObject Current;
            public Vector3 Centre;            // middle of the item in Parent's space
            public Transform LightAnchor;     // holds the flashlight
            public Transform Beam;            // its light
            public bool Hangs;                // a basket: carried upright below the other hand
        }

        // The pointing ray starts inside the held item: it would hit the item itself ("my hands are full", matches don't light).
        // While held, its colliders are on the layer rays ignore.
        private sealed class Muted
        {
            public Transform Holder;   // the camera that carries it
            public GameObject Object;
            public int Layer;          // to restore when it is put down
        }
        private const int IgnoreRaycast = 2;
        private static readonly List<Muted> muted = new List<Muted>();

        private static void Mute(Transform item, Transform holder)
        {
            int n = 0;
            foreach (Collider c in item.GetComponentsInChildren<Collider>(true))
            {
                if (c.gameObject.layer == IgnoreRaycast) continue;
                muted.Add(new Muted { Holder = holder, Object = c.gameObject, Layer = c.gameObject.layer });
                c.gameObject.layer = IgnoreRaycast;
                n++;
            }
            Plugin.Log.LogInfo("Held items: rays pass through " + item.name + " (" + n + " colliders)");
        }

        private static void Unmute()
        {
            for (int i = muted.Count - 1; i >= 0; i--)
            {
                Muted m = muted[i];
                if (m.Object != null && m.Holder != null && m.Object.transform.IsChildOf(m.Holder)) continue;
                if (m.Object != null) m.Object.layer = m.Layer;
                muted.RemoveAt(i);
            }
        }

        private static readonly List<Slot> slots = new List<Slot>();
        private static float nextFind;

        public static void Init() { Application.onBeforeRender += OnBeforeRender; }

        public static void Update()
        {
            if (Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1f;
            slots.RemoveAll(s => s.Parent == null);
            Episode.FindHolders((t, item) => Add(t, item, false));
#if EP3
            Episode.FindBaskets((t, item) => Add(t, item, true));
#endif
        }

        private static void Add(Transform t, Func<GameObject> item, bool hangs)
        {
            if (t == null) return;
            foreach (Slot s in slots) if (s.Parent == t) return;
            Camera cam = t.GetComponentInParent<Camera>();
            if (cam == null) return;
            slots.Add(new Slot { Parent = t, Rel = Quaternion.Inverse(cam.transform.rotation) * t.rotation, Item = item, Hangs = hangs });
            Plugin.Log.LogInfo("Held items: " + Plugin.Path(t) + " follows the " + (ItemLeft != hangs ? "Left" : "Right") + " controller" + (hangs ? ", hanging" : ""));
        }

        private static bool ItemLeft { get { return string.Equals(Plugin.CfgItemHand.Value, "Left", StringComparison.OrdinalIgnoreCase); } }

        private static Transform HandOf(bool left)
        {
            if (!(left ? VRControllers.Left : VRControllers.Right).Connected) return null;
            return left ? VRRig.LeftHand : VRRig.RightHand;
        }

        public static Transform Hand { get { return HandOf(ItemLeft); } }

        // where the item's hand points
        public static Transform Aim { get { return Hand == null ? null : ItemLeft ? VRRig.AimLeft : VRRig.AimRight; } }

        public static bool HandBusy(bool left)
        {
            foreach (Slot s in slots)
            {
                if (s.Parent == null || !s.Parent.gameObject.activeInHierarchy) continue;
                if (left == (ItemLeft != s.Hangs) && s.Current != null) return true;
                if (left != ItemLeft && s.LightAnchor != null && s.LightAnchor.childCount > 0) return true;
            }
            return false;
        }
        public static bool Holding { get { return HandBusy(true) || HandBusy(false); } }

        public static void LateUpdate()
        {
            Unmute();
            if (!Plugin.CfgItemsInHand.Value) return;
            foreach (Slot s in slots)
            {
                if (s.Parent == null || !s.Parent.gameObject.activeInHierarchy) continue;
                Slot slot = s;
                if (!s.Hangs) Episode.FindFlashlights(s.Parent, (light, shines) => TakeLight(slot, light, shines));
                GameObject item = s.Item();
                if (item != null && !item.transform.IsChildOf(s.Parent)) item = null;
                if (item != s.Current)
                {
                    s.Current = item;
                    if (item != null)
                    {
                        Vector3 size;
                        s.Centre = ItemMesh.Centre(item.transform, s.Parent, s.Hangs, out size);
                        Plugin.Log.LogInfo("Held items: " + item.name + " at " + item.transform.localPosition.ToString("F2") + ", middle " + s.Centre.ToString("F2"));
                        Mute(item.transform, s.Parent.parent);
                    }
                }
            }
            Place();
        }

        private static void TakeLight(Slot s, Transform light, GameObject shines)
        {
            if (s.LightAnchor == null)
            {
                s.LightAnchor = new GameObject("FTFVR_FlashlightHand").transform;
                s.LightAnchor.SetParent(s.Parent.parent, false);
                s.LightAnchor.localScale = s.Parent.localScale;
            }
            light.SetParent(s.LightAnchor, false);
            Light beam = shines != null ? shines.GetComponentInChildren<Light>(true) : null;
            s.Beam = beam != null ? beam.transform : shines != null ? shines.transform : null;
            Plugin.Log.LogInfo("Held items: flashlight " + light.name + " in the other hand");
            Mute(light, s.Parent.parent);
        }

        private static void OnBeforeRender()
        {
            try { if (VRMod.Active && Plugin.CfgItemsInHand.Value) Place(); }
            catch (Exception) { }
        }

        private static void Place()
        {
            Vector3 off = Plugin.ParseVector(Plugin.CfgItemOffset.Value);
            Quaternion rot = Quaternion.Euler(Plugin.ParseVector(Plugin.CfgItemRotation.Value));
            foreach (Slot s in slots)
            {
                if (s.Parent == null || !s.Parent.gameObject.activeInHierarchy) continue;
                Transform hand = HandOf(ItemLeft), other = HandOf(!ItemLeft);
                if (s.Hangs)
                {
                    if (other == null || s.Current == null) continue;
                    Vector3 ahead = Vector3.ProjectOnPlane(other.forward, Vector3.up);
                    if (ahead.sqrMagnitude < 0.01f) continue;     // pointing straight up or down: keep the last direction
                    s.Parent.rotation = Quaternion.LookRotation(ahead) * Quaternion.Euler(0f, s.Rel.eulerAngles.y, 0f);
                    s.Parent.position += other.position - s.Parent.TransformPoint(s.Centre);
                    continue;
                }
                if (hand != null && s.Current != null)
                {
                    s.Parent.rotation = hand.rotation * rot * s.Rel;
                    s.Parent.position += hand.TransformPoint(off) - s.Parent.TransformPoint(s.Centre);
                }
                if (other != null && s.LightAnchor != null && s.LightAnchor.childCount > 0)
                {
                    s.LightAnchor.rotation = other.rotation * s.Rel;
                    // on the flat screen it is held at an angle (and sways with the mouse): shine exactly where the controller points
                    Transform aim = ItemLeft ? VRRig.AimRight : VRRig.AimLeft;
                    if (s.Beam != null && aim != null) s.LightAnchor.rotation = Quaternion.FromToRotation(s.Beam.forward, aim.forward) * s.LightAnchor.rotation;
                    s.LightAnchor.position += other.position - s.LightAnchor.GetChild(0).position;
                }
            }
        }
    }
#endif
}
