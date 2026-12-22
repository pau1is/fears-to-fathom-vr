// Episode 4 (Ironbark Lookout): everything that depends on this game's own classes.
#if EP4
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static class Ep4
    {
        public static FirstPersonController CurrentFpc;   // the one whose Update is running now

        public static void Apply(Harmony h)
        {
            Patch(h, typeof(DrivingCam), "PerformMouseMove", "SeatLook", null);   // RV, diner seats, chair, bed, photo camera
            Patch(h, typeof(FovZoom), "Update", "SkipInVR", null);
            Patch(h, typeof(CameraShake), "Update", "SkipInVR", null);
            Patch(h, typeof(UIManagerMainMenu), "CamPos1", "MenuCam1", null);
            Patch(h, typeof(UIManagerMainMenu), "CamPos2", "MenuCam2", null);
            Patch(h, typeof(ItemPickUp), "Update", "PickPrefix", "PickPostfix");
            Patch(h, typeof(ItemPickUpDiner), "Update", "PickDinerPrefix", "PickDinerPostfix");
            Patch(h, typeof(PeeControl), "Update", "PeePrefix", null);
            try { h.Patch(AccessTools.Method(typeof(Matchbox), "Update"), null, null, new HarmonyMethod(AccessTools.Method(typeof(Ep4), "MatchTranspiler"))); }
            catch (Exception e) { Plugin.Log.LogError("Patch Matchbox.Update: " + e.Message); }
            Patch(h, typeof(ScratchCardAsset.ScratchCard), "Update", "SkipInVR", null);   // VRScope wipes the lens
            Patch(h, typeof(ComputerManager), "ZombieFullScreen", "SkipInVR", null);   // would throw a flat camera over both eyes; the window is enough
            Patch(h, typeof(ButtonDesktop), "OnPointerClick", "IconPrefix", null);
            Patch(h, typeof(F2FLocalizedText), "GetLocalizedText", null, "HintPostfix");
        }

        private static void Patch(Harmony h, Type t, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo m = AccessTools.Method(t, method);
                if (m == null) { Plugin.Log.LogWarning("Patch: " + t.Name + "." + method + " not found"); return; }
                h.Patch(m, prefix != null ? new HarmonyMethod(AccessTools.Method(typeof(Ep4), prefix)) : null,
                    postfix != null ? new HarmonyMethod(AccessTools.Method(typeof(Ep4), postfix)) : null);
            }
            catch (Exception e) { Plugin.Log.LogError("Patch " + t.Name + "." + method + ": " + e.Message); }
        }

        private static bool SkipInVR() { return !VRMod.ActiveNow(); }

        // Seats: the script looks around with the mouse, but it also keeps the seat turned with whatever it stands on.
        private static bool SeatLook(DrivingCam __instance)
        {
            if (!VRMod.ActiveNow()) return true;
            Transform body = __instance.playerBody;
            if (body == null) return false;
            SpringJoint spring = body.GetComponent<SpringJoint>();
            if (spring != null)
            {
                // the RV's driver seat is a separate body bouncing on a spring: bolt it to the cabin
                UnityEngine.Object.DestroyImmediate(spring);
                Rigidbody rb = body.GetComponent<Rigidbody>();
                if (rb != null) UnityEngine.Object.DestroyImmediate(rb);
                Plugin.Log.LogInfo("Seat " + Plugin.Path(body) + " fixed to the cabin at " + body.localPosition.ToString("F2"));
            }
            body.localRotation = Quaternion.Euler(0f, __instance.yRotation, 0f);
            __instance.transform.localRotation = Quaternion.identity;
            return false;
        }

        // ---------------------------------------------------------------- per-frame

        private static RVController rv;
        private static float nextFind;

        public static void Update()
        {
            NoBlur();
            GameManager gm = GameManager.instance;
            if (Time.unscaledTime >= nextFind)
            {
                nextFind = Time.unscaledTime + 1f;
                RVController r = gm != null ? gm.rVController : null;
                if (r != null && r != rv)
                {
                    rv = r;
                    // the RV moves with the physics steps (50/s): without this the cabin judders at headset frame rates
                    if (r.rigidbody != null) r.rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
                    Plugin.Log.LogInfo("RV " + Plugin.Path(r.transform) + ": smooth movement on");
                }
            }
            if (gm != null && gm.subtitle != null)
            {
                // some translated lines are wider than the screen and would be cut off at both ends: shrink those
                TMPro.TMP_Text t = gm.subtitle.GetComponent<TMPro.TMP_Text>();
                Canvas c = t != null && t.isActiveAndEnabled ? t.canvas : null;
                if (c != null)
                {
                    float room = ((RectTransform)c.rootCanvas.transform).rect.width * 0.96f, need = t.preferredWidth;
                    t.rectTransform.localScale = Vector3.one * (t.textInfo.lineCount <= 1 && need > room ? room / need : 1f);
                }
            }
            if (gm == null || gm.uIManager == null) return;
            // the flat binocular mask and compass strip drawn over the screen: the lens replaces them
            if (VRScope.Active && !VRScope.Photo)
            {
                if (gm.uIManager.silhouette != null) gm.uIManager.silhouette.localScale = Vector3.zero;
            }
        }

        // screen-space blur and lens distortion (falling asleep, zooming): sickening in a headset
        private static Camera blurCam;
        private static readonly System.Collections.Generic.List<MonoBehaviour> blurs = new System.Collections.Generic.List<MonoBehaviour>();
        private static void NoBlur()
        {
            if (!Plugin.CfgNoBlurEffects.Value || VRRig.Cam == null) return;
            if (blurCam != VRRig.Cam)
            {
                blurCam = VRRig.Cam;
                blurs.Clear();
                foreach (MonoBehaviour b in blurCam.GetComponentsInChildren<MonoBehaviour>(true))
                    if (b != null && (b.GetType().Name.StartsWith("CameraFilterPack_Blur") || b.GetType().Name.StartsWith("CameraFilterPack_Distortion"))) blurs.Add(b);
            }
            foreach (MonoBehaviour b in blurs)
                if (b != null && b.enabled)
                {
                    b.enabled = false;
                    Plugin.Log.LogInfo("Effects: " + b.GetType().Name + " off on " + blurCam.name);
                }
        }

        // ---------------------------------------------------------------- player / menus

        // the walking player, not the one inside the zombie game (its camera draws into a texture on the computer's screen)
        public static bool IsPlayer(FirstPersonController p)
        {
            return p.playerCamera == null || p.playerCamera.targetTexture == null;
        }

        // code of the zombie game's player is running: plain sticks instead of head-relative movement
        public static bool FlatPlayer { get { return CurrentFpc != null && !IsPlayer(CurrentFpc); } }

        private static bool ZombiePlaying
        {
            get
            {
                MinigameManager z = MinigameManager.instance;
                if (z == null || !z.gamePlaying || z.dead) return false;
                GameManager gm = GameManager.instance;
                return gm == null || gm.uIManager == null || gm.uIManager.computerManager == null
                    || gm.uIManager.computerManager.zombieFocused || gm.uIManager.computerManager.zombieFullScreen;
            }
        }

        // true / false: the game wants the mouse on the screen or not; null: go by the cursor
        public static bool? MenuContext()
        {
            if (VRScope.Active || ZombiePlaying) return false;
            GameManager gm = GameManager.instance;
            if (gm == null) return true;               // main menu, brightness screen, intros
            if (gm.uIManager != null && gm.uIManager.inTransition) return false;
            if (gm.isPaused || gm.isConversing || gm.onComputer) return true;
            return null;
        }

        // ---------------------------------------------------------------- patches

        private static bool MenuCam1(UIManagerMainMenu __instance) { return !Patches.MoveMenuOrigin(__instance.mainCamera, __instance.camPos1); }
        private static bool MenuCam2(UIManagerMainMenu __instance) { return !Patches.MoveMenuOrigin(__instance.mainCamera, __instance.camPos2); }

        // a held item is thrown (G) along playerCam.forward: throw it the way the hand points
        private static void PickPrefix(ItemPickUp __instance, out Transform __state)
        {
            __state = __instance.playerCam;
            Transform hand = VRMod.Active && Plugin.CfgItemsInHand.Value ? HeldItems.Hand : null;
            if (hand != null) __instance.playerCam = hand;
        }
        private static void PickPostfix(ItemPickUp __instance, Transform __state) { __instance.playerCam = __state; }

        private static void PickDinerPrefix(ItemPickUpDiner __instance, out Transform __state)
        {
            __state = __instance.playerCam;
            Transform hand = VRMod.Active && Plugin.CfgItemsInHand.Value ? HeldItems.Hand : null;
            if (hand != null) __instance.playerCam = hand;
        }
        private static void PickDinerPostfix(ItemPickUpDiner __instance, Transform __state) { __instance.playerCam = __state; }

        // a lit match flies where the camera looks, a bit to the left because the box is held on the right: throw it the way the hand points
        private static IEnumerable<CodeInstruction> MatchTranspiler(IEnumerable<CodeInstruction> code)
        {
            foreach (CodeInstruction c in code)
            {
                MethodInfo m = c.operand as MethodInfo;
                if (m != null && m.DeclaringType == typeof(Transform))
                {
                    string to = m.Name == "get_forward" ? "MatchForward" : m.Name == "get_right" ? "MatchRight" : m.Name == "get_up" ? "MatchUp" : null;
                    if (to != null) { c.opcode = System.Reflection.Emit.OpCodes.Call; c.operand = AccessTools.Method(typeof(Ep4), to); }
                }
                yield return c;
            }
        }
        private static Transform MatchAim { get { return VRMod.Active && Plugin.CfgItemsInHand.Value ? HeldItems.Aim : null; } }
        private static Vector3 MatchForward(Transform cam) { Transform a = MatchAim; return a != null ? a.forward : cam.forward; }
        private static Vector3 MatchRight(Transform cam) { return MatchAim != null ? Vector3.zero : cam.right; }
        private static Vector3 MatchUp(Transform cam) { return MatchAim != null ? Vector3.up : cam.up; }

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

        // computer icons need a double click: one press is enough in VR
        private static bool IconPrefix(ButtonDesktop __instance, UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (!VRMod.Active) return true;
            if (eventData.clickCount == 1) __instance.onDoubleClick.Invoke();
            return false;
        }

        // key names in the on-screen hints ("Right click to look") -> controller buttons
        private static void HintPostfix(object[] __args, ref string __result)
        {
            if (!VRMod.Active || __args.Length < 2 || !Plugin.CfgHints.Value) return;
            string table = __args[0] as string, key = __args[1] as string;
            if (table != "ep4_controls" || key == null) return;
            __result = Hints.Get(key, __result);
        }

        // Transform.rotation = ... in the watchtower / photo scripts: the game turns the view by turning the camera's parent
        // ("look at the radio"). In VR only the head turns the view.
        public static void SetRotation(Transform t, Quaternion q)
        {
            if (VRMod.Active && VRRig.Cam != null && (t == VRRig.Cam.transform || t == VRRig.Cam.transform.parent)) return;
            t.rotation = q;
        }
    }
}
#endif
