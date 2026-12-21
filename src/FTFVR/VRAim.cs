// Replacement for Camera.ScreenPointToRay / ViewportPointToRay in game code: in VR the ray comes from the
// right controller (the game always asks for the screen centre: the cursor is locked).
using UnityEngine;

namespace FTFVR
{
    public static class VRAim
    {
        public static bool Use
        {
            get { return VRMod.Active && Plugin.CfgAimWithHand.Value && VRRig.AimRight != null && VRControllers.Right.Connected; }
        }

        public static Ray Current { get { return new Ray(VRRig.AimRight.position, VRRig.AimRight.forward); } }

        public static Ray ScreenPointToRay(Camera cam, Vector3 pos)
        {
            return Use ? Current : cam.ScreenPointToRay(pos);
        }

        public static Ray ViewportPointToRay(Camera cam, Vector3 pos)
        {
            return Use ? Current : cam.ViewportPointToRay(pos);
        }
    }
}
