// Episode 4 (Ironbark Lookout): everything that depends on this game's own classes.
#if EP4
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static class Episode
    {
        public static FirstPersonController CurrentFpc;   // the one whose Update is running now

        // the walking player
        public static GameObject Walker { get { return GameManager.instance != null ? GameManager.instance.playerFP : null; } }

        public static bool FpcCanMove(FirstPersonController p)
        {
            if (ZombieVR.On) return !GameManager.instance.isPaused;
            return GameManager.instance == null || !(GameManager.instance.isPaused || GameManager.instance.onComputer);
        }

        public static void FindHolders(Action<Transform, Func<GameObject>> add)
        {
            foreach (ItemPickUp p in UnityEngine.Object.FindObjectsOfType<ItemPickUp>()) { ItemPickUp q = p; add(p.itemHere, () => q.inHand ? q.currentItem : null); }
            foreach (ItemPickUpDiner p in UnityEngine.Object.FindObjectsOfType<ItemPickUpDiner>()) { ItemPickUpDiner q = p; add(p.itemHere, () => q.inHand ? q.currentItem : null); }
        }

        // flashlights hanging under this object, with the thing that shines
        public static void FindFlashlights(Transform under, Action<Transform, GameObject> found)
        {
            foreach (FlashLight f in under.GetComponentsInChildren<FlashLight>(true)) found(f.transform, f.lightComp);
        }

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
            try { h.Patch(AccessTools.Method(typeof(Matchbox), "Update"), null, null, new HarmonyMethod(AccessTools.Method(typeof(Episode), "MatchTranspiler"))); }
            catch (Exception e) { Plugin.Log.LogError("Patch Matchbox.Update: " + e.Message); }
            Patch(h, typeof(ScratchCardAsset.ScratchCard), "Update", "SkipInVR", null);   // VRScope wipes the lens
            try { ZombieVR.Apply(h); }
            catch (Exception e) { Plugin.Log.LogError("Patch zombie game: " + e.Message); }
            foreach (Type t in new List<Type>(typeof(ConsoleManager).GetNestedTypes(AccessTools.all)) { typeof(ConsoleManager) })
                foreach (string name in new[] { "CommandEntered", "MoveNext" })
                {
                    MethodInfo m = AccessTools.DeclaredMethod(t, name);
                    if (m == null) continue;
                    try { h.Patch(m, null, null, new HarmonyMethod(AccessTools.Method(typeof(Episode), "ConsoleTranspiler"))); }
                    catch (Exception e) { Plugin.Log.LogError("Patch console " + t.Name + "." + name + ": " + e.Message); }
                }
            Patch(h, typeof(ButtonDesktop), "OnPointerClick", "IconPrefix", null);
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
            // Every seat is a loose, weightless Rigidbody. The binoculars / mug in the hand are its only colliders: touching the railing with
            // them pushed the seat away, and the player drifted off through the air.
            Rigidbody loose = body.GetComponent<Rigidbody>();
            if (loose != null && !loose.isKinematic)
            {
                loose.isKinematic = true;
                Plugin.Log.LogInfo("Seat " + Plugin.Path(body) + " held in place at " + body.localPosition.ToString("F2"));
            }
            float yaw = __instance.yRotation;
            WatchTowerManager tower = GameManager.instance.watchTowerManager;
            bool wake = tower != null && __instance == tower.bedMovingCamSeq5;
            if (wake)
            {
                if (wakeBed != __instance) { wakeBed = __instance; wakeYaw = yaw; }
                yaw = wakeYaw;
            }
            body.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Sit(__instance);
            __instance.transform.localRotation = Quaternion.Euler(0f, seatTurn, 0f);
            if (wake) WakeLook(__instance, tower);
            return false;
        }

        // Right stick turns in a seat: kept here, because SeatLook sets the seat's rotation every frame.
        private static DrivingCam seat;
        private static Vector3 seatHome;
        private static float seatTurn;

        private static void Sit(DrivingCam s)
        {
            if (seat == s) return;
            LeaveSeat();
            seat = s;
            seatHome = s.transform.localPosition;
            seatTurn = 0f;
        }

        private static void LeaveSeat()
        {
            if (seat != null) seat.transform.localPosition = seatHome;
            seat = null;
        }

        // turns the seat around the head; false: this rig is not one of the seats
        public static bool TurnSeat(Transform space, float degrees)
        {
            DrivingCam s = space.GetComponent<DrivingCam>();
            if (s == null) return false;
            Sit(s);
            Vector3 head = VRRig.Cam.transform.position;
            seatTurn = Mathf.Repeat(seatTurn + degrees, 360f);
            space.localRotation = Quaternion.Euler(0f, seatTurn, 0f);
            space.position += head - VRRig.Cam.transform.position;
            return true;
        }

        // re-centred: the head is in the middle of the seat again, wherever the turns had moved it
        public static void OnRecenter() { if (seat != null) seat.transform.localPosition = seatHome; }

        // Waking up on day 5: the game lets the player get up only after they looked down from the ceiling and ahead, and it reads that
        // from the mouse look angles (WatchTowerManager.Seq5Update / BedGetUp). Give it the head's angles instead.
        private static DrivingCam wakeBed;
        private static float wakeYaw;           // the seat's own heading: yRotation holds the head's
        private static bool wakeLogged;
        private static void WakeLook(DrivingCam bed, WatchTowerManager tower)
        {
            if (VRRig.Cam == null || !VRRig.Cam.transform.IsChildOf(bed.transform)) return;
            UIManager ui = GameManager.instance.uIManager;
            if (ui == null || ui.inTransition) return;     // still fading in: what happens next should be seen
            Vector3 f = VRRig.Cam.transform.forward;
            if (bed.playerBody.parent != null) f = bed.playerBody.parent.InverseTransformDirection(f);
            bed.xRotation = -Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            bed.yRotation = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            if (tower.seq5CanGetOutOfBed == wakeLogged) return;
            wakeLogged = tower.seq5CanGetOutOfBed;
            if (wakeLogged) Plugin.Log.LogInfo("Bed (day 5): getting up allowed, head pitch " + bed.xRotation.ToString("F0") + " yaw " + bed.yRotation.ToString("F0"));
        }

        // ---------------------------------------------------------------- per-frame

        private static RVController rv;
        private static float nextFind;

        public static void Update()
        {
            NoBlur();
            if (seat != null && VRRig.Cam != null && !VRRig.Cam.transform.IsChildOf(seat.transform)) LeaveSeat();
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
            if (ZombieVR.On) return p == ZombieVR.Player;
            return p.playerCamera == null || p.playerCamera.targetTexture == null;
        }

        // code of the zombie game's player is running: plain sticks instead of head-relative movement
        public static bool FlatPlayer { get { return CurrentFpc != null && !IsPlayer(CurrentFpc); } }

        private static bool ZombiePlaying
        {
            get
            {
                return ZombieVR.On || ZombieVR.Playing;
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
                    if (to != null) { c.opcode = System.Reflection.Emit.OpCodes.Call; c.operand = AccessTools.Method(typeof(Episode), to); }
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

        // The computer's console adds lines with "line.transform.parent = content", which keeps their world rotation. The screen is turned
        // towards the player in VR, so new lines stood at an angle to it: let them take the screen's rotation.
        private static IEnumerable<CodeInstruction> ConsoleTranspiler(IEnumerable<CodeInstruction> code)
        {
            MethodInfo set = typeof(Transform).GetProperty("parent").GetSetMethod();
            foreach (CodeInstruction c in code)
            {
                if (c.operand as MethodInfo == set) { c.opcode = System.Reflection.Emit.OpCodes.Call; c.operand = AccessTools.Method(typeof(Episode), "AddLine"); }
                yield return c;
            }
        }
        private static void AddLine(Transform line, Transform content)
        {
            line.SetParent(content, !VRMod.Active);
        }

        // computer icons need a double click: one press is enough in VR
        private static bool IconPrefix(ButtonDesktop __instance, UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (!VRMod.Active) return true;
            if (eventData.clickCount == 1) __instance.onDoubleClick.Invoke();
            return false;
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
