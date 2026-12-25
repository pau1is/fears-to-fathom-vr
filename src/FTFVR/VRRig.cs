// Tracking space + hands.
//
// Unity's automatic camera tracking is switched off for the VR camera: it keeps a cached "base" pose and adds the
// headset to it, which breaks as soon as the game moves / re-parents cameras. Instead the camera's local pose is set
// here = (its original local position + headset position, headset rotation), last thing before rendering.
// The tracking space is "Stationary" (seated): re-centring puts the headset at the camera's spot, so the game's own
// eye height is kept and walking / leaning in the room moves the view from there (6DOF).
// The hands are placed under the camera's parent with the controllers' local poses, i.e. in the same space as the
// head, so they line up with the view whatever the game does with the player / camera.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if EP4
using interactableObjectUI = InteractableObjectUI;
#endif

namespace FTFVR
{
    internal static class VRRig
    {
        public static Camera Cam;            // the camera the headset currently drives
        public static Transform Space;       // its parent (tracking space origin), may be null = world
        public static Transform LeftHand, RightHand;
        public static Transform AimRight, AimLeft;
        private static GameObject root;
        private static LineRenderer laser;
        private static Material laserMat;
        private static float laserLength = 2f;
        private static Color laserColor = new Color(1f, 1f, 1f, 0.35f);
        private static Transform reticle;
        private static Material reticleMat;
        private static interactableObjectUI dotSource;
        private static UnityEngine.UI.Image dotImage;
        private static float nextDotFind;
        private static readonly System.Reflection.FieldInfo fDot = HarmonyLib.AccessTools.Field(typeof(interactableObjectUI), "dot");
        private static readonly Dictionary<int, Vector3> bases = new Dictionary<int, Vector3>();
        public static Vector3 Base;          // the current camera's original local position (head pose is added to it)
        public static Vector3 Shift;         // room-scale: how far (camera-parent space) the view is offset from Base while the body catches up

        // Seats and beds whose camera parent is tipped over (lying in bed): turns the tracking space upright again, keeping its heading.
        public static Quaternion Level = Quaternion.identity;
        public static Quaternion SpaceRot { get { return (Cam != null && Cam.transform.parent != null ? Cam.transform.parent.rotation : Quaternion.identity) * Level; } }

        private static void UpdateLevel(Transform space)
        {
            Level = Quaternion.identity;
#if EP1 || EP2
            // The walking player always stands upright. A physics step that hits furniture or a stair tips it for a moment, before the game's
            // script straightens it again: levelling that would tilt the whole view for one frame.
            if (space != null && Locomotion.Body != null && space.IsChildOf(Locomotion.Body)) return;
#endif
#if EP1
            const float slope = 3f;     // no cars here; the bed is tipped by 24 degrees
#else
            const float slope = 25f;    // cars on a slope keep their tilt
#endif
            if (space == null || Vector3.Angle(space.up, Vector3.up) < slope) return;
            Vector3 f = Vector3.ProjectOnPlane(space.forward, Vector3.up);
            if (f.sqrMagnitude < 0.05f) f = Vector3.ProjectOnPlane(space.forward.y > 0f ? -space.up : space.up, Vector3.up);
            if (f.sqrMagnitude < 1e-4f) return;
            Level = Quaternion.Inverse(space.rotation) * Quaternion.LookRotation(f, Vector3.up);
        }

