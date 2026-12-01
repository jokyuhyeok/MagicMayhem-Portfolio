using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    internal static class TutorialGuideStyle
    {
        public static RectTransform Rect(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            return rect;
        }

        public static void Panel(RectTransform rect, string materialName = "ApprovedTutorialGlass")
        {
            Image image = rect.GetComponent<Image>();
            if (image == null) image = rect.gameObject.AddComponent<Image>();
            image.sprite = null;
            image.color = Color.white;
            image.material = Resources.Load<Material>(materialName);
            image.raycastTarget = false;
        }

        public static TMP_FontAsset Font()
        {
            NpcDialogueView dialogue = Object.FindFirstObjectByType<NpcDialogueView>(FindObjectsInactive.Include);
            TMP_Text sample = dialogue != null ? dialogue.GetComponentInChildren<TMP_Text>(true) : null;
            return sample != null && sample.font != null ? sample.font : TMP_Settings.defaultFontAsset;
        }

        public static TMP_Text Text(string name, Transform parent, float fontSize)
        {
            RectTransform rect = Rect(name, parent, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(22f, 10f);
            rect.offsetMax = new Vector2(-22f, -10f);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = Font();
            text.fontSize = fontSize;
            text.enableAutoSizing = true;
            text.fontSizeMin = 21f;
            text.fontSizeMax = fontSize;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        public static void Keys(RectTransform panel, TMP_Text text, string prompt, float padding = 26f)
        {
            RemoveLayoutChild(panel, "InputKeys");
            RemoveLayoutChild(panel, "KeyDivider");

            Vector2 textOffset = text.rectTransform.offsetMin;
            string key = Key(prompt);
            if (key.Length == 0)
            {
                textOffset.x = padding;
                text.rectTransform.offsetMin = textOffset;
                return;
            }

            bool isMovement = key == "WASD";
            bool isSkillWindowClose = key == "ESC" && prompt.Contains("K 또는");
            float keyWidth = KeyWidth(key, isSkillWindowClose);
            RectTransform root = Rect("InputKeys", panel, new Vector2(keyWidth, 64f));
            root.anchorMin = root.anchorMax = new Vector2(0f, 0.5f);
            root.anchoredPosition = new Vector2(padding + keyWidth * 0.5f, 0f);
            if (isMovement)
            {
                AddKey(root, "W", 0f, 17f, 30f);
                AddKey(root, "A", -33f, -17f, 30f);
                AddKey(root, "S", 0f, -17f, 30f);
                AddKey(root, "D", 33f, -17f, 30f);
            }
            else if (isSkillWindowClose)
            {
                AddKey(root, "K", -51f, 0f, 40f);
                AddKey(root, "ESC", 42f, 0f, 58f);

                TMP_Text connector = Text("KeyAlternative", root, 18f);
                RectTransform connectorRect = connector.rectTransform;
                connectorRect.anchorMin = connectorRect.anchorMax = new Vector2(0.5f, 0.5f);
                connectorRect.sizeDelta = new Vector2(28f, 26f);
                connectorRect.anchoredPosition = new Vector2(-9f, 0f);
                connector.enableAutoSizing = false;
                connector.alignment = TextAlignmentOptions.Center;
                connector.text = "/";
            }
            else
            {
                AddKey(root, key, 0f, 0f, keyWidth);
            }

            RectTransform line = Rect("KeyDivider", panel, new Vector2(1f, 42f));
            line.anchorMin = line.anchorMax = new Vector2(0f, 0.5f);
            line.anchoredPosition = new Vector2(padding + keyWidth + 14f, 0f);
            var image = line.gameObject.AddComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0.5f);
            image.raycastTarget = false;

            textOffset.x = line.anchoredPosition.x + 16f;
            text.rectTransform.offsetMin = textOffset;
        }

        private static float KeyWidth(string key, bool isSkillWindowClose)
        {
            if (isSkillWindowClose)
            {
                return 142f;
            }

            return key switch
            {
                "WASD" => 96f,
                "LMB" or "RMB" or "MMB" => 54f,
                "Shift" or "Space" => 78f,
                "Tab" or "ESC" => 58f,
                _ => 40f,
            };
        }

        private static void RemoveLayoutChild(RectTransform panel, string childName)
        {
            Transform child = panel.Find(childName);
            if (child == null)
            {
                return;
            }

            child.gameObject.SetActive(false);
            child.name = childName + "_Removed";
            Object.Destroy(child.gameObject);
        }

        private static void AddKey(Transform parent, string key, float x, float y, float width)
        {
            RectTransform rect = Rect("Key_" + key, parent, new Vector2(width, 30f));
            rect.anchoredPosition = new Vector2(x, y);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = Resources.Load<Sprite>("TutorialKeys/Key_" + key);
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private static string Key(string prompt)
        {
            if (string.IsNullOrEmpty(prompt)) return string.Empty;
            if (prompt.Contains("WASD")) return "WASD";
            foreach (string key in new[] { "Space", "Shift", "ESC", "Tab" })
            {
                if (prompt.IndexOf(key, System.StringComparison.OrdinalIgnoreCase) >= 0) return key;
            }
            if (prompt.Contains("왼쪽")) return "LMB";
            if (prompt.Contains("오른쪽")) return "RMB";
            if (prompt.Contains("휠")) return "MMB";
            foreach (string key in new[] { "C", "K", "Q", "E", "R", "F" })
            {
                if (prompt.Contains(key)) return key;
            }
            return string.Empty;
        }
    }
}
