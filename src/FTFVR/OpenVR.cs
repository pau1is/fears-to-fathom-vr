// Minimal OpenVR interop (openvr_api 1.16.8, IVRSystem_022): controller buttons / axes / haptics.
// Unity's built-in VR has already initialised OpenVR in this process; we only borrow the IVRSystem function table.
using System;
using System.Runtime.InteropServices;

namespace FTFVR
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct VRControllerAxis
    {
        public float x;
        public float y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct VRControllerState
    {
        public uint unPacketNum;
        public ulong ulButtonPressed;
        public ulong ulButtonTouched;
        public VRControllerAxis rAxis0;
        public VRControllerAxis rAxis1;
        public VRControllerAxis rAxis2;
        public VRControllerAxis rAxis3;
        public VRControllerAxis rAxis4;

        public VRControllerAxis Axis(int i)
        {
            switch (i)
            {
                case 0: return rAxis0;
                case 1: return rAxis1;
                case 2: return rAxis2;
                case 3: return rAxis3;
                default: return rAxis4;
            }
        }
    }

    internal static class OpenVR
    {
        public const string IVRSystemVersion = "IVRSystem_022";
        public const int RoleLeft = 1, RoleRight = 2;
        public const uint InvalidIndex = 0xFFFFFFFF;
        public const int PropAxis0Type = 3002;   // Prop_Axis0Type_Int32 (+1 per axis)
        public const int PropControllerType = 7000; // Prop_ControllerType_String
        public const int AxisNone = 0, AxisTrackPad = 1, AxisJoystick = 2, AxisTrigger = 3;

        // EVRButtonId
        public const int BtnSystem = 0, BtnAppMenu = 1, BtnGrip = 2, BtnA = 7, BtnAxis0 = 32, BtnAxis1 = 33;

        [DllImport("openvr_api", EntryPoint = "VR_GetGenericInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr GetGenericInterface([In, MarshalAs(UnmanagedType.LPStr)] string version, ref int error);

        [DllImport("openvr_api", EntryPoint = "VR_IsHmdPresent", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        internal static extern bool IsHmdPresent();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint DGetIndexForRole(int role);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DGetInt32Prop(uint index, int prop, ref int error);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint DGetStringProp(uint index, int prop, System.Text.StringBuilder value, uint size, ref int error);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool DGetControllerState(uint index, ref VRControllerState state, uint size);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void DTriggerHaptic(uint index, uint axis, ushort micros);

        // positions in the IVRSystem function table (see openvr_api.cs 1.16.8)
        private const int SlotIndexForRole = 17, SlotInt32Prop = 23, SlotStringProp = 27, SlotControllerState = 33, SlotHaptic = 35;

        private static DGetIndexForRole getIndexForRole;
        private static DGetInt32Prop getInt32Prop;
        private static DGetStringProp getStringProp;
        private static DGetControllerState getControllerState;
        private static DTriggerHaptic triggerHaptic;
        private static bool tried;
        private static readonly uint stateSize = (uint)Marshal.SizeOf(typeof(VRControllerState));

        public static bool Ready { get { return getControllerState != null; } }

        public static bool Init()
        {
            if (Ready) return true;
            if (tried) return false;
            tried = true;
            try
            {
                int err = 0;
                IntPtr table = GetGenericInterface("FnTable:" + IVRSystemVersion, ref err);
                if (table == IntPtr.Zero || err != 0)
                {
                    Plugin.Log.LogError("OpenVR: no " + IVRSystemVersion + " (error " + err + ")");
                    return false;
                }
                getIndexForRole = Fn<DGetIndexForRole>(table, SlotIndexForRole);
                getInt32Prop = Fn<DGetInt32Prop>(table, SlotInt32Prop);
                getStringProp = Fn<DGetStringProp>(table, SlotStringProp);
                triggerHaptic = Fn<DTriggerHaptic>(table, SlotHaptic);
                getControllerState = Fn<DGetControllerState>(table, SlotControllerState);
                Plugin.Log.LogInfo("OpenVR: controller input ready");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("OpenVR: " + e);
                return false;
            }
        }

        // ---- frame times as SteamVR sees them (IVRCompositor.GetFrameTiming)

        [StructLayout(LayoutKind.Sequential)]
        private struct Timing
        {
            public uint size, frameIndex, presents, misPresented, dropped, reprojection;
            public double systemTime;
            public float preSubmitGpu, postSubmitGpu, totalRenderGpu, compositorGpu, compositorCpu, compositorIdle, clientInterval, presentCall, waitForPresent,
                submitFrame, waitGetPosesCalled, newPosesReady, newFrameReady, updateStart, updateEnd, renderStart;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 20)] public uint[] pose;
            public uint vsyncsReady, vsyncsToFirstView;
        }
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool DGetFrameTiming(ref Timing timing, uint framesAgo);
        private static DGetFrameTiming getFrameTiming;
        private static bool timingTried;
        private static uint lastFrame;
        private static readonly uint timingSize = (uint)Marshal.SizeOf(typeof(Timing));

        // a new frame's rendering time on the graphics card and on the processor, ms
        public static bool FrameTiming(out float gpu, out float cpu)
        {
            gpu = cpu = 0f;
            if (!Ready) return false;
            if (!timingTried)
            {
                timingTried = true;
                int err = 0;
                IntPtr table = GetGenericInterface("FnTable:IVRCompositor_022", ref err);
                if (table != IntPtr.Zero && err == 0) getFrameTiming = Fn<DGetFrameTiming>(table, 8);
            }
            if (getFrameTiming == null) return false;
            Timing t = new Timing { size = timingSize };
            if (!getFrameTiming(ref t, 1) || t.frameIndex == lastFrame) return false;
            lastFrame = t.frameIndex;
            gpu = t.totalRenderGpu;
            cpu = t.newFrameReady - t.newPosesReady;
            return true;
        }

        // lets Init() try again later (e.g. SteamVR was not running yet)
        public static void AllowRetry() { if (!Ready) tried = false; }

        private static T Fn<T>(IntPtr table, int slot) where T : class
        {
            IntPtr p = Marshal.ReadIntPtr(table, slot * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        public static uint IndexForRole(int role)
        {
            return getIndexForRole != null ? getIndexForRole(role) : InvalidIndex;
        }

        public static bool GetState(uint index, ref VRControllerState state)
        {
            if (getControllerState == null || index == InvalidIndex) return false;
            return getControllerState(index, ref state, stateSize);
        }

        public static int Int32Prop(uint index, int prop)
        {
            if (getInt32Prop == null || index == InvalidIndex) return 0;
            int err = 0;
            int v = getInt32Prop(index, prop, ref err);
            return err == 0 ? v : 0;
        }

        public static string StringProp(uint index, int prop)
        {
            if (getStringProp == null || index == InvalidIndex) return "";
            int err = 0;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(256);
            getStringProp(index, prop, sb, 256, ref err);
            return err == 0 ? sb.ToString() : "";
        }

        public static void Haptic(uint index, ushort micros)
        {
            if (triggerHaptic != null && index != InvalidIndex) triggerHaptic(index, 0, micros);
        }
    }
}
