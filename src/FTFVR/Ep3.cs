// Episode 3 (Carson House): everything that depends on this game's own classes.
#if EP3
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static class Episode
    {
        private static gameManager gm;
        private static EscPhoneEP3 phone;
        private static float nextFind;

        public static GameObject Walker { get { return Locomotion.Fpc != null ? Locomotion.Fpc.gameObject : null; } }

        public static bool FpcCanMove(FirstPersonController p) { return phone == null || !phone.isPaused; }

        public static void Apply(Harmony h)
        {
            Patch(h, typeof(idleCam), "PerformMouseMove", "SkipInVR", null);       // sofa, computer chair, bike
            Patch(h, typeof(CameraShake), "Update", "SkipInVR", null);
            Patch(h, typeof(ItemPickEP3), "Update", "PickPrefix", "PickPostfix");
            Patch(h, typeof(ItemPickConvenienceStore), "Update", "PickStorePrefix", "PickStorePostfix");
            Patch(h, typeof(PeeControl), "Update", "PeePrefix", null);
            Patch(h, typeof(ComputerSwitch), "CapturePhoto", "NoPhotoPrefix", null);
            try { h.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(ComputerSwitch), "OnComputer")), null, new HarmonyMethod(typeof(Episode), "OnComputerPostfix")); }
            catch (Exception e) { Plugin.Log.LogError("Patch OnComputer: " + e.Message); }
        }

        private static void Patch(Harmony h, Type t, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo m = AccessTools.Method(t, method);
                if (m == null) { Plugin.Log.LogWarning("Patch: " + t.Name + "." + method + " not found"); return; }
                h.Patch(m, prefix != null ? new HarmonyMethod(AccessTools.Method(typeof(Episode), prefix)) : null,
                    postfix != null ? new HarmonyMethod(AccessTools.Method(typeof(Episode), postfix)) : null);
            }
            catch (Exception e) { Plugin.Log.LogError("Patch " + t.Name + "." + method + ": " + e.Message); }
        }

        private static bool SkipInVR() { return !VRMod.ActiveNow(); }

        public static bool TurnSeat(Transform space, float degrees) { return false; }
        public static void OnRecenter() { }

        public static void Update()
        {
            if (Time.unscaledTime < nextFind) return;
            nextFind = Time.unscaledTime + 1f;
            if (gm == null) gm = UnityEngine.Object.FindObjectOfType<gameManager>();
            if (phone == null) phone = UnityEngine.Object.FindObjectOfType<EscPhoneEP3>();
            if (computer == null) FindComputer();
        }

        // ---------------------------------------------------------------- the computer

        // On the monitor the computer fills the whole screen: the room is switched off, the security cameras draw straight to the screen
        // under the program's frame. In VR you stay in the chair with the desktop floating in front of you; the cameras' pictures are part of it.
        private static ComputerSwitch computer;
        private static RenderTexture cctv;

        private static void FindComputer()
        {
            foreach (ComputerSwitch c in Resources.FindObjectsOfTypeAll<ComputerSwitch>()) if (c.gameObject.scene.IsValid()) computer = c;
            if (computer == null || !VRMod.ActiveNow() || computer.skyNetObj == null || computer.CCTV_Cameras == null) return;
            if (cctv == null) cctv = new RenderTexture(1600, 900, 24) { antiAliasing = 2, name = "FTFVR_CCTV" };
            foreach (GameObject g in computer.CCTV_Cameras)
            {
                Camera c = g != null ? g.GetComponent<Camera>() : null;
                if (c == null) continue;
                c.stereoTargetEye = StereoTargetEyeMask.None;
                c.targetTexture = cctv;
                c.ResetAspect();
                AudioListener l = g.GetComponent<AudioListener>();
                if (l != null) l.enabled = false;
            }
            GameObject screen = new GameObject("FTFVR_CCTV", typeof(RectTransform));
            screen.layer = VRUI.UILayer;
            screen.transform.SetParent(computer.skyNetObj.transform, false);
            screen.transform.SetAsFirstSibling();
            RectTransform r = (RectTransform)screen.transform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            UnityEngine.UI.RawImage im = screen.AddComponent<UnityEngine.UI.RawImage>();
            im.texture = cctv;
            im.raycastTarget = false;
            Plugin.Log.LogInfo("Computer: " + computer.CCTV_Cameras.Length + " security cameras on its own screen");
        }

        private static void OnComputerPostfix()
        {
            if (!VRMod.Active || computer == null || computer.computerPlayer == null || !computer.computerCanvas.activeSelf || computer.computerPlayer.activeSelf) return;
            computer.computerPlayer.SetActive(true);
            foreach (AudioListener l in computer.computerPlayer.GetComponentsInChildren<AudioListener>(true)) l.enabled = !computer.computerListener.activeInHierarchy;
        }

        // the game photographs its window to put it on the monitor in the room; in VR that would be the view of the room
        private static bool NoPhotoPrefix(ComputerSwitch __instance, ref System.Collections.IEnumerator __result)
        {
            if (!VRMod.Active) return true;
            foreach (AudioListener l in __instance.computerPlayer.GetComponentsInChildren<AudioListener>(true)) l.enabled = true;
            __result = new object[0].GetEnumerator();
            return false;
        }

        // true / false: the game wants the mouse on the screen or not; null: go by the cursor
        public static bool? MenuContext() { return null; }

        // ---------------------------------------------------------------- items

        public static void FindHolders(Action<Transform, Func<GameObject>> add)
        {
            foreach (ItemPickEP3 p in UnityEngine.Object.FindObjectsOfType<ItemPickEP3>()) { ItemPickEP3 q = p; add(p.itemHere, () => q.inHand ? q.currentItem : null); }
            foreach (ItemPickConvenienceStore p in UnityEngine.Object.FindObjectsOfType<ItemPickConvenienceStore>()) { ItemPickConvenienceStore q = p; add(p.itemHere, () => q.inHand && !q.basketInHand ? q.currentItem : null); }
        }

        // the shopping basket and the paper bag hang from the camera in the game
        public static void FindBaskets(Action<Transform, Func<GameObject>> add)
        {
            foreach (ItemPickConvenienceStore p in UnityEngine.Object.FindObjectsOfType<ItemPickConvenienceStore>())
            {
                ItemPickConvenienceStore q = p;
                add(p.basketHere, () => q.basketInHand && q.basketItems.Count > 0 ? q.basketItems[0] : null);
                Transform bag = p.playerCam.Find("PaperBag");
                if (bag != null && bag.childCount > 0) add(bag, () => bag.gameObject.activeInHierarchy ? bag.GetChild(0).gameObject : null);
            }
        }

        // The game drops the goods into the basket with physics and ties them to the view. Here the basket swings on your arm: put them down in rows.
        private static int inBasket;
        private static void StoreInBasket(ItemPickConvenienceStore p)
        {
            int n = p.basketInHand ? p.basketItems.Count : 0;
            if (n > inBasket && n > 1 && ThrowHand != null)
            {
                Transform basket = p.basketItems[0].transform;
                Transform t = p.basketItems[n - 1].transform;
                Rigidbody rb = t.GetComponent<Rigidbody>();
                if (rb != null) { rb.collisionDetectionMode = CollisionDetectionMode.Discrete; rb.isKinematic = true; }
                t.SetParent(basket, true);
                StoreItem si = t.GetComponent<StoreItem>();
                t.localRotation = Quaternion.Euler(si != null ? si.inHandRot : Vector3.zero);
                Bounds b = new Bounds();
                bool any = false;
                foreach (Renderer r in t.GetComponentsInChildren<Renderer>()) { if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; } }
                Bounds inside = basket.GetComponent<Renderer>().bounds;
                int i = (n - 2) % 6, layer = (n - 2) / 6;
                Vector3 spot = basket.TransformPoint(new Vector3((i % 3 - 1) * 0.12f, 0f, (i / 3 - 0.5f) * 0.14f));
                spot.y = inside.min.y + 0.03f + layer * 0.12f + b.extents.y;
                if (any) t.position += spot - b.center;
            }
            inBasket = n;
        }

        public static void FindFlashlights(Transform under, Action<Transform, GameObject> found)
        {
            foreach (FlashlightEP3 f in under.GetComponentsInChildren<FlashlightEP3>(true)) found(f.transform, f.lightComp);
        }

        // a held item is thrown (G) along playerCam.forward: throw it the way the hand points
        private static Transform ThrowHand { get { return VRMod.Active && Plugin.CfgItemsInHand.Value ? HeldItems.Hand : null; } }
        private static void PickPrefix(ItemPickEP3 __instance, out Transform __state) { __state = __instance.playerCam; if (ThrowHand != null) __instance.playerCam = ThrowHand; }
        private static void PickPostfix(ItemPickEP3 __instance, Transform __state) { __instance.playerCam = __state; }
        private static void PickStorePrefix(ItemPickConvenienceStore __instance, out Transform __state) { __state = __instance.playerCam; if (ThrowHand == null) return; __instance.playerCam = ThrowHand; if (__instance.basketItemThrowHere != null) __instance.basketItemThrowHere.position = ThrowHand.position + ThrowHand.forward * 0.15f; }
        private static void PickStorePostfix(ItemPickConvenienceStore __instance, Transform __state) { __instance.playerCam = __state; StoreInBasket(__instance); }

        // aimed with the mouse in the game: use the head
        private static readonly FieldInfo fPeeing = AccessTools.Field(typeof(PeeControl), "inControl");
        private static bool peeing;
        private static float peePitch;
        private static void PeePrefix(PeeControl __instance)
        {
            if (!VRMod.Active || VRRig.Cam == null) return;
            bool on = (bool)fPeeing.GetValue(__instance);
            Vector3 e = VRRig.Cam.transform.eulerAngles;
            if (on && !peeing) peePitch = Mathf.DeltaAngle(__instance.xRotation, e.x);
            peeing = on;
            if (!on) return;
            __instance.xRotation = Mathf.DeltaAngle(peePitch, e.x);
            __instance.yRotation += Mathf.DeltaAngle(__instance.yRotation, e.y);
        }
    }
}
#endif
