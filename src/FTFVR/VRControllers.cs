// Both motion controllers: buttons / stick / trigger / grip with per-frame edge detection, and tracked poses.
using System;
using UnityEngine;
using UnityEngine.XR;

namespace FTFVR
{
    internal enum VRButton
    {
        None,
        LeftTrigger, LeftGrip, LeftStickClick, X, Y, LeftMenu,
        RightTrigger, RightGrip, RightStickClick, A, B,
        LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
        RightStickUp, RightStickDown, RightStickLeft, RightStickRight,
    }

    internal sealed class VRHand
    {
        public readonly bool Left;
        public uint Index = OpenVR.InvalidIndex;
        public VRControllerState State;
        public bool Connected;
        public Vector2 Stick;
        public float Trigger, Grip;
        public string Type = "";
        private int stickAxis = 0, triggerAxis = 1, gripAxis = -1;

        public VRHand(bool left) { Left = left; }
        public XRNode Node { get { return Left ? XRNode.LeftHand : XRNode.RightHand; } }

        public void Poll()
        {
            if (Track.Sim)
            {
                Connected = true;
                Stick = Left ? Track.SimLeft : Track.SimRight;
                Trigger = Track.SimButtons.Contains(Left ? VRButton.LeftTrigger : VRButton.RightTrigger) ? 1f : 0f;
                Grip = Track.SimButtons.Contains(Left ? VRButton.LeftGrip : VRButton.RightGrip) ? 1f : 0f;
                return;
            }
            if (XRBoot.Meta) { PollMeta(); return; }
            uint idx = OpenVR.IndexForRole(Left ? OpenVR.RoleLeft : OpenVR.RoleRight);
            if (idx != Index)
            {
                Index = idx;
                if (idx != OpenVR.InvalidIndex) DetectAxes();
            }
            Connected = OpenVR.GetState(Index, ref State);
            if (!Connected)
            {
                State = new VRControllerState();
                Stick = Vector2.zero;
                Trigger = Grip = 0f;
                return;
            }
            VRControllerAxis s = State.Axis(stickAxis);
            Stick = new Vector2(s.x, s.y);
            Trigger = triggerAxis >= 0 ? State.Axis(triggerAxis).x : (Pressed(OpenVR.BtnAxis1) ? 1f : 0f);
            Grip = gripAxis >= 0 ? State.Axis(gripAxis).x : (Pressed(OpenVR.BtnGrip) ? 1f : 0f);
        }

#if XRSDK
        // Meta's runtime through Unity's input devices; buttons are filed under the SteamVR numbers used below
        private void PollMeta()
        {
            InputDevice d = InputDevices.GetDeviceAtXRNode(Node);
            bool tracked, on;
            Connected = d.isValid && (!d.TryGetFeatureValue(CommonUsages.isTracked, out tracked) || tracked);
            State = new VRControllerState();
            Stick = Vector2.zero;
            Trigger = Grip = 0f;
            if (!d.isValid) return;
            if (Type != d.name) { Type = d.name; Plugin.Log.LogInfo((Left ? "Left" : "Right") + " controller '" + Type + "' (Meta)"); }
            d.TryGetFeatureValue(CommonUsages.primary2DAxis, out Stick);
            d.TryGetFeatureValue(CommonUsages.trigger, out Trigger);
            d.TryGetFeatureValue(CommonUsages.grip, out Grip);
            if (d.TryGetFeatureValue(CommonUsages.primaryButton, out on) && on) State.ulButtonPressed |= 1UL << OpenVR.BtnA;
            if (d.TryGetFeatureValue(CommonUsages.secondaryButton, out on) && on) State.ulButtonPressed |= 1UL << OpenVR.BtnAppMenu;
            if (d.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out on) && on) State.ulButtonPressed |= 1UL << OpenVR.BtnAxis0;
            if (d.TryGetFeatureValue(CommonUsages.menuButton, out on) && on) State.ulButtonPressed |= 1UL << MenuButton;
        }
#else
        // Meta's runtime straight from its library; buttons are filed under the SteamVR numbers used below
        private void PollMeta()
        {
            XRBoot.RawControllers r;
            Connected = XRBoot.Controllers(out r) && (r.connected & (Left ? 1u : 2u)) != 0;
            State = new VRControllerState();
            Stick = Vector2.zero;
            Trigger = Grip = 0f;
            if (!Connected) return;
            if (Type != "Touch") { Type = "Touch"; Plugin.Log.LogInfo((Left ? "Left" : "Right") + " controller (Meta)"); }
            Stick = Left ? r.leftStick : r.rightStick;
            Trigger = Left ? r.leftTrigger : r.rightTrigger;
            Grip = Left ? r.leftGrip : r.rightGrip;
            if ((r.buttons & (Left ? 0x100u : 0x1u)) != 0) State.ulButtonPressed |= 1UL << OpenVR.BtnA;
            if ((r.buttons & (Left ? 0x200u : 0x2u)) != 0) State.ulButtonPressed |= 1UL << OpenVR.BtnAppMenu;
            if ((r.buttons & (Left ? 0x400u : 0x4u)) != 0) State.ulButtonPressed |= 1UL << OpenVR.BtnAxis0;
            if (Left && (r.buttons & 0x100000u) != 0) State.ulButtonPressed |= 1UL << MenuButton;
        }
#endif
        public const int MenuButton = 40;

