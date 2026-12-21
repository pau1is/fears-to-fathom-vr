// Food / water bottle in the hand.
// The game puts a picked-up item at local position 0 under "foodParent", a child of the player camera. In VR that
// parent is moved onto the controller every frame, so whatever the game puts there is held in your hand.
using System.Collections.Generic;
using UnityEngine;

namespace FTFVR
{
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
            foreach (food f in Object.FindObjectsOfType<food>()) Add(f.foodParent);
            foreach (waterBottle w in Object.FindObjectsOfType<waterBottle>()) Add(w.foodParent);
#if XRSDK
            foreach (itemPick ip in Object.FindObjectsOfType<itemPick>()) Add(ip.itemHere);   // Ep2: shop / boot items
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
                t.position = hand.TransformPoint(off);
                t.rotation = hand.rotation * rot;
            }
        }
    }
}