        // Remember where the game put every camera before Unity / the headset moves it (called when a scene has loaded).
        public static void CaptureBases(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (GameObject go in scene.GetRootGameObjects())
                foreach (Camera c in go.GetComponentsInChildren<Camera>(true))
                {
                    if (c.targetTexture != null || c.transform.parent == null || bases.ContainsKey(c.GetInstanceID())) continue;
#if EP3
                    RealScale(c.transform);
#endif
                    bases[c.GetInstanceID()] = c.transform.localPosition;
                    if (!Track.Sim) XRDevice.DisableAutoXRCameraTracking(c, true);
                    Plugin.Log.LogInfo("Camera " + Plugin.Path(c.transform) + " tag " + c.tag + " base " + c.transform.localPosition.ToString("F2") + " pitch " + c.transform.localEulerAngles.x.ToString("F0")
                        + (c.gameObject.activeInHierarchy ? "" : " (inactive)"));
                }
        }

#if EP3
        // The seats of Episode 3 (bike, dad's car, sofa, computer chair) are scaled by 2. That doubles the distance between the eyes and every head
        // movement: the world looks like a toy. A node in between brings the camera back to 1:1, the seat and what else is on it stay as they are.
        private static void RealScale(Transform cam)
        {
            Transform seat = cam.parent;
            Vector3 k = seat.lossyScale;
            if (Mathf.Abs(k.x - 1f) < 0.02f || k.x < 0.01f || Mathf.Abs(k.y / k.x - 1f) > 0.01f || Mathf.Abs(k.z / k.x - 1f) > 0.01f) return;
            Transform node = new GameObject("FTFVR_Scale").transform;
            node.SetParent(seat, false);
            node.localScale = Vector3.one / k.x;
            Vector3 p = cam.localPosition * k.x, size = cam.localScale;
            Quaternion q = cam.localRotation;
            cam.SetParent(node, false);
            cam.localPosition = p; cam.localRotation = q; cam.localScale = size;
            Plugin.Log.LogInfo("Scale of " + Plugin.Path(seat) + " is " + k.x.ToString("F2") + ": camera set to 1:1");
        }
#endif

        public static Vector3 TrackedHeadPosition() { return Track.Pos(XRNode.Head); }

        public static void Init()
        {
            Application.onBeforeRender += OnBeforeRender;
        }

        public static void SetupTracking()
        {
#if XRSDK
            if (XRBoot.InputSub != null)
            {
                bool ok = XRBoot.InputSub.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
                Plugin.Log.LogInfo("Tracking origin: supported " + XRBoot.InputSub.GetSupportedTrackingOriginModes() + ", set Device " + ok
                    + " -> " + XRBoot.InputSub.GetTrackingOriginMode());
            }
#else
            XRDevice.SetTrackingSpaceType(TrackingSpaceType.Stationary);
#endif
            Recenter("start");
        }

        public static void Recenter(string why, bool keepHeight = false)
        {
            float y = Track.Pos(XRNode.Head).y;
            keepHeight &= y < -0.25f;
            Track.Height = keepHeight ? y : 0f;
            Track.Recentred();
            XRBoot.Recenter();
            Shift = Vector3.zero;
            Locomotion.OnRecenter();
            VRUI.ResetHud();
            Plugin.Log.LogInfo("Re-centred (" + why + (keepHeight ? ", ducking: height kept" : "") + ")");
        }

        public static void Update()
        {
            Camera c = PickCamera();
            if (c != Cam)
            {
                Cam = c;
                Shift = Vector3.zero;
                Plugin.Log.LogInfo("VR camera: " + (c != null ? Plugin.Path(c.transform) + " (fov " + c.fieldOfView.ToString("F0") + ", near " + c.nearClipPlane.ToString("F2") + ")" : "none"));
                if (c != null && Plugin.CfgDumpUI.Value)
                {
                    string own = "";
                    foreach (Component k in c.GetComponents<Component>()) if (k != null && !(k is Transform)) own += k.GetType().FullName + ((k is Behaviour && !((Behaviour)k).enabled) ? "(off)" : "") + " ";
                    Plugin.Log.LogInfo("  camera components: " + own);
                    foreach (Transform ch in c.GetComponentsInChildren<Transform>(true))
                    {
                        if (ch == c.transform) continue;
                        string comps = "";
                        foreach (Component k in ch.GetComponents<Component>()) if (k != null && !(k is Transform)) comps += k.GetType().Name + " ";
                        Plugin.Log.LogInfo("  camera child: " + (ch.gameObject.activeInHierarchy ? "" : "(inactive) ") + Plugin.Path(ch) + " L" + ch.gameObject.layer + " " + comps);
                    }
                    foreach (Canvas cv in Object.FindObjectsOfType<Canvas>())
                        if (cv.isRootCanvas) Plugin.Log.LogInfo("  canvas: " + Plugin.Path(cv.transform) + " " + cv.renderMode + " L" + cv.gameObject.layer);
                }
                if (c != null && c.nearClipPlane > 0.05f) c.nearClipPlane = 0.03f;
                if (c != null)
                {
                    if (Plugin.CfgMsaa.Value > 1) c.allowMSAA = true;
                    Plugin.Log.LogInfo("  rendering " + c.actualRenderingPath + ", MSAA allowed " + c.allowMSAA + ", HDR " + c.allowHDR + ", depth " + c.depth);
                    foreach (Camera o in Object.FindObjectsOfType<Camera>())
                        if (o != c && o.isActiveAndEnabled)
                            Plugin.Log.LogInfo("  other camera: " + Plugin.Path(o.transform) + " depth " + o.depth + " eye " + o.stereoTargetEye + " clear " + o.clearFlags + " mask " + o.cullingMask + (o.targetTexture != null ? " -> texture" : ""));
                }
            }
            if (Cam == null) return;
            EnsureOrigin(Cam);
            UpdateLevel(Cam.transform.parent);
            TakeOver(Cam);
            if (Cam.transform.parent != Space || root == null)
            {
                Space = Cam.transform.parent;
                Build();
                root.transform.SetParent(Space, false);
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Level;
                root.transform.localScale = Vector3.one;
            }
            UpdatePoses();
        }