        private void DetectAxes()
        {
            stickAxis = 0; triggerAxis = -1; gripAxis = -1;
            string types = "";
            bool stickFound = false;
            for (int i = 0; i < 5; i++)
            {
                int t = OpenVR.Int32Prop(Index, OpenVR.PropAxis0Type + i);
                types += t + " ";
                if ((t == OpenVR.AxisJoystick || t == OpenVR.AxisTrackPad) && !stickFound) { stickAxis = i; stickFound = true; }
                else if (t == OpenVR.AxisTrigger)
                {
                    if (triggerAxis < 0) triggerAxis = i;
                    else if (gripAxis < 0) gripAxis = i;
                }
            }
            if (triggerAxis < 0) triggerAxis = 1;
            Type = OpenVR.StringProp(Index, OpenVR.PropControllerType);
            Plugin.Log.LogInfo((Left ? "Left" : "Right") + " controller #" + Index + " '" + Type + "' axis types [" + types.Trim()
                + "] stick=" + stickAxis + " trigger=" + triggerAxis + " grip=" + gripAxis);
        }

        public bool Pressed(int button) { return (State.ulButtonPressed & (1UL << button)) != 0; }

        public Vector3 LocalPosition { get { return Track.Pos(Node); } }
        public Quaternion LocalRotation { get { return Track.Rot(Node); } }
    }

    internal static class VRControllers
    {
        public static readonly VRHand Left = new VRHand(true);
        public static readonly VRHand Right = new VRHand(false);
        private static readonly int count = Enum.GetValues(typeof(VRButton)).Length;
        private static bool[] now = new bool[count], before = new bool[count];
        private static int polledFrame = -1;

        public const float TriggerOn = 0.6f, TriggerOff = 0.4f, StickOn = 0.7f, StickOff = 0.5f;

        public static bool Ready { get { return OpenVR.Ready; } }

        // once per frame, before game scripts (Plugin runs with an early execution order via Update + lazy polling)
        public static void Poll()
        {
            if (polledFrame == Time.frameCount) return;
            polledFrame = Time.frameCount;
#if XRSDK
            if (!Track.Sim && !XRBoot.Meta && !OpenVR.Init()) return;
#else
            if (!Track.Sim && !XRBoot.Meta && (!XRBoot.Steam || !OpenVR.Init())) return;
#endif
            Left.Poll();
            Right.Poll();
            bool[] t = before; before = now; now = t;
            for (int i = 0; i < count; i++) now[i] = Compute((VRButton)i, before[i]);
        }

        private static bool Compute(VRButton b, bool was)
        {
            if (Track.Sim && Track.SimButtons.Contains(b)) return true;
            switch (b)
            {
                case VRButton.LeftTrigger: return Analog(Left.Trigger, was, TriggerOn, TriggerOff);
                case VRButton.LeftGrip: return Analog(Left.Grip, was, TriggerOn, TriggerOff);
                case VRButton.RightTrigger: return Analog(Right.Trigger, was, TriggerOn, TriggerOff);
                case VRButton.RightGrip: return Analog(Right.Grip, was, TriggerOn, TriggerOff);
                case VRButton.LeftStickClick: return Left.Pressed(OpenVR.BtnAxis0);
                case VRButton.RightStickClick: return Right.Pressed(OpenVR.BtnAxis0);
                // Oculus Touch / Index under SteamVR legacy input: A/X = k_EButton_A, B/Y = ApplicationMenu
                case VRButton.X: return Left.Pressed(OpenVR.BtnA);
                case VRButton.Y: return Left.Pressed(OpenVR.BtnAppMenu);
                case VRButton.LeftMenu: return Left.Pressed(OpenVR.BtnAppMenu) || Left.Pressed(VRHand.MenuButton);
                case VRButton.A: return Right.Pressed(OpenVR.BtnA);
                case VRButton.B: return Right.Pressed(OpenVR.BtnAppMenu);
                case VRButton.LeftStickUp: return Analog(Left.Stick.y, was, StickOn, StickOff);
                case VRButton.LeftStickDown: return Analog(-Left.Stick.y, was, StickOn, StickOff);
                case VRButton.LeftStickLeft: return Analog(-Left.Stick.x, was, StickOn, StickOff);
                case VRButton.LeftStickRight: return Analog(Left.Stick.x, was, StickOn, StickOff);
                case VRButton.RightStickUp: return Analog(Right.Stick.y, was, StickOn, StickOff);
                case VRButton.RightStickDown: return Analog(-Right.Stick.y, was, StickOn, StickOff);
                case VRButton.RightStickLeft: return Analog(-Right.Stick.x, was, StickOn, StickOff);
                case VRButton.RightStickRight: return Analog(Right.Stick.x, was, StickOn, StickOff);
                default: return false;
            }
        }

        private static bool Analog(float v, bool was, float on, float off) { return was ? v > off : v > on; }

        public static bool Get(VRButton b) { Poll(); return now[(int)b]; }
        public static bool Down(VRButton b) { Poll(); return now[(int)b] && !before[(int)b]; }
        public static bool Up(VRButton b) { Poll(); return !now[(int)b] && before[(int)b]; }

        public static string Describe()
        {
            return "L stick " + Left.Stick.ToString("F2") + " trig " + Left.Trigger.ToString("F2") + " grip " + Left.Grip.ToString("F2")
                + " btn " + Left.State.ulButtonPressed.ToString("X") + " | R stick " + Right.Stick.ToString("F2") + " trig " + Right.Trigger.ToString("F2")
                + " grip " + Right.Grip.ToString("F2") + " btn " + Right.State.ulButtonPressed.ToString("X");
        }
    }
}
