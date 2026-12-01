using System.Collections.Generic;
using UnityEngine;

// 시전자 주변 전체에 방사 피해를 한 번 준다 (롤 사미라 궁처럼, 타겟을 향한 사격과 별개로 사방의 적을 맞힌다).
// 지금 위치(몸 중심)에서 반지름 안의 모든 대상에게, 타겟 유무와 상관없이 피해를 준다. 시전자 자신은 제외한다.
// 총을 쏘는 순간마다 한 번씩 부르려면 단계 효과 큐를 총 쏘는 시점(시간)마다 이 에셋으로 여러 개 넣는다.
[CreateAssetMenu(fileName = "AreaPulse", menuName = "PlayerA/Skill Effect/Area Pulse")]
public class AreaPulseEffect : SkillEffect
{
    private const int OverlapBufferSize = 32;

    private static readonly Collider[] s_overlapBuffer = new Collider[OverlapBufferSize];
    private static readonly List<IDamageable> s_pending = new List<IDamageable>(OverlapBufferSize);

    [Label("피해 범위(m)", "시전자를 중심으로 이 반지름 안의 적이 모두 맞는다")]
    [SerializeField] private float _radius = 6f;

    [Label("피해 배율", "평소 총알 한 발 피해량의 몇 배인지 (한 번 부를 때마다)")]
    [SerializeField] private float _damageMultiplier = 1f;

    [Label("중심 높이(m)", "범위의 중심을 시전자 발 위로 이만큼 올린다 (공중에서 쏠 때 몸 중심에 맞춘다)")]
    [SerializeField] private float _centerHeight = 1f;

    [Label("지속 피해로 표시", "켜면 플로팅 데미지가 같은 대상의 연속 피해를 한 숫자로 합쳐 보여 준다")]
    [SerializeField] private bool _asDot = true;

    [Label("펄스 연출", "터지는 순간 시전자 위치에서 낼 연출 (VFX, 흔들림, 소리). 비워 두면 없음")]
    [SerializeField] private GameFeelProfile _pulseFeel;

    private void OnValidate()
    {
        _radius = Mathf.Max(0.1f, _radius);
        _damageMultiplier = Mathf.Max(0f, _damageMultiplier);
    }

    public override void Execute(SkillContext context)
    {
        Transform caster = context.Caster;
        GameObject source = context.Fire != null ? context.Fire.gameObject : caster.gameObject;

        Pulse(caster, source, context.FeelSource, context.FeelScale);
    }

    // 스킬 밖(기본 콤보 등)에서 총을 쏠 때도 부를 수 있다. caster는 발 위치 기준 Transform(모터)
    public void Pulse(Transform caster, GameObject source, IFeelSource feelSource, float feelScale, float damageScale = 1f)
    {
        Vector3 center = caster.position + Vector3.up * _centerHeight;
        float damage = CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(CommonStat.SkillPower, PlayerAStat.Combat.AttackDamage * _damageMultiplier * damageScale));

        if (_pulseFeel != null)
            GameFeel.Play(feelSource, _pulseFeel, caster.forward, feelScale, center);

        int count = Physics.OverlapSphereNonAlloc(center, _radius, s_overlapBuffer, PlayerAStat.Combat.DamageMask, QueryTriggerInteraction.Ignore);
        int start = s_pending.Count;

        for (int i = 0; i < count; i++)
        {
            Collider other = s_overlapBuffer[i];

            if (CombatHit.IsOwn(other, caster.root))
                continue;

            IDamageable damageable = other.GetComponentInParent<IDamageable>();

            if (damageable == null || Contains(start, damageable))
                continue;

            s_pending.Add(damageable);
        }

        int end = s_pending.Count;

        try
        {
            for (int i = start; i < end; i++)
            {
                IDamageable damageable = s_pending[i];

                if (damageable is Object unityObject && unityObject == null)
                    continue;

                Vector3 toTarget = damageable is Component component ? component.transform.position - center : Vector3.up;
                float amount = PlayerADamageFalloff.Apply(damage, center, damageable, _radius, out float quality);

                damageable.TakeDamage(new DamageInfo
                {
                    Amount = amount,
                    Element = DamageElement.None,
                    Point = center,
                    Direction = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.up,
                    Source = source,
                    IsDot = _asDot,
                    IsArea = true,
                    HasDamageQuality = true,
                    DamageQuality = quality
                });
            }
        }
        finally
        {
            s_pending.RemoveRange(start, end - start);
        }
    }

    private static bool Contains(int start, IDamageable damageable)
    {
        for (int i = start; i < s_pending.Count; i++)
        {
            if (s_pending[i] == damageable)
                return true;
        }

        return false;
    }
}
