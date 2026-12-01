using System;
using UnityEngine;

// 공통 스탯 배율. 캐릭터별 기본 스탯(PlayerAStat 등)에 곱해지는 값을 한 곳에서 관리한다.
// 성장 요소를 넣을 때는 여기 배율만 바꾸면 모든 캐릭터에 적용된다. 기본값은 전부 1배다.
//
//   float damage = CommonStatManager.Apply(CommonStat.AttackPower, PlayerAStat.Combat.AttackDamage); // 기본값 x 배율
//   CommonStatManager.Set(CommonStat.AttackPower, 1.1f);                                             // 공격력 1.1배
//   CommonStatManager.SetBonus(CommonStat.MaxHealth, 30f);                                           // 최대 체력 +30 (고정값, 배율 뒤에 더한다)
//
// 배율은 실행 중에만 유지된다 (저장/불러오기는 이 클래스를 부르는 쪽이 맡는다).
// 새 배율이 필요하면 CommonStat에 값을 더하고, 값을 쓰는 한 곳에서 Apply로 곱한다
// (여기저기 곱하면 빼먹는 곳이 생기므로 곱하는 지점은 스탯당 하나로 둔다).
// 증강(AugmentStat)과 이름을 맞춘다
public enum CommonStat
{
    // 플레이어가 주는 피해 (증강: AttackPower). 피해를 정하는 곳에서 곱한다
    AttackPower,
    // 공격 속도 (증강: AttackSpeed). 공격 애니메이션/입력 간격을 정하는 곳에서 곱한다
    AttackSpeed,
    // 이동 속도 (증강: MoveSpeed). 이동 속도를 정하는 곳에서 곱한다
    MoveSpeed,
    // 최대 체력 (증강: MaxHealth). PlayerAHealth, PlayerBHealth의 최대치에서 곱한다
    MaxHealth,
    // 기본 공격(평타)이 주는 피해에만 곱한다 (증강: BasicAttackPower). AttackPower와 곱해진다
    BasicAttackPower,
    // 스킬이 주는 피해에만 곱한다 (증강: SkillPower). AttackPower와 곱해진다
    SkillPower,
    // 속성 누적치 (증강: ElementGain). 받는 쪽(EnemyElementGauge, 속성 기믹)이 기본값을 고른 뒤 곱한다
    ElementGain
}

public static class CommonStatManager
{
    private static readonly float[] s_multipliers = CreateDefaults();
    private static readonly float[] s_bonuses = new float[Enum.GetValues(typeof(CommonStat)).Length]; // 고정값 증강 (기본 0)

    // 배율이 바뀌었을 때 (어떤 스탯인지). 최대 체력처럼 값이 바뀌면 다시 계산해야 하는 쪽이 구독한다
    public static event Action<CommonStat> Changed;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 1배로 시작하도록 되돌린다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Changed = null;

        for (int i = 0; i < s_multipliers.Length; i++)
        {
            s_multipliers[i] = 1f;
            s_bonuses[i] = 0f;
        }
    }

    // 지금 배율 (기본 1)
    public static float Get(CommonStat stat) => s_multipliers[(int)stat];

    // 지금 고정값 보너스 (기본 0)
    public static float GetBonus(CommonStat stat) => s_bonuses[(int)stat];

    // 기본값에 배율을 곱하고 고정값 보너스를 더한 값
    public static float Apply(CommonStat stat, float baseValue) => baseValue * s_multipliers[(int)stat] + s_bonuses[(int)stat];

    // 배율을 정한다 (0 이상). 값이 바뀌었을 때만 Changed가 불린다
    public static void Set(CommonStat stat, float multiplier)
    {
        multiplier = Mathf.Max(0f, multiplier);

        if (Mathf.Approximately(s_multipliers[(int)stat], multiplier))
            return;

        s_multipliers[(int)stat] = multiplier;
        Changed?.Invoke(stat);
    }

    // 고정값 보너스를 정한다. 값이 바뀌었을 때만 Changed가 불린다
    public static void SetBonus(CommonStat stat, float bonus)
    {
        if (Mathf.Approximately(s_bonuses[(int)stat], bonus))
            return;

        s_bonuses[(int)stat] = bonus;
        Changed?.Invoke(stat);
    }

    // 배율을 1로, 고정값 보너스를 0으로 되돌린다
    public static void Reset(CommonStat stat)
    {
        Set(stat, 1f);
        SetBonus(stat, 0f);
    }

    // 모든 배율을 1로 되돌린다
    public static void ResetAll()
    {
        foreach (CommonStat stat in Enum.GetValues(typeof(CommonStat)))
            Reset(stat);
    }

    private static float[] CreateDefaults()
    {
        float[] values = new float[Enum.GetValues(typeof(CommonStat)).Length];

        for (int i = 0; i < values.Length; i++)
            values[i] = 1f;

        return values;
    }
}
