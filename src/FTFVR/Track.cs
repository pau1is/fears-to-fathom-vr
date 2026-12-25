// Headset / controller poses. Normally straight from Unity's tracking. With "-vrsim" on the command line (development only) there is
// no headset at all: the mod runs its VR code on the flat screen and takes poses and buttons from BepInEx/vrsim.txt, one command per line:
//   head x y z pitch yaw | left x y z pitch yaw | right x y z pitch yaw | btn A 1 | lstick x y | rstick x y | scene Name | shot file.png
//   find Name (list objects) | look Name | aim Name (turn head / right hand to it) | goto Name metres (move the player there) | set Type.field value
//   call Type.Method (static or on the first object found) | log text
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace FTFVR
{
    // the game's own code (Assembly-CSharp)
    internal static class GameCode
    {
#if EP3
        // the menus and the crosshair are still Episode 2's, in a library of their own
        public static readonly Assembly[] Assemblies = { typeof(FirstPersonController).Assembly, typeof(mainMenuManager).Assembly };
#elif EP4
        public static readonly Assembly[] Assemblies = { typeof(FirstPersonController).Assembly };
#else
        public static readonly Assembly[] Assemblies = { typeof(FirstPersonAIO).Assembly };
#endif
        public static Type Find(string name)
        {
            foreach (Assembly a in Assemblies) { Type t = a.GetType(name); if (t != null) return t; }
            return null;
        }
    }

    internal static class Track
    {
        public static readonly bool Sim = HasArg("-vrsim");

        private static readonly Dictionary<XRNode, Vector3> simPos = new Dictionary<XRNode, Vector3>
        {
            { XRNode.Head, Vector3.zero }, { XRNode.LeftHand, new Vector3(-0.2f, -0.3f, 0.35f) }, { XRNode.RightHand, new Vector3(0.2f, -0.3f, 0.35f) },
        };
        private static readonly Dictionary<XRNode, Quaternion> simRot = new Dictionary<XRNode, Quaternion>();
        public static readonly HashSet<VRButton> SimButtons = new HashSet<VRButton>();
        public static Vector2 SimLeft, SimRight;
        private static float nextRead;
        private static GameObject lastRig;
        private static string file;

        public static bool HasArg(string name)
        {
            foreach (string a in Environment.GetCommandLineArgs()) if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static float Height;           // the view was re-centred this far below the standing height (kneeling)
        private static Vector3 simOrigin;
        public static void Recentred() { if (Sim) simOrigin = simPos[XRNode.Head]; }

        // Meta's runtime: re-centring is done here, and the controllers get the zero pose they have in SteamVR
        // (pitched up 39.4 degrees, see SteamVR's rendermodels/oculus_quest_plus_controller_right json; origin 5.5 cm further ahead).
        private static Vector3 origin;
        private static Quaternion originYaw = Quaternion.identity;
        private static readonly Quaternion metaTilt = Quaternion.Euler(-39.4f, 0f, 0f);

        public static void SoftRecenter()
        {
            origin = MetaPos(XRNode.Head);
            Vector3 f = MetaRot(XRNode.Head) * Vector3.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.01f) originYaw = Quaternion.LookRotation(f);
        }

        private static Quaternion MetaRot(XRNode n)
        {
            Quaternion q = InputTracking.GetLocalRotation(n);
            return n == XRNode.LeftHand || n == XRNode.RightHand ? q * metaTilt : q;
        }

        private static Vector3 MetaPos(XRNode n)
        {
            Vector3 p = InputTracking.GetLocalPosition(n);
            return n == XRNode.LeftHand || n == XRNode.RightHand ? p + MetaRot(n) * new Vector3(0f, 0f, 0.055f) : p;
        }

        public static Vector3 Pos(XRNode n)
        {
            Vector3 up = new Vector3(0f, Height, 0f);
            if (XRBoot.Meta) return Quaternion.Inverse(originYaw) * (MetaPos(n) - origin) + up;
            if (!Sim) return InputTracking.GetLocalPosition(n) + up;
            Vector3 v;
            return (simPos.TryGetValue(n, out v) ? v : Vector3.zero) - simOrigin + up;
        }

        public static Quaternion Rot(XRNode n)
        {
            if (XRBoot.Meta) return Quaternion.Inverse(originYaw) * MetaRot(n);
            if (!Sim) return InputTracking.GetLocalRotation(n);
            Quaternion q;
            return simRot.TryGetValue(n, out q) ? q : Quaternion.identity;
        }

        public static void UpdateSim()
        {
            if (hidden != null) { hidden.cullingMask = hiddenMask; hidden = null; }
            if (!Sim || Time.unscaledTime < nextRead) return;
            nextRead = Time.unscaledTime + 0.05f;
            if (file == null) file = Path.Combine(BepInEx.Paths.BepInExRootPath, "vrsim.txt");
            if (!File.Exists(file)) return;
            string[] lines;
            try { lines = File.ReadAllLines(file); File.Delete(file); }
            catch (IOException) { return; }   // still being written
            foreach (string l in lines)
            {
                try { Run(l.Trim()); }
                catch (Exception e) { Plugin.Log.LogError("SIM " + l + ": " + e); }
            }
        }

        private static RenderTexture eye;
        private static int eyeW, eyeH;
        private static float eyeScale = 1f;
        private static RenderTexture NewEye(float scale)
        {
            return new RenderTexture((int)(eyeW * scale), (int)(eyeH * scale), 24, RenderTextureFormat.DefaultHDR) { antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing) };
        }
        private static Camera hidden;
        private static int hiddenMask;
        private static string perfName;
        private static float perfEnd;
        private static readonly List<Vector4> steady = new List<Vector4>();
        private static string steadyName;
        private static float steadyEnd, steadyTurn;
        private static Quaternion steadyRot;
        private static void Steady()
        {
            Vector3 c = VRRig.Cam.transform.position;
            Quaternion q = VRRig.Cam.transform.rotation;
            if (steady.Count > 0) steadyTurn = Mathf.Max(steadyTurn, Quaternion.Angle(q, steadyRot)); else steadyTurn = 0f;
            steadyRot = q;
            steady.Add(new Vector4(c.x, c.y, c.z, Time.deltaTime));
            if (Time.realtimeSinceStartup < steadyEnd) return;
            steadyEnd = 0f;
            float max = 0f, sum = 0f, maxY = 0f; int back = 0;
            for (int i = 2; i < steady.Count; i++)
            {
                Vector3 a = steady[i - 1] - steady[i - 2], b = steady[i] - steady[i - 1];
                Vector3 j = b - a * (steady[i].w / Mathf.Max(1e-4f, steady[i - 1].w));
                sum += j.magnitude; max = Mathf.Max(max, j.magnitude); maxY = Mathf.Max(maxY, Mathf.Abs(j.y));
                if (a.y * b.y < 0f && Mathf.Abs(j.y) > 0.003f) back++;
            }
            Plugin.Log.LogInfo("STEADY " + steadyName + ": jerk avg " + (sum / Mathf.Max(1, steady.Count - 2) * 1000f).ToString("F1") + " mm, max " + (max * 1000f).ToString("F0") + " mm, max height " + (maxY * 1000f).ToString("F0")
                + " mm, max turn " + steadyTurn.ToString("F1") + " deg, up-down flips " + back + " in " + steady.Count + " frames, moved " + ((Vector3)(steady[steady.Count - 1] - steady[0])).ToString("F2"));
        }
        private static readonly List<float> perf = new List<float>();
        private static readonly List<Component> switched = new List<Component>();

        // development: the load of two eyes without a headset, and frame times
        public static void AfterFrame()
        {
            if (!Sim) return;
            if (steadyEnd > 0f && VRRig.Cam != null) Steady();
            if (eye != null && VRRig.Cam != null)
            {
#if EP4
                Perf.Frame(Time.unscaledDeltaTime * 1000f, 1000f / 72f);
                if (eyeScale != Perf.Scale || eye.antiAliasing != Mathf.Max(1, QualitySettings.antiAliasing)) { eyeScale = Perf.Scale; eye.Release(); eye = NewEye(eyeScale); }
#endif
                Camera c = VRRig.Cam;
                for (int i = 0; i < 2; i++) { c.targetTexture = eye; c.Render(); }
                c.targetTexture = null;
                hidden = c; hiddenMask = c.cullingMask; c.cullingMask = 0;   // the window itself stays empty: only the two eyes count
            }
            if (perfName == null) return;
            perf.Add(Time.unscaledDeltaTime * 1000f);
            if (Time.realtimeSinceStartup < perfEnd) return;
            perf.RemoveRange(0, Mathf.Min(3, perf.Count - 1));
            perf.Sort();
            float sum = 0f;
            foreach (float f in perf) sum += f;
            Plugin.Log.LogInfo("PERF " + perfName + ": median " + perf[perf.Count / 2].ToString("F1") + " ms, avg " + (sum / perf.Count).ToString("F1") + ", 95% " + perf[perf.Count * 95 / 100].ToString("F1") + " (" + perf.Count + " frames)");
            perfName = null;
        }

        private static void Run(string line)
        {
            if (line == "") return;
            string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Plugin.Log.LogInfo("SIM> " + line);
            switch (p[0])
            {
                case "head": Pose(XRNode.Head, p); break;
                case "left": Pose(XRNode.LeftHand, p); break;
                case "right": Pose(XRNode.RightHand, p); break;
                case "lstick": SimLeft = new Vector2(F(p[1]), F(p[2])); break;
                case "rstick": SimRight = new Vector2(F(p[1]), F(p[2])); break;
                case "btn":
                    VRButton b = (VRButton)Enum.Parse(typeof(VRButton), p[1], true);
                    if (p[2] == "1") SimButtons.Add(b); else SimButtons.Remove(b);
                    break;
                case "scene": SceneManager.LoadScene(line.Substring(6)); break;
                case "shot": Shot(line.Substring(5)); break;
                case "call": Call(p[1]); break;
                case "find":
                    foreach (Transform t in Named(line.Substring(5))) Plugin.Log.LogInfo("SIM = " + Plugin.Path(t) + " at " + Middle(t) + " rot " + t.eulerAngles + " local " + t.localEulerAngles + (t.gameObject.activeInHierarchy ? "" : " (inactive)") + " tag " + t.tag + (t.GetComponent<Collider>() != null ? " collider" : ""));
                    break;
                case "look": simRot[XRNode.Head] = Quaternion.Inverse(SpaceNow()) * Quaternion.LookRotation(Middle(One(line.Substring(5))) - VRRig.Cam.transform.position); break;
                case "aim":
                    Quaternion want = Quaternion.LookRotation(Middle(One(line.Substring(4))) - VRRig.AimRight.position);
                    Quaternion aim = Quaternion.Inverse(VRRig.RightHand.rotation) * VRRig.AimRight.rotation;
                    simRot[XRNode.RightHand] = Quaternion.Inverse(SpaceNow()) * want * Quaternion.Inverse(aim);
                    break;
                case "goto":
                    int cut = line.LastIndexOf(' ');
                    Go(One(line.Substring(5, cut - 5)), F(line.Substring(cut + 1)));
                    break;
                case "comps":
                    foreach (Component k in One(line.Substring(6)).GetComponents<Component>())
                    {
                        Rigidbody rb = k as Rigidbody;
                        Plugin.Log.LogInfo("SIM = " + k.GetType().Name + (rb != null ? " kinematic " + rb.isKinematic + " " + rb.constraints + " " + rb.interpolation : ""));
                    }
                    break;
#if EP4
                case "nointerp": GameManager.instance.rVController.rigidbody.interpolation = RigidbodyInterpolation.None; break;
#endif
                case "rig":     // rig Type [n]: switch from the walking player to the seat that has this script
                    int nth = p.Length > 2 ? int.Parse(p[2]) : 0;
                    foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(GameCode.Find(p[1])))
                    {
                        Component rc = (Component)o;
                        if (!rc.gameObject.scene.IsValid() || nth-- > 0) continue;
                        if (Episode.Walker != null) Episode.Walker.SetActive(false);
                        if (lastRig != null) lastRig.SetActive(false);
                        lastRig = rc.transform.parent != null ? rc.transform.parent.gameObject : rc.gameObject;
                        for (Transform t = rc.transform; t != null; t = t.parent) t.gameObject.SetActive(true);
                        Plugin.Log.LogInfo("SIM = " + Plugin.Path(rc.transform));
                        break;
                    }
                    break;
#if EP4
                case "talk":
                    GameManager.instance.isConversing = true;
                    GameManager.instance.uIManager.StartDialogue(p[1]);
                    break;
#endif
                case "ray":
                    foreach (RaycastHit rh in Physics.RaycastAll(VRRig.AimRight.position, VRRig.AimRight.forward, 5f))
                        Plugin.Log.LogInfo("SIM = " + rh.distance.ToString("F2") + " " + Plugin.Path(rh.collider.transform) + " tag " + rh.collider.tag + " trigger " + rh.collider.isTrigger + " layer " + rh.collider.gameObject.layer);
                    break;
                case "layer":  // layer n Object
                    One(line.Substring(line.IndexOf(' ', 6) + 1)).gameObject.layer = int.Parse(p[1]);
                    break;
                case "eyes":   // eyes w h : also draw the view twice at this size every frame, like a headset does (0 0 = stop)
                    if (eye != null) eye.Release();
                    int ew = int.Parse(p[1]);
                    eyeW = ew; eyeH = int.Parse(p[2]); eyeScale = 1f;
                    eye = ew > 0 ? NewEye(1f) : null;
                    QualitySettings.vSyncCount = ew > 0 ? 0 : 1;
                    Application.targetFrameRate = -1;
                    break;
#if EP1
                case "player":
                    FirstPersonAIO pa = Locomotion.Player;
                    Plugin.Log.LogInfo("SIM = player y " + pa.transform.position.y.ToString("F3") + " eyes " + VRRig.Cam.transform.position.y.ToString("F3") + " crouching " + AccessTools.Field(typeof(FirstPersonAIO), "isCrouching").GetValue(pa) + " capsule " + pa.GetComponent<CapsuleCollider>().height + " center " + pa.GetComponent<CapsuleCollider>().center.y + " constraints " + (int)pa.fps_Rigidbody.constraints
                        + " useCrouch " + pa._crouchModifiers.useCrouch + " toggle " + pa._crouchModifiers.toggleCrouch + " key " + pa._crouchModifiers.crouchKey + " canJump " + pa.canJump + " joint " + pa.head.localPosition.ToString("F2") + " snapHead " + AccessTools.Field(typeof(FirstPersonAIO), "snapHeadjointToCapsul").GetValue(pa) + " grounded " + pa.IsGrounded);
                    break;
#endif
                case "steady": // steady seconds name : how much the view jerks (change of its speed from frame to frame)
                    steadyName = line.Substring(line.IndexOf(' ', 7) + 1); steadyEnd = Time.realtimeSinceStartup + F(p[1]); steady.Clear();
                    break;
                case "perf":   // perf seconds name : average frame time
                    perfName = line.Substring(line.IndexOf(' ', 5) + 1); perfEnd = Time.realtimeSinceStartup + F(p[1]); perf.Clear();
                    break;
                case "onoff":  // onoff 0|1 Type : every component of this type
                    int changed = 0;
                    foreach (Component k in Resources.FindObjectsOfTypeAll<Component>())
                    {
                        if (k == null || !k.gameObject.scene.IsValid() || k.GetType().Name != p[2]) continue;
                        Behaviour kb = k as Behaviour; Renderer kr = k as Renderer;
                        if (p[1] == "0")
                        {
                            if (kb != null && kb.enabled) { kb.enabled = false; switched.Add(k); changed++; }
                            else if (kr != null && kr.enabled) { kr.enabled = false; switched.Add(k); changed++; }
                        }
                        else if (switched.Remove(k)) { if (kb != null) kb.enabled = true; else kr.enabled = true; changed++; }
                    }
                    Plugin.Log.LogInfo("SIM = " + p[2] + ": " + changed + " switched");
                    break;
                case "enable": // enable Type 0|1 : a component of the game
                    ((Behaviour)InScene(GameCode.Find(p[1]))).enabled = p[2] == "1";
                    break;
                case "prop":   // prop Type name value : a static property of a UnityEngine class
                    PropertyInfo pi = typeof(QualitySettings).Assembly.GetType("UnityEngine." + p[1]).GetProperty(p[2]);
                    Plugin.Log.LogInfo("SIM = " + p[2] + " was " + pi.GetValue(null, null));
                    if (p.Length > 3) pi.SetValue(null, pi.PropertyType.IsEnum ? Enum.Parse(pi.PropertyType, p[3]) : Convert.ChangeType(p[3], pi.PropertyType, CultureInfo.InvariantCulture), null);
                    break;
                case "camset": // camset property value : of the player's camera
                    PropertyInfo ci = typeof(Camera).GetProperty(p[1]);
                    Plugin.Log.LogInfo("SIM = " + p[1] + " was " + ci.GetValue(VRRig.Cam, null));
                    if (p.Length > 2) ci.SetValue(VRRig.Cam, ci.PropertyType.IsEnum ? Enum.Parse(ci.PropertyType, p[2]) : Convert.ChangeType(p[2], ci.PropertyType, CultureInfo.InvariantCulture), null);
                    break;
                case "fx":     // fx [layer AA mode | effect name 0/1] : image effects of the player's camera
                    var layer = VRRig.Cam.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>();
                    if (p.Length == 2) layer.antialiasingMode = (UnityEngine.Rendering.PostProcessing.PostProcessLayer.Antialiasing)int.Parse(p[1]);
                    foreach (var vol in UnityEngine.Object.FindObjectsOfType<UnityEngine.Rendering.PostProcessing.PostProcessVolume>())
                    {
                        if (vol.sharedProfile == null) continue;
                        string se = "";
                        foreach (var st1 in vol.sharedProfile.settings)
                        {
                            if (p.Length == 3 && st1.GetType().Name == p[1]) st1.active = p[2] == "1";
                            se += " " + st1.GetType().Name + (st1.active && st1.enabled.value ? "" : "(off)");
                            var ao = st1 as UnityEngine.Rendering.PostProcessing.AmbientOcclusion;
                            if (ao != null) se += "[" + ao.mode.value + " " + ao.quality.value + " " + ao.ambientOnly.value + " intensity " + ao.intensity.value + "]";
                            var ssr = st1 as UnityEngine.Rendering.PostProcessing.ScreenSpaceReflections;
                            if (ssr != null) se += "[" + ssr.preset.value + "]";
                        }
                        Plugin.Log.LogInfo("SIM = volume " + Plugin.Path(vol.transform) + " global " + vol.isGlobal + " weight " + vol.weight + " layer " + vol.gameObject.layer + ":" + se);
                    }
                    Plugin.Log.LogInfo("SIM = layer AA " + layer.antialiasingMode + " smaa " + layer.subpixelMorphologicalAntialiasing.quality + " mask " + layer.volumeLayer.value + " fog " + layer.fog.enabled);
                    break;
#if EP4
                case "terrain": // terrain [property value]
                    foreach (Terrain te in UnityEngine.Object.FindObjectsOfType<Terrain>())
                    {
                        if (p.Length < 3)
                        {
                            TerrainData td = te.terrainData;
                            Plugin.Log.LogInfo("SIM = terrain " + Plugin.Path(te.transform) + " at " + te.transform.position + " size " + td.size + " heightmap " + td.heightmapResolution + " pixelError " + te.heightmapPixelError + " instanced " + te.drawInstanced
                                + " base " + te.basemapDistance + " layers " + td.terrainLayers.Length + " shadow " + te.shadowCastingMode + " | trees " + td.treeInstanceCount + " of " + td.treePrototypes.Length + " kinds, dist " + te.treeDistance + " billboard " + te.treeBillboardDistance + " fade " + te.treeCrossFadeLength
                                + " full " + te.treeMaximumFullLODCount + " treesDrawn " + te.drawTreesAndFoliage + " | details " + td.detailPrototypes.Length + " kinds res " + td.detailResolution + "/" + td.detailResolutionPerPatch + " dist " + te.detailObjectDistance + " density " + te.detailObjectDensity + " material " + (te.materialTemplate != null ? te.materialTemplate.shader.name : "none"));
                            foreach (TreePrototype tp in td.treePrototypes)
                            {
                                LODGroup lg = tp.prefab.GetComponent<LODGroup>();
                                string lo = "";
                                if (lg != null) foreach (LOD l in lg.GetLODs()) { lo += " " + l.screenRelativeTransitionHeight.ToString("F3") + ":"; foreach (Renderer r in l.renderers) if (r != null) { MeshFilter mf = r.GetComponent<MeshFilter>(); lo += (mf != null && mf.sharedMesh != null ? mf.sharedMesh.vertexCount + "v" : r.GetType().Name) + "x" + r.sharedMaterials.Length + "(" + r.sharedMaterial.shader.name + (r.sharedMaterial.enableInstancing ? " inst" : "") + " " + r.shadowCastingMode + ")"; } }
                                int count = 0; foreach (TreeInstance ti in td.treeInstances) if (td.treePrototypes[ti.prototypeIndex].prefab == tp.prefab) count++;
                                Plugin.Log.LogInfo("SIM =   tree " + tp.prefab.name + " x" + count + " LODs" + lo);
                            }
                            continue;
                        }
                        PropertyInfo tpi = typeof(Terrain).GetProperty(p[1]);
                        tpi.SetValue(te, tpi.PropertyType.IsEnum ? Enum.Parse(tpi.PropertyType, p[2]) : Convert.ChangeType(p[2], tpi.PropertyType, CultureInfo.InvariantCulture), null);
                    }
                    break;
#endif
                case "lights":
                    foreach (Light li in UnityEngine.Object.FindObjectsOfType<Light>())
                        Plugin.Log.LogInfo("SIM = light " + Plugin.Path(li.transform) + " " + li.type + " range " + li.range + " shadows " + li.shadows + " res " + li.shadowResolution + " mode " + li.renderMode + " mask " + li.cullingMask);
                    foreach (Camera co in Camera.allCameras) Plugin.Log.LogInfo("SIM = camera " + Plugin.Path(co.transform) + " eye " + co.stereoTargetEye + " far " + co.farClipPlane + " depthMode " + co.depthTextureMode + " path " + co.actualRenderingPath + " occl " + co.useOcclusionCulling + (co.targetTexture != null ? " -> " + co.targetTexture.width + "x" + co.targetTexture.height : ""));
                    break;
                case "face": simRot[XRNode.Head] = Quaternion.Inverse(SpaceNow()) * Quaternion.LookRotation(new Vector3(F(p[1]), F(p[2]), F(p[3]))); break;
                case "camget":  // camget Component field value
                    Component cg = VRRig.Cam.GetComponent(p[1]); FieldInfo cf = cg.GetType().GetField(p[2], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    cf.SetValue(cg, cf.FieldType.IsEnum ? Enum.Parse(cf.FieldType, p[3]) : Convert.ChangeType(p[3], cf.FieldType, CultureInfo.InvariantCulture));
                    break;
                case "filters": // image effect components of the player's camera with their settings
                    foreach (MonoBehaviour fb in VRRig.Cam.GetComponents<MonoBehaviour>())
                    {
                        string fs = "";
                        foreach (FieldInfo ff in fb.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                            if (ff.FieldType == typeof(bool) || ff.FieldType == typeof(float) || ff.FieldType == typeof(int) || ff.FieldType.IsEnum) fs += " " + ff.Name + "=" + ff.GetValue(fb);
                        Plugin.Log.LogInfo("SIM = filter " + fb.GetType().Name + (fb.enabled ? "" : " (off)") + (fb.enabled ? fs : ""));
                    }
                    break;
#if EP4
                case "body":
                    CharacterController bc = UnityEngine.Object.FindObjectOfType<CharacterController>();
                    Plugin.Log.LogInfo("SIM = body height " + bc.height.ToString("F2") + " grounded " + bc.isGrounded + " eyes " + VRRig.Cam.transform.position.y.ToString("F2") + " matches " + UnityEngine.Object.FindObjectsOfType<MatchStick>().Length + " dot " + GameManager.instance.uIManager.interactableObjectUI.dot.enabled + " state " + GameManager.instance.watchTowerManager.state + " inTransition " + GameManager.instance.uIManager.inTransition + " stove open " + GameManager.instance.watchTowerManager.isStoveOpen + " gas " + GameManager.instance.watchTowerManager.gasOnWood + " fire " + GameManager.instance.watchTowerManager.fireLit);
                    break;
                case "zombie": // aim at the nearest zombie's head that can be seen
                    Transform zh = null;
                    foreach (Zombie zo in UnityEngine.Object.FindObjectsOfType<Zombie>())
                        foreach (Collider zc in zo.GetComponentsInChildren<Collider>())
                        {
                            RaycastHit zr;
                            if (zo.isDead || !zc.name.Contains("Head") || !Physics.Linecast(VRRig.Cam.transform.position, zc.bounds.center, out zr) || zr.collider != zc) continue;
                            if (zh == null || Vector3.Distance(zh.position, VRRig.Cam.transform.position) > Vector3.Distance(zc.transform.position, VRRig.Cam.transform.position)) zh = zc.transform;
                        }
                    if (zh == null) { Plugin.Log.LogInfo("SIM = no zombie in sight"); break; }
                    simRot[XRNode.Head] = Quaternion.Inverse(SpaceNow()) * Quaternion.LookRotation(Middle(zh) - VRRig.Cam.transform.position);
                    Vector3 zf, zd; if (!ZombieVR.Sight(out zf, out zd)) zf = VRRig.AimRight.position;
                    Vector3 za = Middle(zh) - zf;
                    simRot[XRNode.RightHand] = Quaternion.Inverse(SpaceNow()) * Quaternion.LookRotation(za) * Quaternion.Inverse(Quaternion.Inverse(VRRig.RightHand.rotation) * VRRig.AimRight.rotation);
                    Plugin.Log.LogInfo("SIM = " + Plugin.Path(zh) + " " + za.magnitude.ToString("F1") + " m, score " + MinigameManager.instance.score);
                    break;
#endif
                case "bring":  // bring Object : half a metre in front of the right hand
                    Transform br = One(line.Substring(6));
                    br.position += VRRig.RightHand.position + VRRig.RightHand.forward * 0.6f - Middle(br);
                    if (br.GetComponent<Rigidbody>() != null) br.GetComponent<Rigidbody>().isKinematic = true;
                    break;
                case "tree":   // tree Object : everything below it
                    foreach (Transform t in Named(line.Substring(5)))
                        foreach (Transform ch in t.GetComponentsInChildren<Transform>(true))
                        {
                            string cs = "";
                            foreach (Component k in ch.GetComponents<Component>())
                                if (k != null && !(k is Transform)) { Behaviour kb = k as Behaviour; Camera kc = k as Camera; cs += " " + k.GetType().Name + (kb != null && !kb.enabled ? "(off)" : "") + (kc != null ? "[depth " + kc.depth + " mask " + kc.cullingMask.ToString("X") + " fov " + kc.fieldOfView + " near " + kc.nearClipPlane + " far " + kc.farClipPlane + " " + kc.clearFlags + (kc.targetTexture != null ? " ->tex" : "") + "]" : ""); }
                            Plugin.Log.LogInfo("SIM = " + Plugin.Path(ch) + (ch.gameObject.activeSelf ? "" : " (inactive)") + " L" + ch.gameObject.layer + " at " + ch.localPosition.ToString("F2") + " rot " + ch.localEulerAngles.ToString("F0") + " scale " + ch.localScale.ToString("F2") + cs);
                        }
                    break;
                case "tp":     // tp x y z : the floor under this point
                    GameObject mover = new GameObject("tp");
                    mover.transform.position = new Vector3(F(p[1]), F(p[2]), F(p[3]));
                    Go(mover.transform, 0f);
                    UnityEngine.Object.Destroy(mover);
                    break;
                case "set":
                    int d = p[1].LastIndexOf('.');
                    Type st = GameCode.Find(p[1].Substring(0, d));
                    FieldInfo f = st.GetField(p[1].Substring(d + 1), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
                    f.SetValue(f.IsStatic ? null : InScene(st), f.FieldType.IsEnum ? Enum.Parse(f.FieldType, p[2]) : Convert.ChangeType(p[2], f.FieldType, CultureInfo.InvariantCulture));
                    break;
            }
        }

        private static UnityEngine.Object InScene(Type t)
        {
            foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(t)) { Component c = o as Component; if (c != null && c.gameObject.scene.IsValid()) return o; }
            return null;
        }

        private static Quaternion SpaceNow() { return VRRig.RightHand.rotation * Quaternion.Inverse(Rot(XRNode.RightHand)); }

        private static List<Transform> Named(string name)
        {
            List<Transform> r = new List<Transform>();
            if (name.StartsWith("#")) { foreach (GameObject g in GameObject.FindGameObjectsWithTag(name.Substring(1))) r.Add(g.transform); return r; }   // #Tag
            if (name.StartsWith("@"))   // @Type : objects with this script
            {
                foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(GameCode.Find(name.Substring(1)))) if (((Component)o).gameObject.scene.IsValid()) r.Add(((Component)o).transform);
                return r;
            }
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
                if (t.gameObject.scene.IsValid() && (name.Contains("/") ? Plugin.Path(t).EndsWith(name) : t.name == name)) r.Add(t);
            return r;
        }

        private static Transform One(string name)
        {
            List<Transform> l = Named(name);
            if (l.Count == 0) throw new Exception("no object " + name);
            Transform best = null;      // the nearest active one
            foreach (Transform t in l)
                if (t.gameObject.activeInHierarchy && (best == null || VRRig.Cam == null
                    || (t.position - VRRig.Cam.transform.position).sqrMagnitude < (best.position - VRRig.Cam.transform.position).sqrMagnitude)) best = t;
            return best != null ? best : l[0];
        }

        private static Vector3 Middle(Transform t)
        {
            Collider c = t.GetComponentInChildren<Collider>();
            if (c != null && c.enabled) return c.bounds.center;
            Renderer r = t.GetComponentInChildren<Renderer>();
            return r != null ? r.bounds.center : t.position;
        }

        private static void Go(Transform t, float dist)
        {
            GameObject pl = Episode.Walker;
            CharacterController cc = pl.GetComponent<CharacterController>();
            Vector3 away = pl.transform.position - Middle(t);
            away.y = 0f;
            Vector3 p = Middle(t) + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * dist;
            RaycastHit h;
            if (Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out h, 5f, ~0, QueryTriggerInteraction.Ignore)) p = h.point;
            if (cc != null)
            {
                cc.enabled = false;
                pl.transform.position = p + Vector3.up * (cc.height * 0.5f - cc.center.y + 0.05f);
                cc.enabled = true;
            }
            else
            {
                CapsuleCollider cap = pl.GetComponent<CapsuleCollider>();     // Ep1
                Rigidbody body = pl.GetComponent<Rigidbody>();
                pl.transform.position = p + Vector3.up * (cap.height * 0.5f - cap.center.y + 0.05f);
                if (body != null) { body.position = pl.transform.position; body.velocity = Vector3.zero; }
            }
            Plugin.Log.LogInfo("SIM = player at " + pl.transform.position + ", " + Vector3.Distance(p, Middle(t)).ToString("F2") + " m from " + Plugin.Path(t));
        }

        private static void Shot(string path)
        {
            ScreenCapture.CaptureScreenshot(path);
        }

        private static void Call(string what)
        {
            int dot = what.LastIndexOf('.');
            Type t = GameCode.Find(what.Substring(0, dot)) ?? typeof(Track).Assembly.GetType("FTFVR." + what.Substring(0, dot));
            MethodInfo m = t.GetMethod(what.Substring(dot + 1), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance, null, Type.EmptyTypes, null);
            object target = m.IsStatic ? null : InScene(t);
            object r = m.Invoke(target, null);
            System.Collections.IEnumerator co = r as System.Collections.IEnumerator;
            if (co != null) ((MonoBehaviour)target).StartCoroutine(co);
            else if (r != null) Plugin.Log.LogInfo("SIM = " + r);
        }

        private static void Pose(XRNode n, string[] p)
        {
            simPos[n] = new Vector3(F(p[1]), F(p[2]), F(p[3]));
            simRot[n] = Quaternion.Euler(F(p[4]), F(p[5]), 0f);
        }

        private static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
    }
}
