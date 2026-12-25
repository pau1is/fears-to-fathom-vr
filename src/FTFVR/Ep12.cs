// Episodes 1 and 2: what the shared code asks about the game.
#if EP1 || EP2
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static class Episode
    {
#if EP2
        public static GameObject Walker { get { return Locomotion.Fpc != null ? Locomotion.Fpc.gameObject : null; } }
        private static readonly FieldInfo fPhone = AccessTools.Field(typeof(FirstPersonController), "escPhoneManager");
        public static bool FpcCanMove(FirstPersonController p)
        {
            escPhone ph = fPhone != null ? fPhone.GetValue(p) as escPhone : null;
            return ph == null || !ph.isPaused;
        }
#else
        public static GameObject Walker { get { return Locomotion.Player != null ? Locomotion.Player.gameObject : null; } }
#endif
        public static void Apply(Harmony h) { }
        public static void Update() { }
        public static bool TurnSeat(Transform space, float degrees) { return false; }
        public static void OnRecenter() { }
        public static bool? MenuContext() { return null; }
    }
}
#endif
