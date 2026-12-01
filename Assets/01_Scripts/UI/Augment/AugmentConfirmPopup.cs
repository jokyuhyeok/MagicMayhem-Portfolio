using Cysharp.Threading.Tasks;
using System;
using System.Threading;
using TMPro;
using UI.Common;
using UnityEngine;
using UnityEngine.UI;

// Shift Exit 모달 프리팹을 감싸는 확인창. ModalWindowManager는 끄고 Animator만 직접 재생함
public class AugmentConfirmPopup : MonoBehaviour
{
    private const float CloseFade = 0.08f; // Window Out 클립에서 Content List가 사라지는 시간과 맞춤
    private const float CloseDuration = 0.5f; // Window Out 클립 길이

    [SerializeField] private Animator _animator;
    [SerializeField] private TMP_Text _description;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private Button _yes;
    [SerializeField] private Button _cancel;
    [SerializeField] private AugmentCardSkin _skin; // 상단 등급 띠(등급 이름·마름모). 카드와 같은 스킨을 재사용함. 비워 두면 건너뜀
    [SerializeField] private Graphic[] _gradeTinted; // 등급 색으로 칠할 마름모 등. 카드와 같은 색을 쓰고 알파는 원래 값을 유지함

    [Header("Content Reveal")]
    [SerializeField] private CanvasGroup[] _contentGroups; // 창이 작은 동안 숨길 글자 묶음(상단·하단 띠). Content List는 Window In 클립이 직접 페이드함
    [SerializeField][Min(0)] private float _contentDelay = 0.58f; // Window In 클립에서 창이 거의 다 커지는 시점
    [SerializeField][Min(0)] private float _contentFade = 0.17f;

    [SerializeField] private bool _useCrystalPalette;
    [SerializeField] private CanvasGroup _crystalGroup;
    [SerializeField] private Image _selectedIcon;

    private UniTaskCompletionSource<bool> _answer;

    private void Awake()
    {
        _yes.onClick.AddListener(() => _answer?.TrySetResult(true));
        _cancel.onClick.AddListener(() => _answer?.TrySetResult(false));
    }

    public async UniTask<bool> ConfirmAsync(AugmentOffer offer, AugmentCardView.RerollEffectSettings effect, CancellationToken token, Func<AugmentOffer, string> save)
    {
        Bind(offer);
        string description = _description.text;

        // 스킨이 마름모를 금색으로 칠하므로 그 뒤에 카드와 같은 등급 색으로 덮음
        Color tint = effect.GetGradient(offer.Grade).Evaluate(0.5f);
        foreach (Graphic graphic in _gradeTinted)
        {
            tint.a = graphic.color.a;
            graphic.color = tint;
        }

        // 글자가 다 보이기 전에는 버튼을 막아 보이지 않는 버튼이 눌리지 않게 함
        _yes.interactable = false;
        _cancel.interactable = false;
        SetContentAlpha(0);

        _answer = new UniTaskCompletionSource<bool>();
        gameObject.SetActive(true);
        if (_useCrystalPalette)
        {
            _crystalGroup.alpha = 0f;
            await UIRevealEffect.TweenAsync(0.16f, k => { _crystalGroup.alpha = k; SetContentAlpha(k); }, token);
        }
        else
        {
            _animator.Play("Window In", 0, 0);
            await UniTask.Delay(TimeSpan.FromSeconds(_contentDelay), true, cancellationToken: token);
            await UIRevealEffect.TweenAsync(_contentFade, SetContentAlpha, token);
        }
        _yes.interactable = true;
        _cancel.interactable = true;

        bool ok;
        while ((ok = await _answer.Task.AttachExternalCancellation(token)))
        {
            _yes.interactable = false;
            _cancel.interactable = false;
            string error = save?.Invoke(offer);
            if (error == null) break;
            _description.text = $"{description}\n저장 실패: {error}\n확인을 눌러 다시 저장하세요.";
            _cancel.interactable = false;
            _answer = new UniTaskCompletionSource<bool>();
            _yes.interactable = true;
        }

        if (_useCrystalPalette)
        {
            await UIRevealEffect.TweenAsync(0.12f, k => _crystalGroup.alpha = 1f - k, token);
        }
        else
        {
            _animator.Play("Window Out", 0, 0);
            await UIRevealEffect.TweenAsync(CloseFade, k => SetContentAlpha(1 - k), token);
            await UniTask.Delay(TimeSpan.FromSeconds(CloseDuration - CloseFade), true, cancellationToken: token);
        }
        gameObject.SetActive(false);
        return ok;
    }

    public void Bind(AugmentOffer offer)
    {
        if (_title != null)
        {
            _title.text = offer.Data.DisplayName;
        }

        // 시트의 확인 문구를 지금 플레이어 수치로 계산해 보여 줌 (예: 최대체력 : 100 -> 130). 확인 문구가 없으면 카드 설명을 씀
        string change = AugmentConfirmText.Build(offer);
        string body = change.Length > 0 ? change : offer.Description;
        _description.text = _title != null ? body : $"{offer.Data.DisplayName}\n{body}";

        if (_skin != null)
        {
            _skin.Bind(offer);
        }
        if (_useCrystalPalette && _selectedIcon != null)
        {
            _selectedIcon.sprite = offer.Data.Icon;
            _selectedIcon.enabled = offer.Data.Icon != null;
            _selectedIcon.color = Color.white;
        }

    }

    private void SetContentAlpha(float alpha)
    {
        foreach (CanvasGroup group in _contentGroups)
        {
            group.alpha = alpha;
        }
    }
}
