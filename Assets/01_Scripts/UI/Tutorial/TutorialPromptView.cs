using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 튜토리얼 화면 안내(예: "WASD로 이동하기")와 미니맵 아래 목표 문구("표시 지점으로 이동하기")의 표시만 담당한다.
    // 문구 자체는 TutorialFlow의 각 단계(인스펙터)에서 넘어온다. 여기에는 문구를 적지 않는다.
    public class TutorialPromptView : MonoBehaviour
    {
        [Header("화면 안내 (왼쪽 대사 아래)")]
        [SerializeField] private GameObject _promptRoot;
        [SerializeField] private TMP_Text _promptText;

        [Header("목표 (미니맵 아래)")]
        [SerializeField] private GameObject _objectiveRoot;
        [SerializeField] private TMP_Text _objectiveText;

        // 빈 문구는 해당 표시를 숨긴다.
        public void Show(string prompt, string objective)
        {
            Apply(_promptRoot, _promptText, prompt);
            if (_promptRoot != null && _promptText != null) TutorialGuideStyle.Keys((RectTransform)_promptRoot.transform, _promptText, prompt);
            // 목표는 따로 띄우지 않고 HUD "다음 목적지" 아래 문구를 바꿔 쓴다 (둘이 겹쳐 보이던 문제). 빈 문구면 앞 목표를 그대로 둔다
            Apply(_objectiveRoot, _objectiveText, null);
            if (!string.IsNullOrEmpty(objective)) MinimapObjectiveTracker.ObjectiveOverride = objective;
        }

        public void Hide()
        {
            Show(null, null);
        }

        // 씬에 화면 안내용 캔버스가 없을 때 코드로 만든다. (프리팹을 씬에 따로 넣지 않아도 튜토리얼이 돌아가게 하려는 용도)
        public static TutorialPromptView CreateRuntime()
        {
            var canvasGo = new GameObject("TutorialCanvas", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var view = canvasGo.AddComponent<TutorialPromptView>();

            view._promptRoot = MakePanel(canvasGo.transform, "Prompt", new Vector2(0f, 1f), new Vector2(36f, -455f), new Vector2(470f, 80f), 26, TextAlignmentOptions.Left, out view._promptText);
            view._objectiveRoot = MakePanel(canvasGo.transform, "Objective", new Vector2(0f, 1f), new Vector2(36f, -265f), new Vector2(470f, 42f), 23, TextAlignmentOptions.Left, out view._objectiveText);

            view._promptRoot.SetActive(false);
            view._objectiveRoot.SetActive(false);
            return view;
        }

        private static GameObject MakePanel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize, TextAlignmentOptions align, out TMP_Text text)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(anchor.x, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            TutorialGuideStyle.Panel(rt);
            go.GetComponent<Image>().raycastTarget = false;

            var tgo = new GameObject("Text", typeof(RectTransform));
            tgo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16f, 4f);
            trt.offsetMax = new Vector2(-16f, -4f);
            var t = tgo.AddComponent<TextMeshProUGUI>();
            t.font = TutorialGuideStyle.Font();
            t.fontSize = fontSize;
            t.enableAutoSizing = true;
            t.fontSizeMin = 20f;
            t.fontSizeMax = fontSize;
            t.alignment = align;
            t.color = Color.white;
            t.raycastTarget = false;
            text = t;
            return go;
        }

        private void Awake()
        {
            StyleExisting(_promptRoot, _promptText, -455f, 80f, 26f);
            StyleExisting(_objectiveRoot, _objectiveText, -265f, 42f, 23f);
            Hide();
        }

        private static void StyleExisting(GameObject root, TMP_Text text, float y, float height, float fontSize)
        {
            if (root == null || text == null) return;
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(36f, y);
            rect.sizeDelta = new Vector2(470f, height);
            TutorialGuideStyle.Panel(rect);
            text.font = TutorialGuideStyle.Font();
            text.fontSize = fontSize;
            text.fontSizeMax = fontSize;
            text.fontSizeMin = 20f;
            text.enableAutoSizing = true;
            text.alignment = TextAlignmentOptions.MidlineLeft;
        }

        private static void Apply(GameObject root, TMP_Text text, string value)
        {
            bool visible = !string.IsNullOrEmpty(value);

            if (text != null && visible)
            {
                text.text = value;
            }

            GameObject target = root != null ? root : text != null ? text.gameObject : null;

            if (target != null)
            {
                target.SetActive(visible);
            }
        }
    }
}
