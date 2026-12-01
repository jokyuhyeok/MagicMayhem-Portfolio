using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UI.Common;

namespace UI.Skill
{
    [Serializable]
    public class UnlockEffectSettings
    {
        [Min(0)] public float DimDuration = 0.2f, LineDuration = 0.15f, BandDuration = 0.2f, FlashDuration = 0.35f;
        [Min(0)] public float FlashScale = 2.5f, ContentDuration = 0.3f, StreakDuration = 0.45f, RowDelay = 0.25f, ButtonDuration = 0.2f;
        [Range(0, 1)] public float GlowRest = 0.4f;
    }

    public class SkillUnlockPanelView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _group, _dim, _confirmGroup;
        [SerializeField] private SkillUnlockRowView _rowA, _rowB;
        [SerializeField] private Button _confirm;
        [SerializeField] private UnlockEffectSettings _effect = new();

        public async UniTask ShowAsync(SkillUIData a, SkillUIData b, CancellationToken token, Action onConfirmed = null)
        {
            gameObject.SetActive(true);
            try
            {
                _group.alpha = 1;
                _dim.alpha = _confirmGroup.alpha = 0;
                _confirm.interactable = false;
                _rowA.Prepare(a);
                _rowB.Prepare(b);
                await UIRevealEffect.TweenAsync(_effect.DimDuration, k => _dim.alpha = k, token);
                await UniTask.WhenAll(_rowA.PlayAsync(_effect, token), PlaySecondAsync(token));
                await UIRevealEffect.TweenAsync(_effect.ButtonDuration, k => _confirmGroup.alpha = k, token);
                _confirm.interactable = true;
                await _confirm.OnClickAsync(token);
                _confirm.interactable = false;
                onConfirmed?.Invoke();
                await UIRevealEffect.TweenAsync(_effect.DimDuration, k => _group.alpha = 1 - k, token);
            }
            finally
            {
                if (this) gameObject.SetActive(false);
            }
        }

        private async UniTask PlaySecondAsync(CancellationToken token)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(_effect.RowDelay), true, cancellationToken: token);
            await _rowB.PlayAsync(_effect, token);
        }
    }
}
