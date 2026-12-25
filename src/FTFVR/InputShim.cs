// Feeds the VR controllers into the game's own input code.
//
// Every method of Assembly-CSharp that calls UnityEngine.Input.GetKey / GetAxis / GetMouseButton / ... is found with
// Mono.Cecil and patched with a Harmony transpiler that redirects those calls to the methods below. They return the
// real keyboard / mouse state OR the controller buttons bound to that key, so all of the game's scripts (movement,
// interaction, phone, menus, mini-games) see the controllers without patching each of them by hand.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static class InputShim
    {
        private static readonly Dictionary<KeyCode, List<VRButton>> keyBinds = new Dictionary<KeyCode, List<VRButton>>();
        private static readonly Dictionary<string, KeyCode> buttonKeys = new Dictionary<string, KeyCode>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<MethodInfo, MethodInfo> map;
        internal static readonly HashSet<string> SeenKeys = new HashSet<string>();
        private static string bindingsRaw, buttonsRaw;

        // set by Locomotion each frame: stick vector already turned into the body's frame (x = strafe, y = forward)
        internal static Vector2 Move;
        // keys "typed" by the mod (VR keyboard): down during the frame after the press, so every script sees it once
        private static readonly Dictionary<KeyCode, int> typed = new Dictionary<KeyCode, int>();
        // the button a key is bound to, or null (for the on-screen hints)
        internal static string ButtonFor(KeyCode k)
        {
            List<VRButton> l;
            return keyBinds.TryGetValue(k, out l) && l.Count > 0 ? l[0].ToString() : null;
        }

        internal static void PressKey(KeyCode k) { typed[k] = Time.frameCount + 1; }

        // extra "Mouse X" from smooth turning
        internal static float MouseX;

        public static bool VR { get { return VRMod.Active; } }

        // ---------------------------------------------------------------- bindings

        public static void ReloadBindings()
        {
            if (bindingsRaw == Plugin.CfgBindings.Value && buttonsRaw == Plugin.CfgVirtualButtons.Value) return;
            bindingsRaw = Plugin.CfgBindings.Value;
            buttonsRaw = Plugin.CfgVirtualButtons.Value;
            keyBinds.Clear();
            foreach (string part in bindingsRaw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split('=');
                if (kv.Length != 2) continue;
                KeyCode key;
                if (!TryKey(kv[0].Trim(), out key)) { Plugin.Log.LogWarning("Bindings: unknown key '" + kv[0] + "'"); continue; }
                foreach (string b in kv[1].Split('+', '|'))
                {
                    VRButton vb;
                    try { vb = (VRButton)Enum.Parse(typeof(VRButton), b.Trim(), true); }
                    catch (Exception) { Plugin.Log.LogWarning("Bindings: unknown VR button '" + b + "'"); continue; }
                    List<VRButton> l;
                    if (!keyBinds.TryGetValue(key, out l)) keyBinds[key] = l = new List<VRButton>();
                    l.Add(vb);
                }
            }
            buttonKeys.Clear();
            foreach (string part in buttonsRaw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = part.Split('=');
                KeyCode key;
                if (kv.Length == 2 && TryKey(kv[1].Trim(), out key)) buttonKeys[kv[0].Trim()] = key;
            }
            Plugin.Log.LogInfo("Bindings: " + keyBinds.Count + " keys, " + buttonKeys.Count + " virtual buttons");
        }

        private static bool TryKey(string s, out KeyCode k)
        {
            k = KeyCode.None;
            try { k = (KeyCode)Enum.Parse(typeof(KeyCode), s, true); return true; }
            catch (Exception) { }
            return false;
        }

        // Input.GetKey("left shift") style names
        private static KeyCode NameToKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return KeyCode.None;
            string n = name.Trim().ToLowerInvariant();
            if (n.Length == 1)
            {
                char c = n[0];
                if (c >= 'a' && c <= 'z') return KeyCode.A + (c - 'a');
                if (c >= '0' && c <= '9') return KeyCode.Alpha0 + (c - '0');
            }
            switch (n)
            {
                case "space": return KeyCode.Space;
                case "escape": return KeyCode.Escape;
                case "return": case "enter": return KeyCode.Return;
                case "tab": return KeyCode.Tab;
                case "left shift": return KeyCode.LeftShift;
                case "right shift": return KeyCode.RightShift;
                case "left ctrl": return KeyCode.LeftControl;
                case "right ctrl": return KeyCode.RightControl;
                case "up": return KeyCode.UpArrow;
                case "down": return KeyCode.DownArrow;
                case "left": return KeyCode.LeftArrow;
                case "right": return KeyCode.RightArrow;
                case "backspace": return KeyCode.Backspace;
            }
            if (n.StartsWith("mouse ")) { int i; if (int.TryParse(n.Substring(6), out i)) return KeyCode.Mouse0 + i; }
            KeyCode k;
            return TryKey(n.Replace(" ", ""), out k) ? k : KeyCode.None;
        }

        private static void Note(string what)
        {
            if (Plugin.CfgLogInputs.Value && SeenKeys.Add(what)) Plugin.Log.LogInfo("Game reads input: " + what);
        }

        private static bool Bound(KeyCode k, int mode) // 0 held, 1 down, 2 up
        {
            if (!VR) return false;
            int f;
            if (mode != 2 && typed.TryGetValue(k, out f) && f == Time.frameCount) return true;
            List<VRButton> l;
            if (!keyBinds.TryGetValue(k, out l)) return false;
            for (int i = 0; i < l.Count; i++)
            {
                VRButton b = l[i];
                if (b == VRButton.A && VRNav.Captures) continue;     // A presses the marked menu item
                if (mode == 0 ? VRControllers.Get(b) : mode == 1 ? VRControllers.Down(b) : VRControllers.Up(b)) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- replacements (same signatures as UnityEngine.Input)

        public static bool GetKey(KeyCode k) { Note("key " + k); return Input.GetKey(k) || Bound(k, 0); }
        public static bool GetKeyDown(KeyCode k) { Note("key " + k); return Input.GetKeyDown(k) || Bound(k, 1); }
        public static bool GetKeyUp(KeyCode k) { Note("key " + k); return Input.GetKeyUp(k) || Bound(k, 2); }
        public static bool GetKey(string n) { Note("key '" + n + "'"); return Input.GetKey(n) || Bound(NameToKey(n), 0); }
        public static bool GetKeyDown(string n) { Note("key '" + n + "'"); return Input.GetKeyDown(n) || Bound(NameToKey(n), 1); }
        public static bool GetKeyUp(string n) { Note("key '" + n + "'"); return Input.GetKeyUp(n) || Bound(NameToKey(n), 2); }
        public static bool GetMouseButton(int b) { Note("mouse " + b); return Input.GetMouseButton(b) || Bound(KeyCode.Mouse0 + b, 0); }
        public static bool GetMouseButtonDown(int b) { Note("mouse " + b); return Input.GetMouseButtonDown(b) || Bound(KeyCode.Mouse0 + b, 1); }
        public static bool GetMouseButtonUp(int b) { Note("mouse " + b); return Input.GetMouseButtonUp(b) || Bound(KeyCode.Mouse0 + b, 2); }
        // In VR Unity also sees the controllers as a joystick, and the default Input Manager buttons (Fire1, Cancel, Jump...)
        // react to its buttons with a different layout. So in VR a virtual button = its keyboard / mouse key only (+ our binding).
        public static bool GetButton(string n) { Note("button " + n); KeyCode k = ButtonKey(n); return RealButton(n, k, 0) || Bound(k, 0); }
        public static bool GetButtonDown(string n) { Note("button " + n); KeyCode k = ButtonKey(n); return RealButton(n, k, 1) || Bound(k, 1); }
        public static bool GetButtonUp(string n) { Note("button " + n); KeyCode k = ButtonKey(n); return RealButton(n, k, 2) || Bound(k, 2); }

        private static bool RealButton(string n, KeyCode k, int mode)
        {
            if (VR && k != KeyCode.None)
                return mode == 0 ? Input.GetKey(k) : mode == 1 ? Input.GetKeyDown(k) : Input.GetKeyUp(k);
            try { return mode == 0 ? Input.GetButton(n) : mode == 1 ? Input.GetButtonDown(n) : Input.GetButtonUp(n); }
            catch (Exception) { return false; }
        }

        private static KeyCode ButtonKey(string n)
        {
            KeyCode k;
            return buttonKeys.TryGetValue(n, out k) ? k : KeyCode.None;
        }

        public static float GetAxis(string n) { Note("axis " + n); return Axis(n, Input.GetAxis(n)); }
        public static float GetAxisRaw(string n) { Note("axis " + n); return Axis(n, Input.GetAxisRaw(n)); }

        private static float Axis(string n, float real)
        {
            if (!VR) return real;
#if EP4
            if (Episode.FlatPlayer)
            {
                Vector2 l = VRControllers.Left.Stick, r = VRControllers.Right.Stick;
                switch (n)
                {
                    case "Horizontal": return Mathf.Abs(l.x) > 0.15f ? l.x : 0f;
                    case "Vertical": return Mathf.Abs(l.y) > 0.15f ? l.y : 0f;
                    case "Mouse X": return real + (Mathf.Abs(r.x) > 0.15f ? r.x * 60f * Time.deltaTime : 0f);
                    case "Mouse Y": return real + (Mathf.Abs(r.y) > 0.15f ? r.y * 45f * Time.deltaTime : 0f);
                }
            }
            if (n == "Mouse ScrollWheel") return real + VRScope.WheelTick() * 0.1f;
#endif
            switch (n)
            {
                // the real axes also carry the raw (unturned) left stick in VR: use the keyboard only, or our turned stick
                case "Horizontal": return Move.sqrMagnitude > 1e-4f ? Move.x : Keys(KeyCode.D, KeyCode.RightArrow) - Keys(KeyCode.A, KeyCode.LeftArrow);
                case "Vertical": return Move.sqrMagnitude > 1e-4f ? Move.y : Keys(KeyCode.W, KeyCode.UpArrow) - Keys(KeyCode.S, KeyCode.DownArrow);
                case "Mouse X": return real * ((Plugin.CfgMouseYaw.Value && !Track.Sim) ? 1f : 0f) + MouseX;
                case "Mouse Y": return Plugin.CfgMousePitch.Value ? real : 0f;
            }
            return real;
        }

        private static float Keys(KeyCode a, KeyCode b) { return Input.GetKey(a) || Input.GetKey(b) ? 1f : 0f; }

#if EP4
        public static Vector2 get_mouseScrollDelta()
        {
            Vector2 d = Input.mouseScrollDelta;
            if (VR) d.y += VRScope.WheelTick();
            return d;
        }

        public static Vector3 get_mousePosition()
        {
            return VR && VRControllers.Right.Connected ? (Vector3)VRUI.LastPointer : Input.mousePosition;
        }
#endif

        // Unity also counts the controllers as joysticks. On Meta's runtime merely touching a trigger or stick is a joystick button there,
        // so "any key" would stay on for as long as the controllers are held (the intro waits for it to be let go).
        public static bool get_anyKey() { return VR ? AnyVR(0) || (Input.anyKey && AnyReal(0)) : Input.anyKey; }
        public static bool get_anyKeyDown() { return VR ? AnyVR(1) || (Input.anyKeyDown && AnyReal(1)) : Input.anyKeyDown; }

        private static List<KeyCode> realKeys;
        private static bool AnyReal(int mode)     // keyboard and mouse only
        {
            if (realKeys == null)
            {
                realKeys = new List<KeyCode>();
                foreach (KeyCode k in Enum.GetValues(typeof(KeyCode))) if (k != KeyCode.None && k < KeyCode.JoystickButton0 && !realKeys.Contains(k)) realKeys.Add(k);
            }
            foreach (KeyCode k in realKeys) if (mode == 0 ? Input.GetKey(k) : Input.GetKeyDown(k)) return true;
            return false;
        }

        // the same for the menus' own "Submit" / "Cancel" buttons and arrow axes (VRPointerInput): keyboard only.
        // On Meta's runtime A is "joystick button 0" = Submit, which pressed the selected answer a second time.
        public static bool KeyboardButtonDown(string n)
        {
            KeyCode k = ButtonKey(n);
            return Input.GetKeyDown(k) || (k == KeyCode.Return && Input.GetKeyDown(KeyCode.KeypadEnter));
        }
        public static float KeyboardAxis(string n)
        {
            return n == "Horizontal" ? Keys(KeyCode.RightArrow, KeyCode.RightArrow) - Keys(KeyCode.LeftArrow, KeyCode.LeftArrow)
                : n == "Vertical" ? Keys(KeyCode.UpArrow, KeyCode.UpArrow) - Keys(KeyCode.DownArrow, KeyCode.DownArrow) : 0f;
        }

        private static bool AnyVR(int mode)
        {
            VRButton[] all = { VRButton.A, VRButton.B, VRButton.X, VRButton.Y, VRButton.RightTrigger, VRButton.LeftTrigger };
            foreach (VRButton b in all) if (mode == 0 ? VRControllers.Get(b) : VRControllers.Down(b)) return true;
            return false;
        }

        // ---------------------------------------------------------------- patching

        public static void PatchGame(Harmony harmony)
        {
            map = new Dictionary<MethodInfo, MethodInfo>();
            foreach (MethodInfo shim in typeof(InputShim).GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                Type[] ps = Array.ConvertAll(shim.GetParameters(), p => p.ParameterType);
                MethodInfo orig = typeof(Input).GetMethod(shim.Name, BindingFlags.Public | BindingFlags.Static, null, ps, null);
                if (orig != null && orig.ReturnType == shim.ReturnType) map[orig] = shim;
            }
            // camera rays (interaction) -> right controller
            map[typeof(Camera).GetMethod("ScreenPointToRay", new[] { typeof(Vector3) })] = typeof(VRAim).GetMethod("ScreenPointToRay");
            map[typeof(Camera).GetMethod("ViewportPointToRay", new[] { typeof(Vector3) })] = typeof(VRAim).GetMethod("ViewportPointToRay");

#if EP4
            // zoom (see VRScope) and forced camera turns
            PropertyInfo fov = typeof(Camera).GetProperty("fieldOfView");
            map[fov.GetGetMethod()] = typeof(VRScope).GetMethod("GetFov");
            map[fov.GetSetMethod()] = typeof(VRScope).GetMethod("SetFov");
            map[typeof(Camera).GetMethod("WorldToViewportPoint", new[] { typeof(Vector3) })] = typeof(VRScope).GetMethod("WorldToViewportPoint");
            setRotation = typeof(Transform).GetProperty("rotation").GetSetMethod();
#endif

            List<MethodBase> targets = new List<MethodBase>();
            foreach (Assembly game in GameCode.Assemblies) targets.AddRange(FindCallers(game));
            int ok = 0;
            HarmonyMethod tr = new HarmonyMethod(typeof(InputShim).GetMethod("Transpiler", BindingFlags.NonPublic | BindingFlags.Static));
            foreach (MethodBase m in targets)
            {
                try { harmony.Patch(m, null, null, tr); ok++; }
                catch (Exception e) { Plugin.Log.LogWarning("Input patch failed for " + m.DeclaringType + "." + m.Name + ": " + e.Message); }
            }
            Plugin.Log.LogInfo("Input: redirected UnityEngine.Input / camera rays in " + ok + " / " + targets.Count + " game methods");
        }

        // keyboard-only debug shortcuts that controller buttons must never trigger
        // (Ep2: LeftShift+G = delete all saves, G = send the gas station bad guy, V = move the van)
        private static readonly HashSet<string> Excluded = new HashSet<string> {
#if EP4
            // Shift + letter / number test keys
            "TestingWatchTower.Update", "TestingUniversal.Update", "TestingStartTrail.Update", "TestingFirstScene.Update", "TestingCampfire.Update",
#endif
#if !EP4
            // Shift + C = jump to the credits, Ctrl + Shift + F = unlock all chapters
            "mainMenuManager.Update",
#endif
            "GameMenuController.Update", "GasStationBadGuy.Update", "startVanAtGasStation.Update",
        };

        private static List<MethodBase> FindCallers(Assembly game)
        {
            List<MethodBase> list = new List<MethodBase>();
            Mono.Cecil.ModuleDefinition mod = Mono.Cecil.ModuleDefinition.ReadModule(game.Location);
            Module rmod = game.ManifestModule;
            foreach (Mono.Cecil.TypeDefinition t in AllTypes(mod.Types))
            {
                foreach (Mono.Cecil.MethodDefinition md in t.Methods)
                {
                    if (!md.HasBody) continue;
                    if (Excluded.Contains(t.FullName + "." + md.Name)) continue;
                    bool calls = false;
                    foreach (Mono.Cecil.Cil.Instruction i in md.Body.Instructions)
                    {
#if EP1
                        if (Hints.Is(i.Operand as string)) { calls = true; break; }
#endif
                        Mono.Cecil.MethodReference r = i.Operand as Mono.Cecil.MethodReference;
                        if (r == null) continue;
                        string dt = r.DeclaringType.FullName;
                        if (dt == "UnityEngine.Input" || (dt == "UnityEngine.Camera" && (r.Name == "ScreenPointToRay" || r.Name == "ViewportPointToRay" || IsCameraShim(r.Name))))
                        { calls = true; break; }
                    }
                    if (!calls) continue;
                    try
                    {
                        MethodBase mb = rmod.ResolveMethod(md.MetadataToken.ToInt32());
                        if (mb != null && !mb.ContainsGenericParameters && !(mb.DeclaringType != null && mb.DeclaringType.ContainsGenericParameters)) list.Add(mb);
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("Input: cannot resolve " + md.FullName + ": " + e.Message); }
                }
            }
            return list;
        }

        private static MethodInfo setRotation;
        private static bool IsCameraShim(string n)
        {
#if EP4
            return n == "get_fieldOfView" || n == "set_fieldOfView" || n == "WorldToViewportPoint";
#else
            return false;
#endif
        }

        private static IEnumerable<Mono.Cecil.TypeDefinition> AllTypes(IEnumerable<Mono.Cecil.TypeDefinition> types)
        {
            foreach (Mono.Cecil.TypeDefinition t in types)
            {
                yield return t;
                if (t.HasNestedTypes) foreach (Mono.Cecil.TypeDefinition n in AllTypes(t.NestedTypes)) yield return n;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
#if EP4
            bool turns = original.DeclaringType == typeof(WatchTowerManager) || original.DeclaringType == typeof(PictureMode);
#endif
            foreach (CodeInstruction ci in instructions)
            {
                MethodInfo mi = ci.operand as MethodInfo;
                MethodInfo shim;
#if EP1
                if (ci.opcode == OpCodes.Ldstr) ci.operand = Hints.Get((string)ci.operand);
#endif
#if EP4
                if (turns && mi != null && mi == setRotation)
                {
                    ci.opcode = OpCodes.Call;
                    ci.operand = typeof(Episode).GetMethod("SetRotation");
                }
#endif
                if (mi != null && (ci.opcode == OpCodes.Call || ci.opcode == OpCodes.Callvirt) && map.TryGetValue(mi, out shim))
                {
                    ci.opcode = OpCodes.Call;
                    ci.operand = shim;
                }
                yield return ci;
            }
        }
    }
}
