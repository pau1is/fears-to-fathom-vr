// An on-screen keyboard under the HUD for the text fields of the in-game computer (reports, password, terminal).
// It opens when a text field is clicked; keys are ordinary UI buttons: ray + trigger, or left stick + A.
using UnityEngine;
#if EP3 || EP4
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#endif

namespace FTFVR
{
#if !(EP3 || EP4)
    internal static class VRKeyboard { public static bool IsKey(GameObject g) { return false; } }
#else
    internal static class VRKeyboard
    {
        private const float KeySize = 60f, Gap = 6f;
        private static readonly string[] rows = { "1234567890", "qwertyuiop", "asdfghjkl-", "zxcvbnm.,/" };
#if EP3
        private static readonly string[] rowsRu = { "1234567890-/", "йцукенгшщзхъ", "фывапролджэё", "ячсмитьбю.,!" };    // the Russian translation has words to search for
        private static GameObject latin, russian;
#endif
        private static Canvas canvas;
        private static TMP_InputField field;
        private static Text preview;
        private static Font font;

        public static bool Open { get { return canvas != null && canvas.gameObject.activeSelf; } }
        public static Canvas Canvas { get { return Open ? canvas : null; } }
        public static bool IsKey(GameObject g) { return g != null && g.GetComponent<VRKey>() != null; }

        public static void Update()
        {
            EventSystem es = EventSystem.current;
            GameObject sel = es != null ? es.currentSelectedGameObject : null;
            TMP_InputField f = sel != null ? sel.GetComponent<TMP_InputField>() : null;
            if (f != null && !f.readOnly && f.IsInteractable()) field = f;
            else if (sel != null && !IsKey(sel)) field = null;      // something else was picked
            bool want = field != null && field.isActiveAndEnabled;
            if (!want) field = null;
            if (want && canvas == null) Build();
            if (canvas != null && canvas.gameObject.activeSelf != want) canvas.gameObject.SetActive(want);
            if (want) preview.text = field.contentType == TMP_InputField.ContentType.Password ? new string('*', field.text.Length) : field.text;
        }

        public static void Place()
        {
            if (!Open || VRUI.HudAnchor == null) return;
            Transform a = VRUI.HudAnchor;
            Transform t = canvas.transform;
            float s = 0.62f / (10f * (KeySize + Gap));
            t.localScale = Vector3.one * s;
            t.rotation = a.rotation * Quaternion.Euler(30f, 0f, 0f);
            t.position = a.position - a.up * (Plugin.CfgHudWidth.Value * 0.28f + 0.13f) - a.forward * 0.12f;
            canvas.worldCamera = VRUI.PointerCam;
        }

