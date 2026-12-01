using UnityEngine;
using UnityEngine.UI;

namespace UI.Common
{
    [DisallowMultipleComponent]
    public class HudFillGlint : MonoBehaviour
    {
        [SerializeField] private Image _fill;
        [SerializeField] private RectTransform _glint;
        [SerializeField] private CanvasGroup _glow;

        private void LateUpdate()
        {
            Refresh();
        }

        public void Refresh()
        {
            if (_fill == null || _glint == null || _glow == null)
            {
                return;
            }

            bool visible = _fill.isActiveAndEnabled && _fill.fillAmount > 0f && _fill.fillAmount < 1f;
            _glow.alpha = visible ? 0.86f + Mathf.Sin(Time.unscaledTime * 2.4f) * 0.14f : 0f;
            _glow.interactable = false;
            _glow.blocksRaycasts = false;
            if (!visible)
            {
                return;
            }

            Rect rect = _fill.rectTransform.rect;
            float fraction = _fill.fillOrigin == (int)Image.OriginHorizontal.Right
                ? 1f - _fill.fillAmount : _fill.fillAmount;
            var point = new Vector3(Mathf.Lerp(rect.xMin, rect.xMax, fraction), rect.center.y);
            _glint.position = _fill.rectTransform.TransformPoint(point);
        }
    }
}
