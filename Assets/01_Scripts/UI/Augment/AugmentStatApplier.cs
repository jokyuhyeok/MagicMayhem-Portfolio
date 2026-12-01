using System;
using UnityEngine;

// 증강을 얻거나(WaveAugmentReward.AugmentAcquired) 이어하기로 복원할 때(AugmentRestored) 공통 스탯 배율(CommonStatManager)에 반영한다.
// 증강 컨트롤러는 배율을 정하기만 하고, 실제로 곱하는 곳(공격력, 이동 속도, 최대 체력 등)에서 Apply로 읽는다.
//
//   Percent 증강은 배율로 쌓는다. 예) 값 10 = +10%. 같은 증강을 여러 번 얻으면 합연산 (1 + 0.1 + 0.1 = 1.2배).
//   Flat 증강은 고정값 보너스로 쌓는다. 예) 최대 체력(MaxHp) +30.
//   최대 체력 증강은 얻은 순간 늘어난 만큼 A·B의 현재 체력도 회복한다. 이어하기 복원 때는 가득 채운다.
//   Heal(현재 체력 회복) 증강은 삭제됐다. 예전 저장 기록에 남아 있어도 대응하는 스탯이 없어 무시된다.
//   RandomAugment는 뽑힌 뒤 실제 증강으로 바뀌어 들어오므로 여기에 오지 않는다.
//
// 이어하기로 들어오면 저장된 증강이 씬 시작 때 한 번씩 AugmentRestored로 다시 발행되므로, 시작할 때 배율을 1로 되돌리고 처음부터 다시 쌓는다
// (씬을 다시 열어도 static 배율이 남아 있어 두 번 쌓이는 것을 막는다).
// WaveAugmentReward와 같은 오브젝트에 두면 자동으로 찾는다. 구독은 Start 전에 해야 복원 발행을 놓치지 않는다.
public class AugmentStatApplier : MonoBehaviour
{
    [SerializeField] private WaveAugmentReward _reward;

    // 공통 스탯별로 쌓인 퍼센트 합. 배율 = 1 + 합 / 100
    private readonly float[] _percentSums = new float[Enum.GetValues(typeof(CommonStat)).Length];
    // 공통 스탯별로 쌓인 고정값 합 (Flat 증강)
    private readonly float[] _flatSums = new float[Enum.GetValues(typeof(CommonStat)).Length];

    private void Awake()
    {
        if (!_reward) _reward = GetComponent<WaveAugmentReward>();
        if (!_reward) _reward = FindFirstObjectByType<WaveAugmentReward>();

        Array.Clear(_percentSums, 0, _percentSums.Length);
        Array.Clear(_flatSums, 0, _flatSums.Length);
        CommonStatManager.ResetAll();
    }

    private void OnEnable()
    {
        if (!_reward) return;

        _reward.AugmentAcquired += HandleAcquired;
        _reward.AugmentRestored += HandleRestored;
    }

    private void OnDisable()
    {
        if (!_reward) return;

        _reward.AugmentAcquired -= HandleAcquired;
        _reward.AugmentRestored -= HandleRestored;
    }

    private void HandleAcquired(AugmentOffer offer)
    {
        if (!TryMap(offer.Data.Stat, out CommonStat stat) || stat != CommonStat.MaxHealth)
        {
            Apply(offer);
            return;
        }

        // 최대 체력 증강: 캐릭터마다 실제로 늘어난 만큼 현재 체력도 회복한다 (교체로 꺼져 있는 멤버 포함)
        var a = FindObjectsByType<PlayerAHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var b = FindObjectsByType<PlayerBHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        float[] aBefore = Array.ConvertAll(a, health => health.Max);
        float[] bBefore = Array.ConvertAll(b, health => health.Max);

        Apply(offer);

        for (int i = 0; i < a.Length; i++) a[i].Heal(a[i].Max - aBefore[i]);
        for (int i = 0; i < b.Length; i++) b[i].Heal(b[i].Max - bBefore[i]);
    }

    // 이어하기 복원: 회복은 이미 지난 일이라 다시 하지 않는다. 씬 시작이므로 늘어난 최대 체력까지 가득 채운다
    private void HandleRestored(AugmentOffer offer)
    {
        if (!Apply(offer) || !TryMap(offer.Data.Stat, out CommonStat stat) || stat != CommonStat.MaxHealth)
            return;

        foreach (var health in FindObjectsByType<PlayerAHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None)) health.RestoreFull();
        foreach (var health in FindObjectsByType<PlayerBHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None)) health.RestoreFull();
    }

    // 반영했으면 true
    private bool Apply(AugmentOffer offer)
    {
        if (!TryMap(offer.Data.Stat, out CommonStat stat))
            return false;

        if (offer.Data.Kind == AugmentValueKind.Percent)
        {
            _percentSums[(int)stat] += offer.Value;
            CommonStatManager.Set(stat, 1f + _percentSums[(int)stat] / 100f);
        }
        else
        {
            _flatSums[(int)stat] += offer.Value;
            CommonStatManager.SetBonus(stat, _flatSums[(int)stat]);
        }

        return true;
    }

    // 증강 항목에 대응하는 공통 스탯. 배율이 아닌 증강(예전 Heal, RandomAugment)은 false
    private static bool TryMap(AugmentStat augment, out CommonStat stat)
    {
        switch (augment)
        {
            case AugmentStat.AttackPower:
                stat = CommonStat.AttackPower;
                return true;
            case AugmentStat.AttackSpeed:
                stat = CommonStat.AttackSpeed;
                return true;
            case AugmentStat.MoveSpeed:
                stat = CommonStat.MoveSpeed;
                return true;
            case AugmentStat.MaxHealth:
            case AugmentStat.MaxHp:
                stat = CommonStat.MaxHealth;
                return true;
            case AugmentStat.BasicAttackPower:
                stat = CommonStat.BasicAttackPower;
                return true;
            case AugmentStat.SkillDamage:
                stat = CommonStat.SkillPower;
                return true;
            case AugmentStat.ElementGain:
                stat = CommonStat.ElementGain;
                return true;
            default:
                stat = default;
                return false;
        }
    }
}
