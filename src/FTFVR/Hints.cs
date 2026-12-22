// Control hints of Episode 4 with controller buttons instead of keys. The game writes keys in brackets ("[G] Throw", "[RMB hold] Use")
// in the player's language, so the brackets are rebuilt from the hint's key and the rest of each line stays as translated.
#if EP4
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FTFVR
{
    internal static class Hints
    {
        // hint -> what each line's bracket stands for
        private static readonly Dictionary<string, string[]> lines = new Dictionary<string, string[]>
        {
            { "BinocularsUse", new[] { "G", "Mouse1" } }, { "ThrowAndUse", new[] { "G", "Mouse1" } }, { "FlashlightUse", new[] { "G", "F" } },
            { "Gas", new[] { "G", "Mouse0" } }, { "GtoThrow", new[] { "G" } }, { "Match", new[] { "G", "Mouse1", "Mouse0" } }, { "Wood", new[] { "G", "Mouse1" } },
            { "ClickPicture", new[] { "Mouse0" } }, { "ClickToPee", new[] { "Mouse0" } }, { "Sip", new[] { "Mouse1" } },
            { "Sleep", new[] { "Mouse0" } }, { "SleepHide", new[] { "Mouse0", "Mouse1" } },
            { "Seq6BinoUse", new[] { "Mouse1" } }, { "Seq6BinoUse2", new[] { "Mouse1", "Space" } },
            { "GetOff", new[] { "Space" } }, { "GetUp", new[] { "Space" } }, { "SpaceGetBack", new[] { "Space" } }, { "SpacePee", new[] { "Space" } }, { "TakePhoto", new[] { "Space" } },
            { "EscToRead", new[] { "Escape" } }, { "Crouch", new[] { "C" } }, { "ShiftToSprint", new[] { "LeftShift" } },
            { "WASDtoDrive", new[] { "stickL" } }, { "Zoom", new[] { "stickR" } }, { "ZoomClean", new[] { "Mouse0", "stickR" } },
        };
        private static readonly Regex bracket = new Regex(@"\[[^\]\n]*\]");
        private static readonly HashSet<string> logged = new HashSet<string>();

        public static string Get(string key, string text)
        {
            if (text == null) return null;
            string[] k;
            string r = text;
            if (lines.TryGetValue(key, out k))
            {
                int i = 0;
                bool ru = Regex.IsMatch(text, "[а-яА-Я]");
                r = bracket.Replace(text, m => i < k.Length ? "[" + Name(k[i++], ru) + "]" : m.Value);
            }
            if (logged.Add(key)) Plugin.Log.LogInfo("Hint " + key + ": " + text.Replace("\n", "\\n") + " -> " + r.Replace("\n", "\\n"));
            return r;
        }

        private static string Name(string key, bool ru)
        {
            if (key == "stickL") return ru ? "Левый стик" : "Left stick";
            if (key == "stickR") return ru ? "Правый стик вверх/вниз" : "Right stick up/down";
            KeyCode code = (KeyCode)System.Enum.Parse(typeof(KeyCode), key);
            string b = InputShim.ButtonFor(code);
            switch (b)
            {
                case "RightTrigger": return ru ? "Правый курок" : "Right trigger";
                case "LeftTrigger": return ru ? "Левый курок" : "Left trigger";
                case "RightGrip": return ru ? "Правый захват" : "Right grip";
                case "LeftGrip": return ru ? "Левый захват" : "Left grip";
                case "RightStickClick": return ru ? "Нажать правый стик" : "Right stick click";
                case "LeftStickClick": return ru ? "Нажать левый стик" : "Left stick click";
                case null: return key;
                default: return b;
            }
        }
    }
}
#endif
