using UnityEngine;

// 플로팅 데미지의 단일 진입점. 피해를 받는 쪽이 이것만 부른다.
//   FloatingDamage.Show(info, transform, groggyMultiplier);   // 일반 피해 (한 발씩 따로 보인다. info.IsDot이면 같은 대상의 틱을 한 숫자로 합쳐 보여 준다)
//   FloatingDamage.ShowBurst(burstInfo, transform);           // 속성 폭발 피해
//   FloatingDamage.ShowImmune(info, transform);               // 약점 속성이 아니라 막힌 명중 (면역 문구)
//   FloatingDamage.ShowKill(transform);                       // 이 피해로 대상이 쓰러졌을 때 (피해를 보여 준 뒤에 부른다)
// 실제 처리는 자동으로 만들어지는 FloatingDamageManager가 한다.
public static class FloatingDamage
{
    private const float MultiplierEpsilon = 0.01f;

    // damageMultiplier: 대상이 실제로 받는 피해 배율 (그로기 중 1.5 등). 1보다 크면 약점, 작으면 저항으로 표시한다
    public static void Show(DamageInfo info, Transform target = null, float damageMultiplier = 1f)
    {
        DamageHitFlags flags = GetMultiplierFlags(damageMultiplier);

        if (info.IsCritical)
            flags |= DamageHitFlags.Critical;

        if (info.IsArea)
            flags |= DamageHitFlags.Area;

        FloatingDamageManager.Hit(target, info.Point, info.Amount * damageMultiplier, info.Element, flags,
            info.IsDot, info.DotChannel, info.HasDamageQuality, info.DamageQuality);
    }

    public static void ShowBurst(ElementBurstInfo info, Transform target, float damageMultiplier = 1f)
    {
        FloatingDamageManager.Hit(target, info.Point, info.Amount * damageMultiplier, info.Element, GetMultiplierFlags(damageMultiplier) | DamageHitFlags.Burst, false, 0);
    }

    // 약점 속성이 아니라 막힌 명중. 숫자 대신 면역 문구를 띄운다
    public static void ShowImmune(DamageInfo info, Transform target)
    {
        FloatingDamageManager.Immune(target, info.Point);
    }

    public static void ShowKill(Transform target)
    {
        FloatingDamageManager.Kill(target);
    }

    private static DamageHitFlags GetMultiplierFlags(float multiplier)
    {
        if (multiplier > 1f + MultiplierEpsilon)
            return DamageHitFlags.Weak;

        if (multiplier < 1f - MultiplierEpsilon)
            return DamageHitFlags.Resist;

        return DamageHitFlags.None;
    }
}
