using System.Collections.Generic;
using UnityEngine;

// 한 지점에 일정 시간 머물면서, 범위 안의 대상에게 일정 간격으로 지속 피해(도트)를 주는 구역.
// FireSkillShotEffect가 탄이 터진 자리에 만든다 (TooManyBullet 피니시의 치지직하는 전기장 등).
// 첫 일격은 탄 자신이 이미 줬으므로, 첫 틱은 간격만큼 지난 뒤에 나온다.
// 틱마다 IsDot을 켜서 보내므로 플로팅 데미지는 같은 대상의 틱을 한 숫자로 합쳐 보여 준다.
public class SkillDotZone : MonoBehaviour
{
    private const int OverlapBufferSize = 32;
    private const int MaxTicksPerFrame = 3;

    private static readonly Collider[] s_overlapBuffer = new Collider[OverlapBufferSize];
    // 이번 틱에서 피해를 줄 대상 목록. TakeDamage 안에서 다른 구역이 틱을 돌아도 섞이지 않게 구간(start~end)으로 나눠 쓴다
    private static readonly List<IDamageable> s_pending = new List<IDamageable>(OverlapBufferSize);

    private float _radius;
    private float _duration;
    private float _interval;
    private float _damage;
    private DamageElement _element;
    private GameObject _source;
    private Transform _owner;
    private LayerMask _damageMask;

    private float _elapsed;
    private float _nextTick;

    // damage는 이미 배율이 모두 곱해진 한 틱의 최종 피해량이다. owner(시전자 루트) 아래의 콜라이더는 맞히지 않는다
    public static SkillDotZone Spawn(Vector3 center, float radius, float duration, float interval, float damage,
        DamageElement element, GameObject source, Transform owner, LayerMask damageMask)
    {
        var go = new GameObject("SkillDotZone");
        go.transform.position = center;

        var zone = go.AddComponent<SkillDotZone>();

        zone._radius = Mathf.Max(0.1f, radius);
        zone._duration = Mathf.Max(0f, duration);
        zone._interval = Mathf.Max(0.05f, interval);
        zone._damage = damage;
        zone._element = element;
        zone._source = source;
        zone._owner = owner;
        zone._damageMask = damageMask;
        zone._nextTick = zone._interval;

        return zone;
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;

        // 프레임이 길어도 몰아서 많이 때리지 않게 한 프레임에 몇 번만 처리한다
        int ticks = 0;

        while (_nextTick <= _duration + 0.0001f && _nextTick <= _elapsed && ticks < MaxTicksPerFrame)
        {
            Tick();
            _nextTick += _interval;
            ticks++;
        }

        if (_elapsed >= _duration)
            Destroy(gameObject);
    }

    private void Tick()
    {
        Vector3 center = transform.position;

        int count = Physics.OverlapSphereNonAlloc(center, _radius, s_overlapBuffer, _damageMask, QueryTriggerInteraction.Ignore);
        int start = s_pending.Count;

        for (int i = 0; i < count; i++)
        {
            Collider other = s_overlapBuffer[i];

            if (CombatHit.IsOwn(other, _owner))
                continue;

            IDamageable damageable = other.GetComponentInParent<IDamageable>();

            // 콜라이더가 여러 개인 대상이 한 틱에 여러 번 맞지 않게 한다 (대상 수가 적어 선형 검사로 충분하다)
            if (damageable == null || ContainsPending(start, damageable))
                continue;

            s_pending.Add(damageable);
        }

        int end = s_pending.Count;

        try
        {
            for (int i = start; i < end; i++)
            {
                IDamageable damageable = s_pending[i];

                // 앞선 대상의 피해 처리 중에 파괴됐을 수 있다
                if (damageable is Object unityObject && unityObject == null)
                    continue;

                Vector3 toTarget = damageable is Component component ? component.transform.position - center : Vector3.up;
                float amount = PlayerADamageFalloff.Apply(_damage, center, damageable, _radius, out float quality);

                damageable.TakeDamage(new DamageInfo
                {
                    Amount = amount,
                    Element = _element,
                    Point = center,
                    Direction = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector3.up,
                    Source = _source,
                    IsDot = true,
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

    private static bool ContainsPending(int start, IDamageable damageable)
    {
        for (int i = start; i < s_pending.Count; i++)
        {
            if (s_pending[i] == damageable)
                return true;
        }

        return false;
    }
}