        public static void Press(string k)
        {
            if (k == "close") { field = null; if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); return; }
#if EP3
            if (k == "lang") { russian.SetActive(latin.activeSelf); latin.SetActive(!latin.activeSelf); return; }
#endif
            if (field == null) return;
            if (k == "enter")
            {
                InputShim.PressKey(KeyCode.Return);
                field.onSubmit.Invoke(field.text);
                field.onEndEdit.Invoke(field.text);
                return;
            }
            string t = field.text;
            if (k == "back") { if (t.Length > 0) field.text = t.Substring(0, t.Length - 1); }
            else
            {
                char c = k == "space" ? ' ' : k[0];
                TMP_InputField.ContentType ct = field.contentType;
                if (ct == TMP_InputField.ContentType.DecimalNumber && (c == '.' || c == ','))
                {
                    // the game compares the text with float.ToString(): Windows' own decimal separator (a comma in Russian). Either key types it.
                    c = System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];
                    if (t.IndexOf(c) >= 0) return;
                }
                else if ((ct == TMP_InputField.ContentType.IntegerNumber || ct == TMP_InputField.ContentType.DecimalNumber) && !char.IsDigit(c) && c != '-') return;
                if (field.characterLimit > 0 && t.Length >= field.characterLimit) return;
                field.text = t + c;
            }
            field.caretPosition = field.text.Length;
        }

        private static void Build()
        {
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            GameObject go = new GameObject("FTFVR_Keyboard", typeof(RectTransform));
            Object.DontDestroyOnLoad(go);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = VRUI.PointerCam;
            canvas.sortingOrder = 31000;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;
            go.AddComponent<GraphicRaycaster>();
            float step = KeySize + Gap, w = 10f * step + Gap, h = 6f * step + Gap;
            ((RectTransform)go.transform).sizeDelta = new Vector2(w, h);
            Panel(go.transform, "Back", new Vector2(w * 0.5f, -h * 0.5f), new Vector2(w, h), new Color(0.05f, 0.05f, 0.06f, 0.92f));
            preview = Label(Panel(go.transform, "Preview", new Vector2(w * 0.5f, -Gap - KeySize * 0.5f), new Vector2(w - 2f * Gap, KeySize), new Color(0f, 0f, 0f, 0.8f)).transform, "");
#if EP3
            latin = Letters(go.transform, rows);
            russian = Letters(go.transform, rowsRu);
            russian.SetActive(false);
            Key(go.transform, "space", "space", 1, 5, 3);
            Key(go.transform, "lang", "РУС/ENG", 4, 5, 2);
#else
            Letters(go.transform, rows);
            Key(go.transform, "space", "space", 1, 5, 5);
#endif
            Key(go.transform, "close", "X", 0, 5, 1);
            Key(go.transform, "back", "<-", 6, 5, 2);
            Key(go.transform, "enter", "Enter", 8, 5, 2);
            SetLayer(go.transform);
        }

        private static GameObject Letters(Transform parent, string[] lines)
        {
            GameObject g = new GameObject("Letters", typeof(RectTransform));
            g.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)g.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;
            for (int r = 0; r < lines.Length; r++)
                for (int i = 0; i < lines[r].Length; i++)
                    Key(g.transform, lines[r][i].ToString(), lines[r][i].ToString(), i, r + 1, 1, 10f / lines[r].Length);
            return g;
        }

        private static void SetLayer(Transform t)
        {
            t.gameObject.layer = VRUI.UILayer;
            foreach (Transform c in t) SetLayer(c);
        }

        private static void Key(Transform parent, string id, string label, int col, int row, int span, float narrow = 1f)
        {
            float step = KeySize + Gap, wide = step * narrow, w = span * wide - Gap;
            Image im = Panel(parent, "Key " + id, new Vector2(Gap + col * wide + w * 0.5f, -Gap - row * step - KeySize * 0.5f), new Vector2(w, KeySize), new Color(0.25f, 0.27f, 0.3f, 1f));
            im.gameObject.AddComponent<VRKey>().Id = id;
            Label(im.transform, label);
        }

        // positions are from the canvas's top left corner
        private static Image Panel(Transform parent, string name, Vector2 centre, Vector2 size, Color c)
        {
            GameObject g = new GameObject(name, typeof(RectTransform));
            g.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)g.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.sizeDelta = size;
            rt.anchoredPosition = centre;
            Image im = g.AddComponent<Image>();
            im.color = c;
            return im;
        }

        private static Text Label(Transform parent, string s)
        {
            GameObject g = new GameObject("Text", typeof(RectTransform));
            g.transform.SetParent(parent, false);
            RectTransform rt = (RectTransform)g.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.sizeDelta = Vector2.zero;
            Text t = g.AddComponent<Text>();
            t.font = font;
            t.fontSize = 32;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.raycastTarget = false;
            t.text = s;
            return t;
        }
    }

    internal class VRKey : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public string Id;
        public void OnPointerClick(PointerEventData e) { VRKeyboard.Press(Id); }
        public void OnPointerEnter(PointerEventData e) { GetComponent<Image>().color = new Color(0.55f, 0.5f, 0.25f, 1f); }
        public void OnPointerExit(PointerEventData e) { GetComponent<Image>().color = new Color(0.25f, 0.27f, 0.3f, 1f); }
    }
#endif
}