        // A camera at the scene root (main menu) gets a parent: Unity's VR tracking moves the camera inside it, and
        // whatever the game wants to do with the camera is done to the parent instead (see Patches: main menu).
        private static void EnsureOrigin(Camera c)
        {
            if (c.transform.parent != null) return;
            GameObject o = new GameObject("FTFVR_Origin");
            Transform t = c.transform;
            o.transform.position = t.position;
            o.transform.rotation = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            o.transform.SetParent(null, true);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(o, c.gameObject.scene);
            XRDevice.DisableAutoXRCameraTracking(c, true);
            t.SetParent(o.transform, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            bases[c.GetInstanceID()] = Vector3.zero;
            Plugin.Log.LogInfo("VR camera " + c.name + " had no parent: added " + o.name + " at " + o.transform.position.ToString("F2"));
        }

        private static void TakeOver(Camera c)
        {
            int id = c.GetInstanceID();
            Vector3 b;
            if (!bases.TryGetValue(id, out b))
            {
                // Unity's auto tracking has already added the headset to the camera: take it out again
                b = Track.Sim ? c.transform.localPosition : c.transform.localPosition - Track.Pos(XRNode.Head);
                bases[id] = b;
                XRDevice.DisableAutoXRCameraTracking(c, true);
                Plugin.Log.LogInfo("Head tracking of " + Plugin.Path(c.transform) + " taken over, base " + b.ToString("F2"));
            }
            Base = b;
            if (root != null) { root.transform.localPosition = b + Shift; root.transform.localRotation = Level; }
        }

        // camera (and UI camera) = base + headset pose. Called several times per frame, last in onBeforeRender.
        public static void ApplyHead()
        {
            if (Cam == null || !bases.ContainsKey(Cam.GetInstanceID())) return;
            Vector3 p = Base + Shift + Level * Track.Pos(XRNode.Head);
            Quaternion r = Level * Track.Rot(XRNode.Head);
            Transform t = Cam.transform;
            if (root != null && root.transform.parent == t.parent) root.transform.localPosition = Base + Shift;
            t.localPosition = p;
            t.localRotation = r;
            Vector3 stop;
            if (HeadBlocked(t.position, out stop))
            {
                t.position = stop;
                p = t.localPosition;
            }
            Camera ui = VRUI.UICam;
            if (ui != null && ui.transform.parent == t.parent)
            {
                ui.transform.localPosition = p;
                ui.transform.localRotation = r;
            }
        }

        private static Camera PickCamera()
        {
#if EP4
            if (ZombieVR.On) return ZombieVR.Cam;
#endif
            Camera m = Camera.main;
            if (m != null && m.isActiveAndEnabled && m.targetTexture == null && m.stereoTargetEye != StereoTargetEyeMask.None) return m;
            // the game sometimes renders through a camera that isn't tagged MainCamera: take the deepest enabled stereo one
            Camera best = null;
            foreach (Camera c in Camera.allCameras)
            {
                if (c.targetTexture != null || c.stereoTargetEye == StereoTargetEyeMask.None || c == VRUI.UICam) continue;
                bool tagged = c.CompareTag("MainCamera"), bestTagged = best != null && best.CompareTag("MainCamera");
                if (best == null || (tagged && !bestTagged) || (tagged == bestTagged && c.depth > best.depth)) best = c;
            }
            return best;
        }

        private static void Build()
        {
            if (root != null) return;
            root = new GameObject("FTFVR_Hands");
            Object.DontDestroyOnLoad(root);
            LeftHand = MakeHand("FTFVR_LeftHand", true);
            RightHand = MakeHand("FTFVR_RightHand", false);
            AimLeft = MakeAim(LeftHand);
            AimRight = MakeAim(RightHand);

            GameObject l = new GameObject("FTFVR_Laser");
            l.transform.SetParent(AimRight, false);
            laser = l.AddComponent<LineRenderer>();
            laser.useWorldSpace = true;
            laser.positionCount = 2;
            laser.startWidth = 0.004f;
            laser.endWidth = 0.002f;
            laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            laser.receiveShadows = false;
            Shader s = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            laserMat = new Material(s);
            laserMat.color = laserColor;
            laser.material = laserMat;
            laser.startColor = laserColor;
            laser.endColor = new Color(laserColor.r, laserColor.g, laserColor.b, 0f);

            GameObject rt = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rt.name = "FTFVR_Reticle";
            Object.Destroy(rt.GetComponent<Collider>());
            rt.transform.SetParent(root.transform, false);
            Renderer rr = rt.GetComponent<Renderer>();
            rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rr.receiveShadows = false;
            reticleMat = new Material(Shader.Find("Hidden/Internal-Colored"));
            reticleMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            reticleMat.SetInt("_ZWrite", 0);
            reticleMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            reticleMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            reticleMat.renderQueue = 4000;
            rr.material = reticleMat;
            reticle = rt.transform;
        }

        private static Transform MakeHand(string name, bool left)
        {
            GameObject h = new GameObject(name);
            h.transform.SetParent(root.transform, false);
            // a small stand-in "controller" so you can see where your hands are
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Model";
            Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(h.transform, false);
            body.transform.localScale = new Vector3(0.035f, 0.025f, 0.10f);
            body.transform.localPosition = new Vector3(0f, -0.01f, -0.02f);
            Renderer r = body.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.material.color = left ? new Color(0.25f, 0.3f, 0.4f) : new Color(0.4f, 0.3f, 0.25f);
            return h.transform;
        }

        private static Transform MakeAim(Transform hand)
        {
            GameObject a = new GameObject("Aim");
            a.transform.SetParent(hand, false);
            return a.transform;
        }

        private static void UpdatePoses()
        {
            if (root == null) return;
            Place(LeftHand, XRNode.LeftHand, VRControllers.Left.Connected);
            Place(RightHand, XRNode.RightHand, VRControllers.Right.Connected);
            Quaternion aim = Quaternion.Euler(Plugin.CfgAimPitch.Value, 0f, 0f);
            AimLeft.localRotation = aim;
            AimRight.localRotation = aim;
            bool show = Plugin.CfgShowHands.Value;
            bool holding = Plugin.CfgItemsInHand.Value && HeldItems.Holding;
            Transform itemHand = holding ? HeldItems.Hand : null;
#if EP4
            bool leftFree = !Plugin.CfgItemsInHand.Value || !HeldItems.HandBusy(true), rightFree = !Plugin.CfgItemsInHand.Value || !HeldItems.HandBusy(false);
            SetVisible(LeftHand, show && VRControllers.Left.Connected && leftFree && !Scoped);
            SetVisible(RightHand, show && VRControllers.Right.Connected && rightFree && !Scoped && !ZombieVR.GunShown);
#else
            SetVisible(LeftHand, show && VRControllers.Left.Connected && itemHand != LeftHand);
            SetVisible(RightHand, show && VRControllers.Right.Connected && itemHand != RightHand);
#endif
            if (laser != null)
            {
                laser.enabled = Plugin.CfgLaser.Value && VRControllers.Right.Connected && Cam != null && !Scoped && !VRNav.HasTarget;
                float len = laserLength;
                if (laser.enabled)
                {
                    Vector3 o = AimRight.position, d = AimRight.forward;
                    RaycastHit hit;
#if EP4
                    if (ZombieVR.Sight(out o, out d)) len = 25f; else { o = AimRight.position; d = AimRight.forward; }
#endif
                    Ray past = VRAim.PastBody(new Ray(o, d));
                    if (Physics.Raycast(past, out hit, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) len = Vector3.Distance(o, hit.point);
                    float ui = VRUI.HoverDistance;
                    if (ui > 0f && ui < len) len = ui;
                    laser.SetPosition(0, o);
                    laser.SetPosition(1, o + d * len);
                }
                // the game's crosshair dot lights up when it can use what you point at: show that on the ray
                bool active = GameSaysInteractable();
                Color c = active ? new Color(1f, 0.85f, 0.3f, 0.9f) : laserColor;
                laser.startColor = c;
                laser.endColor = new Color(c.r, c.g, c.b, active ? 0.6f : 0f);
                if (reticle != null)
                {
                    bool showRet = laser.enabled && (active || (Plugin.CfgSurfaceDot.Value && len < laserLength - 0.01f));
                    if (reticle.gameObject.activeSelf != showRet) reticle.gameObject.SetActive(showRet);
                    if (showRet)
                    {
                        // the game's ray has no length limit: put the dot on the real hit, not at the end of the short laser
                        float rd = len;
                        RaycastHit far;
                        if (active && Physics.Raycast(VRAim.PastBody(VRAim.Current), out far, 100f)) rd = Vector3.Distance(AimRight.position, far.point);
                        float ui = VRUI.HoverDistance;
                        if (ui > 0f && ui < rd) rd = ui;
                        reticle.position = AimRight.position + AimRight.forward * Mathf.Max(0.02f, rd - 0.01f);
                        float sz = (active ? 0.018f : 0.010f) * Mathf.Clamp(rd, 0.5f, 6f);
                        reticle.localScale = Vector3.one * sz / NonZero(root.transform.lossyScale.x);
                        reticleMat.color = active ? new Color(1f, 0.85f, 0.3f, 0.95f) : new Color(1f, 1f, 1f, 0.6f);
                    }
                }
            }
        }

        // Sweeps a head-sized sphere from the player's body up to the headset; a wall / door in between stops the view there.
        private static float nextBlockLog, nextInsideLog;
        private static bool HeadBlocked(Vector3 head, out Vector3 stop)
        {
            stop = head;
            if (!Plugin.CfgStopAtWalls.Value || !Locomotion.PlayerActive) return false;
            if (Locomotion.BodyCam != Cam || Locomotion.Body == null) return false;
            Transform body = Locomotion.Body;
            Vector3 up = body.up;
            Vector3 bottom = body.position + up * 0.3f, top = body.position + up * 1.4f;
            CapsuleCollider cap = body.GetComponent<CapsuleCollider>();
            CharacterController chc = body.GetComponent<CharacterController>();
            if (cap != null || chc != null)
            {
                Vector3 center = cap != null ? cap.center : chc.center;
                float height = cap != null ? cap.height : chc.height, capR = cap != null ? cap.radius : chc.radius;
                Vector3 c = body.TransformPoint(center);
                float half = Mathf.Max(0f, height * 0.5f * body.lossyScale.y - capR);
                bottom = c - up * half;
                top = c + up * half;
            }
            Vector3 seg = top - bottom;
            float k = seg.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(head - bottom, seg) / seg.sqrMagnitude) : 0f;
            Vector3 s = bottom + seg * k;
            Vector3 d = head - s;
            float dist = d.magnitude;
            if (dist < 0.01f) return false;
            Vector3 dir = d / dist;
            float radius = Mathf.Clamp(Plugin.CfgHeadRadius.Value, 0.02f, 0.4f);
            float best = float.MaxValue;
            Collider bestCol = null;
            foreach (RaycastHit hit in Physics.SphereCastAll(s, radius, dir, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.distance <= 0f) continue;
                Transform ht = hit.collider.transform;
                if (ht.IsChildOf(body) || (root != null && ht.IsChildOf(root.transform))) continue;
                Rigidbody rb = hit.collider.attachedRigidbody;
                if (rb != null && !rb.isKinematic && rb.mass < 5f) continue;   // small loose props don't stop the head
                if (hit.distance < best) { best = hit.distance; bestCol = hit.collider; }
            }
            if (bestCol == null)
            {
                // diagnostics: the head is inside something the sweep didn't stop at
                if (Time.unscaledTime >= nextInsideLog)
                {
                    foreach (Collider c in Physics.OverlapSphere(head, 0.05f, ~0, QueryTriggerInteraction.Collide))
                    {
                        if (c == null || c.transform.IsChildOf(body) || (root != null && c.transform.IsChildOf(root.transform))) continue;
                        nextInsideLog = Time.unscaledTime + 2f;
                        Rigidbody rb = c.attachedRigidbody;
                        Plugin.Log.LogInfo("Head inside " + Plugin.Path(c.transform) + " (" + c.GetType().Name + ", layer " + c.gameObject.layer + (c.isTrigger ? ", trigger" : "")
                            + (rb != null ? ", rigidbody " + rb.mass.ToString("F1") + " kg" + (rb.isKinematic ? " kinematic" : "") : "") + "), sweep from body " + dist.ToString("F2") + " m");
                        break;
                    }
                }
                return false;
            }
            stop = s + dir * best;
            if (Time.unscaledTime >= nextBlockLog)
            {
                nextBlockLog = Time.unscaledTime + 3f;
                Plugin.Log.LogInfo("Head stopped by " + Plugin.Path(bestCol.transform) + " (" + (dist - best).ToString("F2") + " m)");
            }
            return true;
        }

#if EP4
        private static bool Scoped { get { return VRScope.Active; } }
#else
        private const bool Scoped = false;
#endif

        private static float NonZero(float v) { return Mathf.Abs(v) < 1e-6f ? 1f : v; }

        private static bool dotOn;
        private static bool GameSaysInteractable() { return dotOn; }

        // called in LateUpdate after the game's scripts set their crosshair dot, before the mod hides it
        public static void CaptureGameDot()
        {
            if (dotSource == null && Time.unscaledTime >= nextDotFind)
            {
                nextDotFind = Time.unscaledTime + 1f;
                dotSource = Object.FindObjectOfType<interactableObjectUI>();
                dotImage = dotSource != null && fDot != null ? fDot.GetValue(dotSource) as UnityEngine.UI.Image : null;
            }
            dotOn = dotSource != null && dotSource.isActiveAndEnabled && dotImage != null && dotImage.enabled;
        }

        private static void SetVisible(Transform hand, bool v)
        {
            Transform m = hand.Find("Model");
            if (m != null && m.gameObject.activeSelf != v) m.gameObject.SetActive(v);
        }

        private static void Place(Transform hand, XRNode node, bool connected)
        {
            if (!connected) return;
            hand.localPosition = Track.Pos(node);
            hand.localRotation = Track.Rot(node);
        }

        // late pose update right before rendering = less lag of the hands
        private static void OnBeforeRender()
        {
            try
            {
                if (!VRMod.Active) return;
                ApplyHead();
                UpdatePoses();
#if EP4
                VRScope.Place();
                ZombieVR.Place();
#endif
            }
            catch (System.Exception) { }
        }

        // headset pose in world space straight from tracking
        public static bool HeadPose(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero; rot = Quaternion.identity;
            if (Cam == null) return false;
            Transform space = Cam.transform.parent;
            Vector3 lp = Base + Shift + Level * Track.Pos(XRNode.Head);
            Quaternion lr = Level * Track.Rot(XRNode.Head);
            pos = space != null ? space.TransformPoint(lp) : lp;
            rot = space != null ? space.rotation * lr : lr;
            return true;
        }

        public static string Describe()
        {
            if (Cam == null) return "Rig: no camera";
            Vector3 hp; Quaternion hr;
            HeadPose(out hp, out hr);
            Transform t = Cam.transform;
            return "Rig: cam " + Plugin.Path(t) + " world " + t.position.ToString("F2") + " local " + t.localPosition.ToString("F2")
                + " fwd " + t.forward.ToString("F2") + " | tracked head " + Track.Pos(XRNode.Head).ToString("F2")
                + " -> world " + hp.ToString("F2") + " fwd " + (hr * Vector3.forward).ToString("F2")
                + " | R hand " + (RightHand != null ? RightHand.position.ToString("F2") : "-") + " conn " + VRControllers.Right.Connected
                + " laser " + (laser != null && laser.enabled) + " | " + VRUI.Describe();
        }

        public static void SetLaserLength(float l) { laserLength = Mathf.Max(0.05f, l); }
    }
}
