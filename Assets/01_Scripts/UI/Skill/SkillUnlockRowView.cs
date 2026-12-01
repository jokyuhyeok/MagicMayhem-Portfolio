using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UI.Common;

namespace UI.Skill
{
    public class SkillUnlockRowView : MonoBehaviour
    {
        [SerializeField] private RectTransform _line, _band, _iconRoot, _streak;
        [SerializeField] private RectTransform _background;
        [SerializeField] private Image _icon, _iconGlow;
        [SerializeField] private RectTransform _orbitLightPivot;
        [SerializeField] private TMP_Text _title, _keyText;
        [SerializeField] private Image[] _enhanceIcons;
        [SerializeField] private CanvasGroup _content;
        [SerializeField] private GameObject _centerLine; // 띠 가운데 선. 빛줄기가 이 선을 따라 지나간 뒤 꺼짐
        private string _titleTemplate, _keyTemplate;
        private Vector2 _contentPosition;
        private bool _orbiting;

        private void Update()
        {
            if (_orbiting && _orbitLightPivot != null)
            {
                _orbitLightPivot.Rotate(Vector3.forward, -60f * Time.unscaledDeltaTime, Space.Self);
            }
        }

        private void OnDisable()
        {
            _orbiting = false;
            if (_orbitLightPivot != null)
            {
                _orbitLightPivot.gameObject.SetActive(false);
            }
        }

        public void Prepare(SkillUIData data)
        {
            if (_titleTemplate == null)
            {
                _titleTemplate = _title.text;
                _keyTemplate = _keyText.text;
                _contentPosition = ((RectTransform)_content.transform).anchoredPosition;
            }

            _title.text = _titleTemplate.Replace("{Skill_Name}", data.SkillName);
            _keyText.text = _keyTemplate.Replace("{Skill_Key}", data.Key.ToString());
            _icon.sprite = data.Icon;
            for (int i = 0; i < _enhanceIcons.Length; i++)
            {
                var sprite = data.EnhanceIcons != null && i < data.EnhanceIcons.Length ? data.EnhanceIcons[i] : null;
                _enhanceIcons[i].sprite = sprite;
                _enhanceIcons[i].gameObject.SetActive(sprite != null);
            }

            _line.gameObject.SetActive(true);
            _centerLine.SetActive(true);
            _line.localScale = new Vector3(0, 1, 1);
            if (_background != null)
            {
                _background.localScale = new Vector3(0, 1, 1);
            }
            _band.localScale = new Vector3(1, 0, 1);
            _iconRoot.localScale = Vector3.zero;
            _icon.canvasRenderer.SetAlpha(0);
            _orbiting = false;
            if (_orbitLightPivot != null)
            {
                _orbitLightPivot.localRotation = Quaternion.identity;
                _orbitLightPivot.gameObject.SetActive(false);
            }
            _iconGlow.canvasRenderer.SetAlpha(0);
            _content.alpha = 0;
            _streak.gameObject.SetActive(false);
        }

        public async UniTask PlayAsync(UnlockEffectSettings e, CancellationToken token)
        {
            await UIRevealEffect.TweenAsync(e.LineDuration, k =>
            {
                _line.localScale = new Vector3(k, 1, 1);
                if (_background != null)
                {
                    _background.localScale = new Vector3(k, 1, 1);
                }
            }, token);
            await UIRevealEffect.TweenAsync(e.BandDuration, k =>
            {
                _band.localScale = new Vector3(1, k, 1);
                _iconRoot.localScale = Vector3.one * k;
                _line.localScale = new Vector3(1, 1 - k, 1);
            }, token);
            _icon.canvasRenderer.SetAlpha(1);
            _orbiting = _orbitLightPivot != null;
            if (_orbiting)
            {
                _orbitLightPivot.gameObject.SetActive(true);
            }
            await UIRevealEffect.TweenAsync(e.FlashDuration, k =>
            {
                _iconGlow.canvasRenderer.SetAlpha(Mathf.Lerp(1, e.GlowRest, k));
                _iconRoot.localScale = Vector3.one * (1 + 0.1f * Mathf.Sin(k * Mathf.PI));
            }, token);
            await UIRevealEffect.TweenAsync(e.ContentDuration, k =>
            {
                _content.alpha = k;
                ((RectTransform)_content.transform).anchoredPosition = _contentPosition + Vector2.down * (12 * (1 - k));
            }, token);
            float range = (((RectTransform)transform).rect.width + _streak.rect.width) / 2;
            _streak.gameObject.SetActive(true);
            await UIRevealEffect.TweenAsync(e.StreakDuration, k =>
                _streak.anchoredPosition = new Vector2(Mathf.Lerp(-range, range, k), 0), token);
            _streak.gameObject.SetActive(false);
            _centerLine.SetActive(false);
        }
    }
}
