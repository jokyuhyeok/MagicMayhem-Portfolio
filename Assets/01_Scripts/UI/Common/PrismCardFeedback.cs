using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI.Common
{
    // 카드의 뒤집기·리롤 연출은 유지하고 별도 결정 면 레이어만 밝힌다.
    [DisallowMultipleComponent]
    public class PrismCardFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        [SerializeField] private Button _button;
        [SerializeField] private CanvasGroup _interactionGroup;
        [SerializeField] private CanvasGroup _facets;
        [SerializeField] private Graphic[] _stars;
        [SerializeField] private CanvasGroup _sparkles;
        [SerializeField, Min(0.01f)] private float _sparkDuration = 0.48f;
        [SerializeField, Min(0.01f)] private float _fadeDuration = 0.16f;

        private Color[] _starColors;
        private bool _hovered;
        private bool _selected;
        private bool _pressed;
        private float _intensity;
        private float _pulse;
        private float _elapsed;
        private float _sparkElapsed;

        private bool Available => _button != null && _button.isActiveAndEnabled
            && _button.IsInteractable() && (_interactionGroup == null
            || (_interactionGroup.blocksRaycasts && _interactionGroup.interactable && _interactionGroup.alpha > 0.001f));

        private void Awake()
        {
            // Image의 알파 판정 임계값은 프리팹에 저장되지 않으므로 실행 시 적용한다.
            if (_button != null && _button.targetGraphic is Image face)
            {
                face.alphaHitTestMinimumThreshold = 0.15f;
            }

            int count = _stars == null ? 0 : _stars.Length;
            _starColors = new Color[count];
            for (int i = 0; i < count; i++)
            {
                if (_stars[i] != null)
                {
                    _starColors[i] = _stars[i].color;
                }
            }
        }

        private void OnEnable()
        {
            ResetFeedback();
        }

        private void OnDisable()
        {
            ResetFeedback();
        }

        private void ResetFeedback()
        {
            _hovered = false;
            _selected = false;
            _pressed = false;
            _intensity = 0f;
            _pulse = 0f;
            _elapsed = 0f;
            _sparkElapsed = _sparkDuration;
            Apply();
        }

        private void Update()
        {
            if (!Available)
            {
                _hovered = false;
                _selected = false;
                _pressed = false;
                _pulse = 0f;
                _intensity = 0f;
                _sparkElapsed = _sparkDuration;
            }

            float delta = Time.unscaledDeltaTime;
            float target = _hovered || _selected ? 1f : 0f;
            _intensity = Mathf.MoveTowards(_intensity, target, delta / Mathf.Max(0.01f, _fadeDuration));
            _pulse = Mathf.MoveTowards(_pulse, 0f, delta * 4f);
            _elapsed += delta;
            _sparkElapsed += delta;
            Apply();
        }

        private void Apply()
        {
            if (_facets != null)
            {
                float breath = 0.94f + Mathf.Sin(_elapsed * 2.4f) * 0.06f;
                _facets.alpha = Mathf.Clamp01(_intensity * breath * (_pressed ? 0.72f : 1f) + _pulse * 0.45f);
                _facets.blocksRaycasts = false;
                _facets.interactable = false;
            }

            float sparkle = (_hovered || _selected) && Available
                ? Mathf.Sin(Mathf.Clamp01(_sparkElapsed / Mathf.Max(0.01f, _sparkDuration)) * Mathf.PI) : 0f;
            if (_sparkElapsed >= _sparkDuration)
            {
                sparkle = 0f;
            }

            if (_sparkles != null)
            {
                _sparkles.alpha = sparkle;
                _sparkles.interactable = false;
                _sparkles.blocksRaycasts = false;
            }

            if (_starColors == null)
            {
                return;
            }

            for (int i = 0; i < _starColors.Length; i++)
            {
                if (_stars[i] == null)
                {
                    continue;
                }

                Color color = _starColors[i];
                float twinkle = 0.5f + 0.5f * Mathf.Sin(_elapsed * 3f + i * 1.9f);
                color.a *= sparkle * (0.75f + twinkle * 0.25f);
                _stars[i].color = color;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!_hovered && Available)
            {
                _sparkElapsed = 0f;
            }

            _hovered = Available;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            _pressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && Available)
            {
                _pressed = true;
                _pulse = 1f;
                _sparkElapsed = 0f;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (!_selected && !_hovered && Available)
            {
                _sparkElapsed = 0f;
            }

            _selected = Available;
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _selected = false;
            _pressed = false;
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (Available)
            {
                _pulse = 1f;
                _sparkElapsed = 0f;
            }
        }
    }
}
