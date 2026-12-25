// Harmony patches on game classes (each applied separately so one missing method doesn't break the others).
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static class Patches
    {
        public static void Apply(Harmony h)
        {
            Episode.Apply(h);
            // jumping through the scenes in the simulation must not hand out Steam achievements
            if (Track.Sim && GameCode.Find("steamAch") != null) Patch(h, GameCode.Find("steamAch"), "UnlockAchievement", "Never", null);
#if EP1 || EP2
            Patch(h, typeof(FirstPersonAIO), "Update", "AioUpdatePrefix", "AioUpdatePostfix");
            Patch(h, typeof(FirstPersonAIO), "Start", "AioStartPrefix", null);
            foreach (Type t in new[] { typeof(sofaMouseLook), typeof(sleepyMouseLook), typeof(homeworkMouseLook) })
                Patch(h, t, "PerformMouseMove", "SkipInVR", null);
#endif
#if !EP4
            Patch(h, typeof(fovZoom), "Update", "SkipInVR", null);
            Patch(h, typeof(mainMenuManager), "CamPos1", "MenuCam1", null);
            Patch(h, typeof(mainMenuManager), "CamPos2", "MenuCam2", null);
#endif
#if XRSDK
            Patch(h, typeof(FirstPersonController), "Update", "FpcUpdatePrefix", "FpcUpdatePostfix");
            Patch(h, typeof(FirstPersonController), "get_IsSprinting", null, "FpcSprintPostfix");
#if EP2
            Patch(h, typeof(idleCam), "PerformMouseMove", "SkipInVR", null);        // car / truck / bed look
            Patch(h, typeof(itemPick), "Update", "ItemPickPrefix", "ItemPickPostfix");
#endif
#endif
        }

        private static bool Never() { return false; }

        private static void Patch(Harmony h, Type t, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo m = AccessTools.Method(t, method);
                if (m == null) { Plugin.Log.LogWarning("Patch: " + t.Name + "." + method + " not found"); return; }
                h.Patch(m,
                    prefix != null ? new HarmonyMethod(typeof(Patches).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)) : null,
                    postfix != null ? new HarmonyMethod(typeof(Patches).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic)) : null);
            }
            catch (Exception e) { Plugin.Log.LogError("Patch " + t.Name + "." + method + ": " + e.Message); }
        }

#if EP1 || EP2
        private static void AioUpdatePrefix(FirstPersonAIO __instance)
        {
            try { Locomotion.BeforePlayerUpdate(__instance); }
            catch (Exception e) { Plugin.Log.LogError("AIO prefix: " + e.Message); }
        }

        private static void AioUpdatePostfix(FirstPersonAIO __instance)
        {
            try
            {
                Locomotion.AfterPlayerUpdate(__instance);
                if (VRMod.Active) VRRig.ApplyHead();   // the game just wrote its own pitch into the camera
                if (VRMod.Active && Plugin.CfgNoHeadBob.Value)
                {
                    __instance.useHeadbob = false;
                    __instance.enableCameraShake = false;
                }
            }
            catch (Exception e) { Plugin.Log.LogError("AIO postfix: " + e.Message); }
        }

        private static void AioStartPrefix(FirstPersonAIO __instance)
        {
            if (!VRMod.ActiveNow()) return;
            __instance.autoCrosshair = false;
            __instance.drawStaminaMeter = false;
            if (Plugin.CfgNoHeadBob.Value)
            {
                __instance.useHeadbob = false;
                __instance.enableCameraShake = false;
            }
            Plugin.Log.LogInfo("Player " + Plugin.Path(__instance.transform) + ": crosshair / stamina meter / head bob off for VR");
        }
#endif

#if !EP4
        // the main menu glides its camera between two spots: move the VR origin there instead of the tracked camera
        private static bool MenuCam1(mainMenuManager __instance) { return !MoveMenuOrigin(__instance.mainCamera, __instance.camPos1); }
        private static bool MenuCam2(mainMenuManager __instance) { return !MoveMenuOrigin(__instance.mainCamera, __instance.camPos2); }
#endif

        internal static bool MoveMenuOrigin(GameObject cam, Transform target)
        {
            if (!VRMod.ActiveNow() || cam == null || target == null) return false;
            Transform o = cam.transform.parent;
            if (o == null || o.name != "FTFVR_Origin") return false;
            float k = Mathf.Clamp01(Time.deltaTime * 2f);
            o.position = Vector3.Lerp(o.position, target.position, k);
            o.rotation = Quaternion.Slerp(o.rotation, Quaternion.Euler(0f, target.eulerAngles.y, 0f), k);
            return true;
        }

        private static bool SkipInVR() { return !VRMod.ActiveNow(); }

#if XRSDK
        private static void FpcUpdatePrefix(FirstPersonController __instance)
        {
#if EP4
            Episode.CurrentFpc = __instance;
            if (!Episode.IsPlayer(__instance)) return;   // the zombie game on the in-game computer has its own little player
#endif
            try { Locomotion.BeforeFpcUpdate(__instance); }
            catch (Exception e) { Plugin.Log.LogError("FPC prefix: " + e.Message); }
        }

        private static void FpcUpdatePostfix()
        {
#if EP4
            Episode.CurrentFpc = null;
#endif
            try { if (VRMod.Active) VRRig.ApplyHead(); }   // the game just wrote its own pitch into the camera
            catch (Exception e) { Plugin.Log.LogError("FPC postfix: " + e.Message); }
        }

        // the game sprints only while "Vertical" > 0 = forward relative to the body; in VR the stick is relative to the
        // head, so looking sideways would stop the sprint: any stick push counts
        private static readonly FieldInfo fSprintKey = AccessTools.Field(typeof(FirstPersonController), "sprintKey");
        private static readonly FieldInfo fCanSprint = AccessTools.Field(typeof(FirstPersonController), "canSprint");
        private static void FpcSprintPostfix(FirstPersonController __instance, ref bool __result)
        {
            if (__result || !VRMod.Active || InputShim.Move.sqrMagnitude < 0.04f) return;
            if (!(bool)fCanSprint.GetValue(__instance)) return;
            __result = InputShim.GetKey((KeyCode)fSprintKey.GetValue(__instance));
        }

#if EP2
        // a held item is thrown (G) along playerCam.forward: throw it the way the holding controller points
        private static void ItemPickPrefix(itemPick __instance, out Transform __state)
        {
            __state = __instance.playerCam;
            if (!VRMod.Active || !Plugin.CfgItemsInHand.Value) return;
            Transform hand = HeldItems.Hand;
            if (hand != null) __instance.playerCam = hand;
        }

        private static void ItemPickPostfix(itemPick __instance, Transform __state)
        {
            __instance.playerCam = __state;
        }
#endif
#endif
    }
}
