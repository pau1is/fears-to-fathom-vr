// The zombie shooter on the tower's computer, played from the inside: pressing "Play" uses the game's own full-screen mode, whose
// camera becomes the headset's view (6DOF, sticks and turning as in the main game), and the shotgun sits in the right hand.
// Y goes back to the computer, as Escape does on the flat screen.
#if EP4
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace FTFVR
{
    internal static class ZombieVR
    {
        public static bool On;            // the headset is inside the shooter
        public static Camera Cam;
        public static FirstPersonController Player;

        private static readonly List<Camera> covered = new List<Camera>();   // the tower's cameras, off meanwhile
        private static readonly List<Behaviour> hints = new List<Behaviour>();     // the tower's hints and inventory pictures, hidden meanwhile
        private static MinigameManager game;
        private static Transform gun, barrel, muzzle;
        private static Vector3 muzzleLocal;
        private static bool measured;
        private static Quaternion barrelFix = Quaternion.identity;           // turns the gun so that its barrel points along the hand
        private static Vector3 grip;                                         // the point of the gun (its own space) that is in the hand
        private static Camera aimCam;                                        // the gun shoots along this "camera"
        private static float deadSince = -1f, readyAt;
        private static bool unfocus;

        private static ComputerManager Computer
        {
            get
            {
                GameManager gm = GameManager.instance;
                return gm != null && gm.uIManager != null ? gm.uIManager.computerManager : null;
            }
        }

        private static bool Round
        {
            get
            {
                MinigameManager z = MinigameManager.instance;
                return z != null && !z.dead && z.gunParent != null && z.gunParent.gameObject.activeSelf;
            }
        }

        // a round is running and the computer's window has the player's attention
        public static bool Playing
        {
            get
            {
                if (!Round) return false;
                ComputerManager c = Computer;
                return c == null || c.zombieFocused || c.zombieFullScreen;
            }
        }

        public static void Apply(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Gun), "Shoot"), new HarmonyMethod(AccessTools.Method(typeof(ZombieVR), "ShootPrefix")), new HarmonyMethod(AccessTools.Method(typeof(ZombieVR), "ShootPostfix")));
            h.Patch(AccessTools.Method(typeof(ComputerManager), "Restart"), null, new HarmonyMethod(AccessTools.Method(typeof(ZombieVR), "RestartPostfix")));
            h.Patch(AccessTools.Method(typeof(ComputerManager), "ZombieFullScreen"), new HarmonyMethod(AccessTools.Method(typeof(ZombieVR), "FullScreenPrefix")));
        }

        // before the rig picks its camera
        public static void Tick()
        {
            MinigameManager z = MinigameManager.instance;
            ComputerManager c = Computer;
            GameManager gm = GameManager.instance;
            if (unfocus)
            {
                unfocus = false;
                if (z != null && c != null && c.zombieFocused && !c.zombieFullScreen && !z.dead) c.ShowCursor();
            }
            else if (z != null && c != null && !On && !c.zombieFullScreen && Plugin.CfgZombieVR.Value && Playing && !gm.uIManager.inTransition) c.ZombieFullScreen();

            bool on = z != null && c != null && c.zombieFullScreen && z.workingCamera != null && z.workingCamera.activeInHierarchy;
            if (on && !On) Enter(z);
            else if (!on && On) Leave();
            if (!On) return;

            // game over: the "Play again" button is in the computer's window
            if (z.dead && c.playAgain != null && c.playAgain.activeSelf)
            {
                if (deadSince < 0f) deadSince = Time.unscaledTime;
                else if (Time.unscaledTime - deadSince > 2f) z.ExitFullScreen();
            }
            else deadSince = -1f;
        }

        private static void Enter(MinigameManager z)
        {
            On = true;
            game = z;
            Cam = z.workingCamera.GetComponent<Camera>();
            Player = z.firstPersonController;
            deadSince = -1f;
            covered.Clear();
            foreach (Camera c in Camera.allCameras)
                if (c != Cam && c.targetTexture == null && !c.name.StartsWith("FTFVR_")) { c.enabled = false; covered.Add(c); }
            hints.Clear();
            UIManager ui = GameManager.instance != null ? GameManager.instance.uIManager : null;
            if (ui != null)
            {
                if (ui.controlsText != null) hints.Add(ui.controlsText);
                if (ui.screenSpaceUI != null) hints.AddRange(ui.screenSpaceUI.GetComponentsInChildren<Canvas>());
                hints.RemoveAll(b => !b.enabled);
                foreach (Behaviour b in hints) b.enabled = false;
            }
            Transform cross = z.canvas != null ? z.canvas.transform.Find("Image") : null;    // the crosshair: the gun is aimed by hand
            if (cross != null) cross.gameObject.SetActive(false);
            GunParent gp = Cam.GetComponentInChildren<GunParent>(true);
            gun = gp != null ? gp.transform : null;
            barrel = gp != null && gp.gun != null ? gp.gun.transform : null;
            muzzle = barrel != null ? barrel.Find("MuzzleFlash01") : null;
            measured = false;
            readyAt = Time.time + 0.3f;
            VRUI.Rescan();
            VRRig.Recenter("zombie game", true);
            Plugin.Log.LogInfo("Zombie game: inside, camera " + Plugin.Path(Cam.transform) + ", gun " + (barrel != null ? barrel.name : "none") + ", " + covered.Count + " cameras off");
        }

        private static void Leave()
        {
            On = false;
            foreach (Camera c in covered) if (c != null) c.enabled = true;
            covered.Clear();
            foreach (Behaviour b in hints) if (b != null) b.enabled = true;
            hints.Clear();
            if (game != null && game.canvas != null)
            {
                VRUI.Release(game.canvas, game.rtCamera != null ? game.rtCamera.GetComponent<Camera>() : null);
                Transform cross = game.canvas.transform.Find("Image");
                if (cross != null) cross.gameObject.SetActive(true);
            }
            ComputerManager pc = Computer;
            if (pc != null && game != null)
            {
                Transform picture = pc.playAgain != null ? pc.playAgain.transform.parent.Find("RawImage") : null;
                VRNav.Prefer(game.dead ? pc.playAgain : picture != null ? picture.gameObject : null);
            }
            unfocus = true;
            Cam = null; Player = null; gun = barrel = muzzle = null;
            VRRig.Recenter("back at the computer", true);
            Plugin.Log.LogInfo("Zombie game: left");
        }

        public static bool GunShown { get { return On && gun != null && gun.gameObject.activeInHierarchy && VRControllers.Right.Connected; } }

        // The arms' animation moves the gun inside its holder (recoil, reload): only the holder is put in the hand.
        public static void Place()
        {
            if (!GunShown || barrel == null || VRRig.AimRight == null) return;
            if (!measured)
            {
                if (Time.time < readyAt) return;
                measured = true;
                MeshFilter mf = barrel.GetComponent<MeshFilter>();
                Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.1f);
                // the barrel runs along -x of the model, its stock is at the other end
                Vector3 g = Plugin.ParseVector(Plugin.CfgZombieGrip.Value);
                grip = gun.InverseTransformPoint(barrel.TransformPoint(new Vector3(b.center.x + b.extents.x * g.x, b.center.y + b.extents.y * g.y, b.center.z + b.extents.z * g.z)));
                Vector3 dir = gun.InverseTransformDirection(barrel.TransformDirection(Vector3.left)), up = gun.InverseTransformDirection(barrel.TransformDirection(Vector3.up));
                barrelFix = Quaternion.Inverse(Quaternion.LookRotation(dir, up));
                muzzleLocal = muzzle != null ? gun.InverseTransformPoint(muzzle.position) : grip + dir * 0.3f;
                Plugin.Log.LogInfo("Zombie game: gun mesh " + b + ", grip " + grip.ToString("F2") + ", barrel " + dir.ToString("F2"));
            }
            gun.rotation = VRRig.AimRight.rotation * barrelFix;
            gun.position += VRRig.AimRight.position - gun.TransformPoint(grip);
            if (aimCam == null)
            {
                aimCam = new GameObject("FTFVR_GunAim").AddComponent<Camera>();
                aimCam.enabled = false;
                Object.DontDestroyOnLoad(aimCam.gameObject);
            }
            // along the barrel, but starting beside the head: a zombie may stand nearer than the muzzle or the hand
            Vector3 m = gun.TransformPoint(muzzleLocal), f = VRRig.AimRight.forward;
            Vector3 start = m - f * Mathf.Max(0f, Vector3.Dot(m - Cam.transform.position, f));
            aimCam.transform.SetPositionAndRotation(start, Quaternion.LookRotation(f, VRRig.AimRight.up));
        }

        // laser sight
        public static bool Sight(out Vector3 from, out Vector3 dir)
        {
            from = dir = Vector3.zero;
            if (!GunShown || !measured || aimCam == null) return false;
            from = gun.TransformPoint(muzzleLocal);
            dir = aimCam.transform.forward;
            return true;
        }

        private static void ShootPrefix(Gun __instance, out Camera __state)
        {
            __state = __instance.fpsCam;
            if (GunShown && aimCam != null && __instance.transform == barrel) { Place(); __instance.fpsCam = aimCam; }
        }
        private static void ShootPostfix(Gun __instance, Camera __state) { __instance.fpsCam = __state; }

        // "Play again" leaves the game's own flags as they were at the menu: Escape and clicking the window would not work in the second round
        private static void RestartPostfix(ComputerManager __instance)
        {
            if (!VRMod.Active || MinigameManager.instance == null) return;
            __instance.zombieFocused = true;
            MinigameManager.instance.inMenu = false;
        }

        // the window's full-screen button: only useful as the way into VR
        private static bool FullScreenPrefix()
        {
            if (!VRMod.ActiveNow()) return true;
            if (!Plugin.CfgZombieVR.Value || !Round) return false;
            Computer.zombieFocused = true;
            return true;
        }
    }
}
#endif
