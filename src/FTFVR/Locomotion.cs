// Turning, stick movement in the look direction, and room-scale walking for the walking player
// (Episode 1: FirstPersonAIO, the others: FirstPersonController), plus turning for the seated rigs (sofa / bed / car...).
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace FTFVR
{
    internal static class Locomotion
    {
#if EP1 || EP2
        public static FirstPersonAIO Player;   // Ep1 walking player seen this frame (set by the Update prefix)
#endif
        public static Transform Body;          // walking player's body (either game)
        public static Camera BodyCam;          // its camera
        private static Behaviour bodyScript;
        private static int playerFrame = -10;
#if EP1 || EP2
        private static readonly FieldInfo fFollow = AccessTools.Field(typeof(FirstPersonAIO), "followAngles");
        private static readonly FieldInfo fController = AccessTools.Field(typeof(FirstPersonAIO), "controllerPauseState");
#endif

        private static int turnFrame = -1;
        private static float turnDelta;
        private static bool snapArmed = true;

        private static float nextMoveLog;
        private static Transform headJoint;
        private static Vector3 headBase;
        private static bool haveHeadBase;

        public static bool PlayerActive
        {
            get { return bodyScript != null && Time.frameCount - playerFrame <= 1 && bodyScript.isActiveAndEnabled; }
        }

        // degrees to turn this frame (computed once per frame)
        public static float TurnDelta()
        {
            if (turnFrame == Time.frameCount) return turnDelta;
            turnFrame = Time.frameCount;
            turnDelta = 0f;
            float x = VRUI.Hovering || VRNav.Captures ? 0f : VRControllers.Right.Stick.x;   // pointing at a menu: the right stick scrolls instead
#if EP4
            if (VRScope.Active && Mathf.Abs(VRControllers.Right.Stick.y) > Mathf.Abs(x)) x = 0f;   // binoculars: up / down zooms
#endif
            if (Plugin.CfgSnapTurn.Value)
            {
                if (snapArmed && Mathf.Abs(x) > 0.75f)
                {
                    turnDelta = Mathf.Sign(x) * Plugin.CfgSnapAngle.Value;
                    snapArmed = false;
                }
                else if (Mathf.Abs(x) < 0.35f) snapArmed = true;
            }
            else if (Mathf.Abs(x) > 0.15f)
            {
                float v = (Mathf.Abs(x) - 0.15f) / 0.85f * Mathf.Sign(x);
                turnDelta = v * Plugin.CfgSmoothTurnSpeed.Value * Time.deltaTime;
            }
            return turnDelta;
        }

        public static void Update()
        {
            // left stick -> "Horizontal" / "Vertical", turned from the look direction into the body's frame
            Vector2 s = VRControllers.Left.Stick;
            if (s.magnitude < 0.12f || VRNav.Captures) s = Vector2.zero;   // a menu is open: the left stick picks its items
            Vector3 v = new Vector3(s.x, 0f, s.y);
            Camera cam = VRRig.Cam;
            if (cam != null && PlayerActive)
            {
                // direction straight from tracking (the camera transform may not be updated yet at this point)
                string mode = Plugin.CfgMoveDirection.Value;
                Quaternion local = Quaternion.identity;
                bool use = true;
                if (string.Equals(mode, "LeftHand", System.StringComparison.OrdinalIgnoreCase)) local = Track.Rot(XRNode.LeftHand);
                else if (string.Equals(mode, "Body", System.StringComparison.OrdinalIgnoreCase)) use = false;
                else local = Track.Rot(XRNode.Head);
                if (use)
                {
                    Vector3 worldF = VRRig.SpaceRot * (local * Vector3.forward);
                    Vector3 f = Body.InverseTransformDirection(worldF);
                    f.y = 0f;
                    if (f.sqrMagnitude > 1e-4f) v = Quaternion.LookRotation(f.normalized, Vector3.up) * v;
                }
                if (Plugin.CfgLogMove.Value && v.sqrMagnitude > 0.01f && Time.unscaledTime >= nextMoveLog)
                {
                    nextMoveLog = Time.unscaledTime + 1f;
                    Plugin.Log.LogInfo("Move: stick " + s.ToString("F2") + " -> body-local " + v.ToString("F2") + " body yaw " + Body.eulerAngles.y.ToString("F0")
                        + " cam yaw " + cam.transform.eulerAngles.y.ToString("F0") + " head local yaw " + Track.Rot(XRNode.Head).eulerAngles.y.ToString("F0"));
                }
            }
            InputShim.Move = new Vector2(v.x, v.z);
            InputShim.MouseX = 0f;

            // seated rigs: their look scripts are switched off in VR (Patches), turn the rig body here
            if (!PlayerActive && cam != null)
            {
                float d = TurnDelta();
                if (d != 0f)
                {
                    // walking player switched off for a moment (conversation, vending machine): turn its body
                    if (bodyScript != null && Body != null && cam.transform.IsChildOf(Body)) Body.rotation = Quaternion.Euler(0f, d, 0f) * Body.rotation;
                    else if (VRRig.Space != null) RotateAroundHead(VRRig.Space, d);
                }
            }
        }

        private static void RotateAroundHead(Transform t, float degrees)
        {
            if (Episode.TurnSeat(t, degrees)) return;
            Vector3 pivot = VRRig.Cam.transform.position;
            t.RotateAround(pivot, Vector3.up, degrees);
        }

#if EP1 || EP2
        // ---------------------------------------------------------------- FirstPersonAIO hooks

        private static Vector3 turnPivot;
        private static bool turnPending;

        public static void BeforePlayerUpdate(FirstPersonAIO p)
        {
            Player = p;
            Body = p.transform;
            BodyCam = p.playerCamera;
            bodyScript = p;
            playerFrame = Time.frameCount;
            if (!VRMod.Active) return;
            Vector3 follow = (Vector3)fFollow.GetValue(p);
            if (!Plugin.CfgMousePitch.Value)
            {
                p.targetAngles.x = 0f;
                follow.x = 0f;
            }
            float d = p.enableCameraMovement ? TurnDelta() : 0f;
            if (d != 0f)
            {
                p.targetAngles.y += d;
                follow.y += d;
                if (VRRig.Cam != null) { turnPivot = VRRig.Cam.transform.position; turnPending = true; }
            }
            fFollow.SetValue(p, follow);
        }

        public static void AfterPlayerUpdate(FirstPersonAIO p)
        {
            if (!VRMod.Active) return;
            Vector3 e = p.transform.eulerAngles;
            if (e.x != 0f || e.z != 0f) p.transform.rotation = Quaternion.Euler(0f, e.y, 0f);     // tipped by a collision
            if (turnPending && VRRig.Cam != null)
            {
                // the body turned around its centre: move it so the head stays where it was
                turnPending = false;
                Vector3 shift = turnPivot - VRRig.Cam.transform.position;
                shift.y = 0f;
                if (shift.sqrMagnitude > 1e-8f) MoveBody(p, shift, false);
            }
        }

#endif

        // ---------------------------------------------------------------- a steady view (FirstPersonAIO)

#if EP1 || EP2
        // The game lets Unity extrapolate the player's rigidbody between two physics steps (50 a second). Next to the side of a bed or a stair it pulls
        // the body down with 10 m/s and the floor stops it again: the guess is wrong by up to 20 cm in every frame, and the view shakes.
        // Here the body stays where physics puts it. The head joint glides between the last two steps, its height is evened out as well (stairs).
        private static Vector3 stepStart;      // where the body was before the last physics step
        private static Vector3 viewOffset;     // what is in the head joint's local position for this
        private static Transform viewBody;
        private static Transform jointOf;
        private static float jointY;
        private static float viewY;
        private static int viewFrame = -10;

        public static void FixedUpdate()
        {
            if (Player != null) stepStart = Player.transform.position;
        }

        public static void SteadyView()
        {
            FirstPersonAIO p = Player;
            if (p == null || p.head == null || p.head.parent == null || p.playerCamera != VRRig.Cam) return;
            if (jointOf != p.head) { jointOf = p.head; jointY = p.head.localPosition.y; viewOffset = Vector3.zero; }
            Vector3 body = p.transform.position, at = body;
            if (Plugin.CfgSteadyView.Value && PlayerActive)
            {
                Rigidbody rb = p.fps_Rigidbody;
                if (rb != null && rb.interpolation != RigidbodyInterpolation.None) rb.interpolation = RigidbodyInterpolation.None;
                if ((body - stepStart).sqrMagnitude > 0.25f) stepStart = body;      // put somewhere else by the game
                at = Vector3.Lerp(stepStart, body, Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime));
                if (viewBody != p.transform || Time.frameCount - viewFrame > 1 || Mathf.Abs(viewY - at.y) > 0.6f) viewY = at.y;
                else if (viewFrame != Time.frameCount) viewY = Mathf.Lerp(at.y, viewY, Mathf.Exp(-Time.deltaTime / 0.09f));
                viewBody = p.transform;
                viewFrame = Time.frameCount;
                at.y = viewY;
            }
            else if (p.fps_Rigidbody != null && p.fps_Rigidbody.interpolation == RigidbodyInterpolation.None) p.fps_Rigidbody.interpolation = RigidbodyInterpolation.Extrapolate;
            Vector3 local = p.head.parent.InverseTransformVector(at - body);
            // the eyes at the top of the body, lower when crouching: the game does this together with its head bob, which is off in VR
            CapsuleCollider cap = Body != null ? Body.GetComponent<CapsuleCollider>() : null;
            if (cap != null && p.snapHeadjointToCapsul) local.y += cap.height * 0.5f * p.head.localScale.y - jointY;
            p.head.localPosition += local - viewOffset;
            viewOffset = local;
        }
#endif

        // ---------------------------------------------------------------- room scale

        public static void LateUpdate()
        {
#if !(EP1 || EP2)
            if (Fpc != null) FpcRoomScale();
#else
#if XRSDK
            if (Fpc != null) { FpcRoomScale(); return; }
#endif
            if (!Plugin.CfgRoomScale.Value || !PlayerActive || Player == null) return;
            FirstPersonAIO p = Player;
            Camera cam = VRRig.Cam;
            if (cam == null || p.playerCamera != cam || p.head == null) return;
            if (cam.transform.parent != p.head) return;
            if (!p.playerCanMove || (bool)fController.GetValue(p)) return;
            if (Time.timeScale <= 0f) return;
            if (headJoint != p.head)
            {
                headJoint = p.head;
                headBase = headJoint.localPosition - viewOffset;
                haveHeadBase = true;
            }
            // where the head joint would be without our shift
            // (heights don't matter here)
            Vector3 basePos = headJoint.parent != null ? headJoint.parent.TransformPoint(headBase + viewOffset) : headBase;
            // where the head really is, not where a wall has stopped the view: the two would chase each other otherwise
            Vector3 headPos; Quaternion headRot;
            VRRig.HeadPose(out headPos, out headRot);
            Vector3 want = headPos - basePos;
            want.y = 0f;
            float dist = want.magnitude;
            float dead = Mathf.Max(0f, Plugin.CfgRoomScaleDeadzone.Value);
            if (dist <= dead + 0.001f) return;
            want *= (dist - dead) / dist;
            float maxStep = 3f * Mathf.Max(Time.unscaledDeltaTime, 1f / 90f);
            if (want.magnitude > maxStep) want = want.normalized * maxStep;
            MoveBody(p, want, true);
#endif
        }

#if EP1 || EP2
        // Moves the player's rigidbody (walls stop it). keepView: shift the head joint back so the view doesn't move.
        private static void MoveBody(FirstPersonAIO p, Vector3 delta, bool keepView)
        {
            Rigidbody rb = p.fps_Rigidbody;
            float len = delta.magnitude;
            if (len < 1e-5f) return;
            Vector3 dir = delta / len;
            float allowed = len;
            RaycastHit hit;
            if (rb != null && rb.SweepTest(dir, out hit, len + 0.02f, QueryTriggerInteraction.Ignore))
                allowed = Mathf.Max(0f, hit.distance - 0.02f);
            if (allowed <= 1e-5f) return;
            Vector3 moved = dir * allowed;
            p.transform.position += moved;
            stepStart += moved;
            if (rb != null) rb.position = p.transform.position;
            if (keepView && p.head != null) p.head.position -= moved;
        }
#endif

        public static void OnRecenter()
        {
#if EP1 || EP2
            if (haveHeadBase && headJoint != null) headJoint.localPosition = headBase + viewOffset;
#endif
            Episode.OnRecenter();
        }
    #if XRSDK
        // ---------------------------------------------------------------- Episodes 2-4: FirstPersonController (CharacterController)

        public static FirstPersonController Fpc;
        private static readonly FieldInfo fFpcCam = AccessTools.Field(typeof(FirstPersonController), "playerCamera");
        private static readonly FieldInfo fFpcCC = AccessTools.Field(typeof(FirstPersonController), "characterController");
        private static readonly FieldInfo fFpcRotZ = AccessTools.Field(typeof(FirstPersonController), "rotationZ");
        private static readonly FieldInfo fFpcBob = AccessTools.Field(typeof(FirstPersonController), "canUseHeadBop");
        private static readonly FieldInfo fFpcSway = AccessTools.Field(typeof(FirstPersonController), "canCameraSway");
        private static readonly FieldInfo fFpcZoom = AccessTools.Field(typeof(FirstPersonController), "canZoomIn");
        private static bool fpcLogged;

        private static bool FpcCanMove(FirstPersonController p)
        {
            return p.CanMove && Episode.FpcCanMove(p);
        }

        public static void BeforeFpcUpdate(FirstPersonController p)
        {
            Fpc = p;
            Body = p.transform;
            BodyCam = fFpcCam.GetValue(p) as Camera;
            bodyScript = p;
            playerFrame = Time.frameCount;
            if (!VRMod.Active) return;
            if (!fpcLogged)
            {
                fpcLogged = true;
                Plugin.Log.LogInfo("Player " + Plugin.Path(p.transform) + " (FirstPersonController), camera " + (BodyCam != null ? Plugin.Path(BodyCam.transform) : "none"));
            }
            // no head bob / camera roll / zoom: the headset owns the camera
            if (Plugin.CfgNoHeadBob.Value) { fFpcBob.SetValue(p, false); fFpcSway.SetValue(p, false); }
            fFpcZoom.SetValue(p, false);
            fFpcRotZ.SetValue(p, 0f);
            if (!Plugin.CfgMousePitch.Value) p.rotationX = 0f;

            float d = FpcCanMove(p) ? TurnDelta() : 0f;
            if (d != 0f && VRRig.Cam != null && BodyCam == VRRig.Cam)
            {
                // turn the body, then move it so the head stays where it was
                Vector3 pivot = VRRig.Cam.transform.position;
                p.transform.rotation = Quaternion.Euler(0f, d, 0f) * p.transform.rotation;
                Vector3 shift = pivot - VRRig.Cam.transform.position;
                shift.y = 0f;
                CharacterController cc = fFpcCC.GetValue(p) as CharacterController;
                if (cc != null && cc.enabled && shift.sqrMagnitude > 1e-8f) StepMove(cc, shift);
            }
        }

        // A sideways-only Move makes the controller forget it stands on the floor, and the game then ignores crouch and jump: press it down a little.
        private static void StepMove(CharacterController cc, Vector3 delta)
        {
            if (cc.isGrounded) delta.y = -0.02f;
            cc.Move(delta);
        }

        // room scale: the body follows the headset (CharacterController.Move = walls stop it); the view is kept in place
        private static void FpcRoomScale()
        {
            FirstPersonController p = Fpc;
            if (!Plugin.CfgRoomScale.Value || !PlayerActive || !FpcCanMove(p)) return;
            Camera cam = VRRig.Cam;
            if (cam == null || BodyCam != cam || cam.transform.parent == null) return;
            CharacterController cc = fFpcCC.GetValue(p) as CharacterController;
            if (cc == null || !cc.enabled) return;
            Transform sp = cam.transform.parent;
            Vector3 want = sp.TransformVector(VRRig.Shift + VRRig.TrackedHeadPosition());
            want.y = 0f;
            float dist = want.magnitude;
            float dead = Mathf.Max(0f, Plugin.CfgRoomScaleDeadzone.Value);
            if (dist <= dead + 0.001f) return;
            want *= (dist - dead) / dist;
            float maxStep = 3f * Mathf.Max(Time.unscaledDeltaTime, 1f / 90f);
            if (want.magnitude > maxStep) want = want.normalized * maxStep;
            Vector3 before = p.transform.position;
            StepMove(cc, want);
            Vector3 moved = p.transform.position - before;
            moved.y = 0f;
            if (moved.sqrMagnitude > 1e-10f) VRRig.Shift -= sp.InverseTransformVector(moved);
        }
#endif
    }
}
