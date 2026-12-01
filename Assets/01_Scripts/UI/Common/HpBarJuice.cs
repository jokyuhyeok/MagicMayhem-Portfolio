using UnityEngine;
using UnityEngine.UI;

namespace UI.Common
{
    // HP 채움(Image.fillAmount)을 지켜보다가 줄어들면
    //  - 줄어든 만큼 뒤에 잔상 바를 남겼다가 잠시 뒤 따라 줄이고
    //  - 채움을 하얗게 번쩍이며
    //  - 지정한 대상을 살짝 흔든다.
    // HP를 넣는 쪽 코드는 그대로 fillAmount만 바꾸면 된다. 회복하면 잔상은 바로 맞춘다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public class HpBarJuice : MonoBehaviour
    {
        [SerializeField] private Color _trailColor = new Color(1f, 0.93f, 0.8f, 0.9f);
        [Tooltip("맞은 뒤 잔상이 줄어들기 시작할 때까지 기다리는 시간")]
        [SerializeField, Min(0f)] private float _trailHold = 0.35f;
        [Tooltip("잔상이 1초에 줄어드는 양 (1 = 바 전체)")]
        [SerializeField, Min(0.01f)] private float _trailSpeed = 0.9f;
        [SerializeField, Min(0f)] private float _flashDuration = 0.14f;
        [Tooltip("흔들 대상. 비우면 흔들지 않는다")]
        [SerializeField] private RectTransform _shakeTarget;
        [Tooltip("바 전체가 한 번에 깎일 때의 흔들림 크기(px). 작게 깎이면 비례해서 줄지만 최소 30%는 흔든다")]
        [SerializeField, Min(0f)] private float _shakeStrength = 10f;
        [SerializeField, Min(0f)] private float _shakeDuration = 0.25f;

        private Image _fill;
        private Image _trail;
        private float _last = -1f;
        private float _trailValue;
        private float _holdUntil;
        private float _flashStart = -1f;
        private Color _flashBase;
        private float _shakeStart = -1f;
        private float _shakeAmount;
        private Vector3 _shakeApplied;

        public static HpBarJuice AddTo(Image fill, RectTransform shakeTarget = null, float shakeStrength = -1f)
        {
            if (fill == null) return null;
            if (!fill.TryGetComponent(out HpBarJuice juice)) juice = fill.gameObject.AddComponent<HpBarJuice>();
            if (shakeTarget != null) juice._shakeTarget = shakeTarget;
            if (shakeStrength >= 0f) juice._shakeStrength = shakeStrength;
            return juice;
        }

        private void Awake()
        {
            _fill = GetComponent<Image>();
            _trail = CreateTrail();
        }

        private void OnDisable()
        {
            EndFlash();
            EndShake();
        }

        private void LateUpdate()
        {
            float now = Time.unscaledTime;
            float value = _fill.fillAmount;
            if (_last < 0f)
            {
                _last = _trailValue = value;
            }
            else if (value < _last - 0.0001f)
            {
                OnDamaged(_last - value, now);
            }
            else if (value > _last)
            {
                // 회복·재사용: 잔상을 바로 맞춘다
                _trailValue = value;
            }
            _last = value;

            if (now >= _holdUntil) _trailValue = Mathf.MoveTowards(_trailValue, value, _trailSpeed * Time.unscaledDeltaTime);
            _trailValue = Mathf.Max(_trailValue, value);

            if (_trail != null)
            {
                // 적 HP 바처럼 채움을 끄고 켜서 숨기는 경우에도 같이 숨는다
                _trail.enabled = _fill.enabled && _fill.gameObject.activeInHierarchy && _trailValue > value + 0.0005f;
                _trail.fillAmount = _trailValue;
            }

            UpdateFlash(now);
            UpdateShake(now);
        }

        private void OnDamaged(float amount, float now)
        {
            // 연속으로 맞는 동안에는 잔상이 기다렸다가 한꺼번에 줄어든다
            _holdUntil = now + _trailHold;
            if (_flashDuration > 0f)
            {
                if (_flashStart < 0f) _flashBase = _fill.color;
                _flashStart = now;
            }
            if (_shakeTarget != null && _shakeStrength > 0f)
            {
                _shakeAmount = Mathf.Max(_shakeAmount * 0.5f, _shakeStrength * Mathf.Clamp(amount * 4f, 0.3f, 1f));
                _shakeStart = now;
            }
        }

        private void UpdateFlash(float now)
        {
            if (_flashStart < 0f) return;
            float t = (now - _flashStart) / _flashDuration;
            if (t >= 1f)
            {
                EndFlash();
                return;
            }
            _fill.color = Color.Lerp(Color.white, _flashBase, t * t);
        }

        private void EndFlash()
        {
            if (_flashStart < 0f) return;
            _fill.color = _flashBase;
            _flashStart = -1f;
        }

        private void UpdateShake(float now)
        {
            if (_shakeStart < 0f) return;
            float t = (now - _shakeStart) / _shakeDuration;
            if (t >= 1f)
            {
                EndShake();
                return;
            }
            float falloff = (1f - t) * (1f - t);
            var offset = new Vector3(Mathf.Sin(now * 95f), Mathf.Cos(now * 77f) * 0.6f, 0f) * (_shakeAmount * falloff);
            // 다른 코드가 위치를 바꿔도 덮어쓰지 않도록 직전에 더한 만큼만 빼고 다시 더한다
            _shakeTarget.localPosition += offset - _shakeApplied;
            _shakeApplied = offset;
        }

        private void EndShake()
        {
            if (_shakeTarget != null) _shakeTarget.localPosition -= _shakeApplied;
            _shakeApplied = Vector3.zero;
            _shakeStart = -1f;
            _shakeAmount = 0f;
        }

        private Image CreateTrail()
        {
            var source = (RectTransform)_fill.transform;
            if (source.parent == null) return null;
            var go = new GameObject(_fill.name + "_Trail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.layer = _fill.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(source.parent, false);
            rect.anchorMin = source.anchorMin;
            rect.anchorMax = source.anchorMax;
            rect.pivot = source.pivot;
            rect.anchoredPosition = source.anchoredPosition;
            rect.sizeDelta = source.sizeDelta;
            rect.localRotation = source.localRotation;
            rect.localScale = source.localScale;
            // 채움 바로 뒤에 그려지게 한다
            rect.SetSiblingIndex(source.GetSiblingIndex());

            var image = go.GetComponent<Image>();
            image.sprite = _fill.sprite;
            image.type = Image.Type.Filled;
            image.fillMethod = _fill.fillMethod;
            image.fillOrigin = _fill.fillOrigin;
            image.fillClockwise = _fill.fillClockwise;
            image.preserveAspect = _fill.preserveAspect;
            image.pixelsPerUnitMultiplier = _fill.pixelsPerUnitMultiplier;
            image.material = _fill.material != null && _fill.material != Canvas.GetDefaultCanvasMaterial() ? _fill.material : null;
            image.color = _trailColor;
            image.raycastTarget = false;
            image.fillAmount = _fill.fillAmount;
            image.enabled = false;
            return image;
        }
    }
}
