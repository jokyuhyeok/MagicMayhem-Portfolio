using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI.Common
{
    // 버튼에 마우스를 올리면 살짝 커지며 밝아지고, 누르면 눌렸다가 튕기며 돌아온다.
    // 일시정지 중에도 움직이도록 unscaled 시간을 쓴다. 키보드·패드로 선택해도 올린 것과 같게 반응한다.
    [DisallowMultipleComponent]
    public class UIButtonJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler,
        IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        [SerializeField] private float _hoverScale = 1.05f;
        [SerializeField] private float _pressScale = 0.94f;
        [Tooltip("올렸을 때 버튼 위에 겹치는 흰 빛의 세기 (0이면 끔)")]
        [SerializeField, Range(0f, 1f)] private float _hoverGlow = 0.16f;
        [Tooltip("스프링 세기. 클수록 빠르게 따라간다")]
        [SerializeField] private float _stiffness = 420f;
        [Tooltip("감쇠. 작을수록 더 많이 튕긴다")]
        [SerializeField] private float _damping = 20f;

        [SerializeField] private Image _hoverAccent;

        private Selectable _selectable;
        private Image _glow;
        private Vector3 _baseScale;
        private float _scale = 1f;
        private float _velocity;
        private float _glowAlpha;
        private bool _hovered;
        private bool _selected;
        private bool _pressed;

        public static void AddTo(Selectable selectable)
        {
            if (selectable != null && !selectable.TryGetComponent<UIButtonJuice>(out _))
                selectable.gameObject.AddComponent<UIButtonJuice>();
        }

        private void Awake()
        {
            TryGetComponent(out _selectable);
            _baseScale = transform.localScale;
            if (_hoverGlow > 0f && TryGetComponent(out Image source) && source.sprite != null)
                _glow = CreateGlow(source);
        }

        private void OnDisable()
        {
            _hovered = _selected = _pressed = false;
            _scale = 1f;
            _velocity = 0f;
            _glowAlpha = 0f;
            transform.localScale = _baseScale;
            ApplyGlow();
            if (_hoverAccent != null) _hoverAccent.enabled = false;
        }

        private bool Usable => _selectable == null || _selectable.IsInteractable();

        public void OnPointerEnter(PointerEventData eventData) => _hovered = true;
        public void OnPointerExit(PointerEventData eventData) { _hovered = false; _pressed = false; }
        public void OnSelect(BaseEventData eventData) => _selected = true;
        public void OnDeselect(BaseEventData eventData) => _selected = false;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && Usable) _pressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_pressed) return;
            _pressed = false;
            // 손을 떼는 순간 바깥으로 튕겨 나가는 힘을 준다
            _velocity += 3.5f;
        }

        // 창이 열릴 때 delay 뒤에 작게 시작해 튀어나온다 (UIPanelTransition이 차례로 부른다)
        public void PopIn(float delay)
        {
            _popDelay = Mathf.Max(0f, delay);
            _scale = 0f;
            _velocity = 0f;
        }

        private float _popDelay;

        private void Update()
        {
            bool usable = Usable;
            if (_hoverAccent != null) _hoverAccent.enabled = usable && _hovered;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            if (_popDelay > 0f)
            {
                _popDelay -= dt;
                transform.localScale = _baseScale * 0.001f;
                if (_popDelay > 0f) return;
                _scale = 0.6f;
                _velocity = 6f;
            }
            bool active = usable && (_hovered || _selected);
            float target = _pressed ? _pressScale : active ? _hoverScale : 1f;

            _velocity += (target - _scale) * _stiffness * dt;
            _velocity *= Mathf.Exp(-_damping * dt);
            _scale += _velocity * dt;
            transform.localScale = _baseScale * _scale;

            float glowTarget = active ? (_pressed ? _hoverGlow * 1.6f : _hoverGlow) : 0f;
            _glowAlpha = Mathf.MoveTowards(_glowAlpha, glowTarget, dt * 2.5f);
            ApplyGlow();
        }

        private void ApplyGlow()
        {
            if (_glow == null) return;
            _glow.enabled = _glowAlpha > 0.001f;
            _glow.color = new Color(1f, 1f, 1f, _glowAlpha);
        }

        private Image CreateGlow(Image source)
        {
            var go = new GameObject("HoverGlow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            // 버튼 배경 바로 위, 글자 아래에 깔리도록 첫 자식으로 둔다
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = go.GetComponent<Image>();
            image.sprite = source.sprite;
            image.type = source.type;
            image.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            image.preserveAspect = source.preserveAspect;
            image.raycastTarget = false;
            image.color = new Color(1f, 1f, 1f, 0f);
            image.enabled = false;
            return image;
        }
    }
}
