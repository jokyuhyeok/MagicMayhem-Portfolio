using System;
using TMPro;
using UnityEngine;

namespace UI
{
    // 상호작용할 수 있을 때 플레이어 오른쪽에 뜨는 "[F] 결계 열기" 같은 안내.
    // Interactable이 Resources/InteractionPrompt 프리팹으로 만들어 쓰고, 상호작용할 수 있을 때만 켠다.
    // 화면 공간 캔버스에 그리며, 정해 준 월드 위치(플레이어 머리 높이)의 카메라 기준 오른쪽에 붙인다. 뾰족한 끝이 플레이어를 가리킨다
    public class InteractionPromptView : MonoBehaviour
    {
        private const string PrefabPath = "InteractionPrompt";

        // 뾰족한 끝 쪽 여백, 키 칸 너비, 키와 문구 사이, 흐려지는 쪽 여백
        private const float PadLeft = 40f;
        private const float KeyWidth = 48f;
        private const float Gap = 12f;
        private const float PadRight = 36f;

        [SerializeField] private RectTransform _panel;
        [SerializeField] private RectTransform _keyPill;
        [SerializeField] private TMP_Text _keyLabel;
        [SerializeField] private TMP_Text _label;
        [Tooltip("기준 위치에서 카메라 오른쪽으로 띄울 거리 (m)")]
        [SerializeField] private float _sideOffset = 0.45f;
        [Tooltip("화면 가장자리에서 떨어질 최소 거리 (1080p 기준)")]
        [SerializeField] private float _edgeMargin = 40f;

        private Func<Vector3> _anchor;
        private Canvas _canvas;

        public static InteractionPromptView Create(Transform parent, string text, string key, Func<Vector3> anchor)
        {
            var prefab = Resources.Load<InteractionPromptView>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[InteractionPrompt] Resources/{PrefabPath} 프리팹이 없습니다");
                return null;
            }

            InteractionPromptView view = Instantiate(prefab, parent, false);
            view.name = "InteractionPrompt";
            view.Bind(text, key, anchor);
            return view;
        }

        private void Awake()
        {
            _canvas = GetComponent<Canvas>();
        }

        public void Bind(string text, string key, Func<Vector3> anchor)
        {
            _anchor = anchor;
            if (_keyLabel != null) _keyLabel.text = key;
            if (_label == null || _panel == null) return;

            // 문구 길이에 맞춰 안내 너비를 정한다
            _label.text = text;
            float textWidth = Mathf.Ceil(_label.GetPreferredValues(text).x) + 4f;
            float width = PadLeft + KeyWidth + Gap + textWidth + PadRight;
            float left = -width * 0.5f;
            _panel.sizeDelta = new Vector2(width, _panel.sizeDelta.y);
            float keyX = left + PadLeft + KeyWidth * 0.5f;
            if (_keyPill != null) _keyPill.anchoredPosition = new Vector2(keyX, _keyPill.anchoredPosition.y);
            if (_keyLabel != null) _keyLabel.rectTransform.anchoredPosition = new Vector2(keyX, _keyLabel.rectTransform.anchoredPosition.y);
            var labelRect = _label.rectTransform;
            labelRect.sizeDelta = new Vector2(textWidth, labelRect.sizeDelta.y);
            labelRect.anchoredPosition = new Vector2(left + PadLeft + KeyWidth + Gap + textWidth * 0.5f, labelRect.anchoredPosition.y);
        }

        private void OnEnable() => Place();

        private void LateUpdate() => Place();

        private void Place()
        {
            if (_panel == null || _anchor == null) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 screen = cam.WorldToScreenPoint(_anchor() + cam.transform.right * _sideOffset);
            bool visible = screen.z > 0f;
            if (_panel.gameObject.activeSelf != visible) _panel.gameObject.SetActive(visible);
            if (!visible) return;

            // 패널 기준점은 왼쪽 가운데 (뾰족한 끝)
            float scale = _canvas != null ? _canvas.scaleFactor : 1f;
            float width = _panel.sizeDelta.x * scale;
            float halfHeight = _panel.sizeDelta.y * 0.5f * scale;
            float margin = _edgeMargin * scale;
            float x = Mathf.Clamp(screen.x, margin, Screen.width - width - margin);
            float y = Mathf.Clamp(screen.y, halfHeight + margin, Screen.height - halfHeight - margin);
            _panel.position = new Vector3(x, y, 0f);
        }
    }
}
