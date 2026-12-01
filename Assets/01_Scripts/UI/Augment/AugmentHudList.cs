using UnityEngine;
using UnityEngine.UI;

// 이번 판에 얻은 증강을 HUD에 등급 색 아이콘으로 가로로 쌓는다.
// 이어하기 복원(AugmentRestored)은 WaveAugmentReward.Start에서 발행되므로 Awake/OnEnable에서 구독한다.
// 같은 증강을 또 얻으면 아이콘을 하나 더 붙인다 (등급이 다를 수 있음).
public class AugmentHudList : MonoBehaviour
{
    [SerializeField] private WaveAugmentReward _reward;
    [SerializeField] private Image _iconPrefab;
    [SerializeField] private HorizontalLayoutGroup _slotParent; // 아이콘을 얻은 순서대로 가로로 정렬함
    [SerializeField] private AugmentCardView.RerollEffectSettings _gradeColors = new(); // 증강 패널과 같은 등급 그라디언트를 넣는다

    private void Awake()
    {
        if (!_reward) _reward = FindFirstObjectByType<WaveAugmentReward>();
    }

    private void OnEnable()
    {
        if (!_reward) return;

        _reward.AugmentAcquired += AddNew;
        _reward.AugmentRestored += Restore;
    }

    private void OnDisable()
    {
        if (!_reward) return;

        _reward.AugmentAcquired -= AddNew;
        _reward.AugmentRestored -= Restore;
    }

    // 방금 얻은 증강은 아이콘이 튀어나오며 빛이 한 번 퍼진다 (이어하기 복원은 조용히 붙인다)
    private void AddNew(AugmentOffer offer)
    {
        Image icon = Add(offer);
        UI.Common.UIFx.PopIn(icon.rectTransform, 0.05f, 1.45f, 0.45f);
        UI.Common.UIFx.Ghost(icon, new Color(1f, 1f, 1f, 0.7f), 2.4f, 0.55f);
    }

    private void Restore(AugmentOffer offer) => Add(offer);

    private Image Add(AugmentOffer offer)
    {
        Image icon = Instantiate(_iconPrefab, _slotParent.transform);
        icon.sprite = offer.Data.Icon;
        AugmentCardView.ApplyGradeTint(icon, _gradeColors.GetGradient(offer.Grade), offer.Grade);
        return icon;
    }
}
