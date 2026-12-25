// Control hints of Episodes 2 - 4 with controller buttons instead of keys. The game writes keys in brackets ("[G] Throw", "[RMB hold] Use")
// in the player's language, so the brackets are rebuilt from the hint's key and the rest of each line stays as translated.
#if EP1
namespace FTFVR
{
    // Episode 1 has its hints written into the code: "[G] to Throw", in the Russian translation "Нажмите [ЛКМ], чтобы спрятаться"
    internal static partial class Hints
    {
        public static bool Is(string s) { return s != null && s.IndexOf('[') >= 0 && label.IsMatch(s); }

        public static string Get(string s) { return s == null || !Plugin.CfgHints.Value ? s : Buttons(s); }
    }
}
#else
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace FTFVR
{
    internal static partial class Hints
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
#if !EP4
            { "GetOut", new[] { "Space" } }, { "carGetOut", new[] { "Space" } }, { "ThrowAndDrink", new[] { "G", "Mouse1" } }, { "ESCtoTextAndy", new[] { "Escape" } },
            { "WASDtoRide", new[] { "stickL" } }, { "PetSnuggy", new[] { "Mouse0" } }, { "CollectItem", new[] { "Mouse0" } }, { "ClickToTalk", new[] { "Mouse0" } },
#endif
            { "WASDtoDrive", new[] { "stickL" } }, { "Zoom", new[] { "stickR" } }, { "ZoomClean", new[] { "Mouse0", "stickR" } },
        };
        private static readonly Regex bracket = new Regex(@"\[[^\]\n]*\]");
        private static readonly HashSet<string> logged = new HashSet<string>();

        public static void Apply(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(F2FLocalizedText), "GetLocalizedText"), null, new HarmonyMethod(typeof(Hints), "Postfix"));
        }

        private static void Postfix(object[] __args, ref string __result)
        {
            if (!VRMod.Active || __args.Length < 2 || !Plugin.CfgHints.Value) return;
            string table = __args[0] as string, key = __args[1] as string;
            if (table == null || key == null || !table.EndsWith("_controls", System.StringComparison.OrdinalIgnoreCase)) return;
            __result = Get(key, __result);
        }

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
    }
}
#endif

namespace FTFVR
{
    internal static partial class Hints
    {
#if !EP4
        // labels that are part of a scene: "[RMB] Night Mode", "[ESC] to go back", "[SPACE] to Get Up", "[C], чтобы присесть"
        private static readonly System.Text.RegularExpressions.Regex label = new System.Text.RegularExpressions.Regex(
            @"\[\s*(RMB|LMB|ПКМ|ЛКМ|RIGHT CLICK|CLICK|КЛИК|ESC|SPACE|ПРОБЕЛ|C|G)\s*\]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public static void Labels(UnityEngine.Canvas c)
        {
            if (!Plugin.CfgHints.Value) return;
            foreach (TMPro.TMP_Text t in c.GetComponentsInChildren<TMPro.TMP_Text>())
            {
                string s = Label(t, t.text);
                if (s == null) continue;
                t.enableWordWrapping = false;
                t.text = s;
            }
            foreach (UnityEngine.UI.Text t in c.GetComponentsInChildren<UnityEngine.UI.Text>())
            {
                string s = Label(t, t.text);
                if (s == null) continue;
                t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Overflow;
                t.text = s;
            }
        }

        private static string Buttons(string s)
        {
            bool ru = System.Text.RegularExpressions.Regex.IsMatch(s, "[а-яА-Я]{3}");
            return label.Replace(s, m =>
            {
                string k = m.Groups[1].Value.ToUpperInvariant();
                switch (k)
                {
                    case "RMB": case "ПКМ": case "RIGHT CLICK": k = "Mouse1"; break;
                    case "ESC": k = "Escape"; break;
                    case "SPACE": case "ПРОБЕЛ": k = "Space"; break;
                    case "C": k = "LeftControl"; break;
                    case "G": break;
                    default: k = "Mouse0"; break;
                }
                return "[" + Name(k, ru) + "]";
            });
        }

        private static string Label(UnityEngine.Component t, string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('[') < 0 || !label.IsMatch(s)) return null;
            string r = Buttons(s);
            Plugin.Log.LogInfo("Hint label " + Plugin.Path(t.transform) + ": " + s + " -> " + r);
            return r;
        }
#endif

        private static string Name(string key, bool ru)
        {
            if (key == "stickL") return ru ? "Левый стик" : "Left stick";
            if (key == "stickR") return ru ? "Правый стик вверх/вниз" : "Right stick up/down";
            UnityEngine.KeyCode code = (UnityEngine.KeyCode)System.Enum.Parse(typeof(UnityEngine.KeyCode), key);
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
