using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace XInvaderThai
{
    // Keeps Thai inside its box. The game's boxes were laid out for its own languages; when a Thai line wraps
    // into more lines than it was written with (so it grows past the box), or a one-line label gets wider than
    // its box, the text gets TMP auto-size between its own size and 60% of it. Boxes that grow with their text
    // (ContentSizeFitter) and texts that already auto-size are left alone. Checked twice a second, and only when
    // a text has changed, so the cost is a string scan per visible text.
    internal sealed class FitGuard : MonoBehaviour
    {
        private const float MinScale = 0.6f;
        private readonly Dictionary<int, string> _checked = new Dictionary<int, string>();
        private float _next;

        internal static void Create()
        {
            var go = new GameObject("XInvaderThai.FitGuard");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<FitGuard>();
        }

        private static bool HasThai(string s)
        {
            foreach (char c in s)
            {
                if ((c >= '฀' && c <= '๿') || (c >= '' && c <= ''))
                {
                    return true;
                }
            }
            return false;
        }

        private static int Lines(string s)
        {
            int n = 1;
            foreach (char c in s)
            {
                if (c == '\n')
                {
                    n++;
                }
            }
            return n;
        }

        private void Update()
        {
            if (Time.unscaledTime < _next)
            {
                return;
            }
            _next = Time.unscaledTime + 0.5f;
            if (!Plugin.Ready || !Plugin.IsThai(Settings_static_data.lang))
            {
                return;
            }
            try
            {
                foreach (TMP_Text text in FindObjectsOfType<TMP_Text>())
                {
                    Check(text);
                }
                foreach (Text legacy in FindObjectsOfType<Text>())
                {
                    CheckLegacy(legacy);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Error("FitGuard failed", e);
                enabled = false;
            }
        }

        // Legacy UI Text draws with the game's/OS fonts, which have no PUA glyphs: give it plain Thai.
        private void CheckLegacy(Text legacy)
        {
            string s = legacy.text;
            if (string.IsNullOrEmpty(s))
            {
                return;
            }
            int id = legacy.GetInstanceID();
            if (_checked.TryGetValue(id, out string last) && ReferenceEquals(last, s))
            {
                return;
            }
            string plain = HasThai(s) ? ThaiData.Plain(s) : s;
            if (plain != s)
            {
                legacy.text = plain;
                s = legacy.text;
            }
            _checked[id] = s;
        }

        private void Check(TMP_Text text)
        {
            string s = text.text;
            if (string.IsNullOrEmpty(s) || text.enableAutoSizing)
            {
                return;
            }
            int id = text.GetInstanceID();
            if (_checked.TryGetValue(id, out string last) && ReferenceEquals(last, s))
            {
                return;
            }
            _checked[id] = s;
            if (!HasThai(s) || text.GetComponent<ContentSizeFitter>() != null)
            {
                return;
            }
            Vector2 box = text.rectTransform.rect.size;
            if (box.x < 4f || box.y < 4f)
            {
                return;
            }
            bool overflow;
            if (text.enableWordWrapping)
            {
                text.ForceMeshUpdate();
                overflow = text.textInfo.lineCount > Lines(s) && text.preferredHeight > box.y + 2f;
            }
            else
            {
                overflow = text.preferredWidth > box.x + 2f;
            }
            if (!overflow)
            {
                return;
            }
            if (Lines(s) == 1 && s.IndexOf(' ') < 0 && s.IndexOf('​') < 0)
            {
                text.enableWordWrapping = false;  // one word: shrink it, never break it inside the word
            }
            float size = text.fontSize;
            text.fontSizeMax = size;
            text.fontSizeMin = Mathf.Max(8f, size * MinScale);
            text.enableAutoSizing = true;
            Plugin.Debug($"FitGuard: auto-size '{text.name}' ({box.x:0}x{box.y:0}, {size:0}pt)");
        }
    }
}
