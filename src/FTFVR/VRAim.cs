// Replacement for Camera.ScreenPointToRay / ViewportPointToRay in game code: in VR the ray comes from the
// right controller (the game always asks for the screen centre: the cursor is locked).
using System;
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

        // The hand may point across the player's own body (turned hips, hand at the side): the game's ray would stop at its collider. Start behind it.
        public static Ray PastBody(Ray r)
        {
#if EP1
            // lying in bed: the edge of the bed itself (which can be clicked too) is between a low hand and the alarm clock
            RaycastHit bed;
            if (InBed() && Physics.Raycast(r, out bed, 1f) && bed.collider.name.StartsWith("Bed", StringComparison.Ordinal)) return Past(bed.collider, r, 3f);
#endif
            GameObject body = Episode.Walker;
            Collider c = body != null && body.activeInHierarchy ? body.GetComponent<Collider>() : null;
            RaycastHit h;
            const float reach = 3f;
            if (c == null || !c.enabled || !c.Raycast(r, out h, reach)) return r;
            return Past(c, r, reach);
        }

#if EP1
        private static sleepCamRaycast bedPlayer;
        private static bool InBed()
        {
            GameObject walker = Episode.Walker;
            if (walker != null && walker.activeInHierarchy) return false;
            if (bedPlayer == null && Camera.main != null) bedPlayer = Camera.main.GetComponentInParent<sleepCamRaycast>();
            return bedPlayer != null && bedPlayer.isActiveAndEnabled;
        }
#endif

        // the same ray from the point where it leaves the collider
        private static Ray Past(Collider c, Ray r, float reach)
        {
            RaycastHit h;
            if (!c.Raycast(new Ray(r.origin + r.direction * reach, -r.direction), out h, reach)) return r;
            return new Ray(h.point + r.direction * 0.01f, r.direction);
        }

        public static Ray ScreenPointToRay(Camera cam, Vector3 pos)
        {
            return Use ? PastBody(Current) : cam.ScreenPointToRay(pos);
        }

        public static Ray ViewportPointToRay(Camera cam, Vector3 pos)
        {
            return Use ? PastBody(Current) : cam.ViewportPointToRay(pos);
        }
    }
}
