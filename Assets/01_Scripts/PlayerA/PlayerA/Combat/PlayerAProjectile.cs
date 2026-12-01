using System;
using System.Collections.Generic;
using UnityEngine;

// 총알 한 발. PlayerAFire가 만들어서 Launch를 부르면 날아간다.
//
//   이동:   Rigidbody 없이 Transform을 직접 옮긴다. 이번 프레임에 가는 구간만큼 SphereCast를 쏴서 먼저 막히는 곳을 찾는다
//           (빠른 탄도 얇은 벽을 뚫고 지나가지 않고, 물리 엔진 시뮬레이션/충돌 콜백 비용이 없다)
//   유도:   타겟이 주어지면 회전 속도 제한 안에서 타겟 쪽으로 조금씩 꺾인다 (약한 유도). 타겟을 지나치면 유도를 멈춘다
//   피해:   막힌 곳(착탄 지점)을 중심으로 한 구 범위 안의 IDamageable 모두에게 한 번씩. 사거리 끝까지 안 막히면 피해 없이 사라진다
//
// 버퍼는 static으로 공유한다 (메인 스레드에서만 쓰고 한 번 쓰고 바로 비우므로 안전하다. 총알마다 배열을 만들지 않는다)
// 소멸은 Despawn 한 곳을 거치므로 나중에 풀링을 붙일 때 이 메서드와 Launch만 고치면 된다
public class PlayerAProjectile : MonoBehaviour
{
    private const int HitBufferSize = 8;
    private const int OverlapBufferSize = 32;

    // 총알이 무언가에 맞아 터질 때마다 한 번 (착탄 지점, 적에게 맞았는지). 소리처럼 "무엇에 맞았나"가 필요한 곳이 구독한다.
    // 적 = ITargetable이 붙은 대상. 문이나 차단기 같은 장애물, 벽, 지면은 적이 아니다. 사거리 끝까지 아무것도 못 맞힌 탄은 알리지 않는다
    public static event Action<Vector3, bool> Impacted;

    private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[HitBufferSize];
    private static readonly Collider[] s_overlapBuffer = new Collider[OverlapBufferSize];
    // 이번 착탄에서 피해를 줄 대상 목록. TakeDamage 안에서 다른 총알이 터져도 서로 섞이지 않게 구간(start~end)으로 나눠 쓴다
    private static readonly List<IDamageable> s_pendingDamage = new List<IDamageable>(OverlapBufferSize);

    [Header("Visual")]
    [Tooltip("총알을 따라다니는 트레일/파티클 자식 오브젝트. 총알이 사라질 때 떼어 내서 남은 꼬리가 자연스럽게 사라지게 한다. 비워 두면 총알과 함께 바로 사라진다")]
    [SerializeField] private Transform _trail;
    [Tooltip("떼어 낸 트레일을 지우기까지의 시간(초). 트레일의 Time이나 파티클 수명보다 길게 둔다")]
    [SerializeField] private float _trailLingerTime = 1f;

    private Vector3 _direction;
    private float _remainingDistance;
    private ITargetable _homingTarget;
    private GameObject _source;
    private Transform _owner;
    private Action<Vector3> _onImpact;
    private bool _launched;
    private bool _checkedStartOverlap;   // 첫 프레임에 총구가 이미 적 콜라이더 안인지 한 번 확인했는지
    private Vector3? _launchPosition;

    // 발사 위치에서 이 거리 안에 터지면 경고 로그를 낸다 (m)
    private const float EarlyImpactDistance = 1.5f;
    private static bool s_warnedEarlyImpact;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 다시 한 번 알리도록 되돌린다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetWarnings()
    {
        s_warnedEarlyImpact = false;
    }

    // 발사 때 한 번 읽어 두는 수치 (비행 중에 에셋 값이 바뀌어도 한 발 안에서는 일정하다)
    private float _speed;
    private float _radius;
    private float _turnRate;
    private float _damage;
    private float _damageRadius;
    private LayerMask _hitMask;
    private LayerMask _damageMask;
    private PlayerAPooledInstance _pooledInstance;
    private ParticleSystem[] _trailParticles;
    private TrailRenderer[] _trailRenderers;

    // direction은 정규화된 발사 방향. 위치는 만든 쪽이 미리 총구에 둔다.
    // source는 피해를 준 오브젝트(자기 자신 판정은 그 루트 아래 콜라이더를 모두 제외한다).
    // homingTarget이 null이면 직선으로만 난다. onImpact는 착탄했을 때 지점을 알려 준다 (없어도 된다)
    // 쏜 뒤에 피해를 배율만큼 키운다 (강화 공격 등). Launch 다음에 부른다
    public void ScaleDamage(float multiplier)
    {
        _damage *= multiplier;
    }

    public void Launch(Vector3 direction, GameObject source, ITargetable homingTarget, Action<Vector3> onImpact, bool fromSkill = false)
    {
        CachePoolState();
        _direction = direction.normalized;
        _source = source;
        _owner = source != null ? source.transform.root : null;
        _homingTarget = homingTarget;
        _onImpact = onImpact;

        _speed = PlayerAStat.Combat.ProjectileSpeed;
        _radius = PlayerAStat.Combat.ProjectileRadius;
        _turnRate = PlayerAStat.Combat.ProjectileHomingTurnRate;
        CommonStat category = fromSkill ? CommonStat.SkillPower : CommonStat.BasicAttackPower;   // 스킬 단계 중에 나가는 탄은 스킬 피해로 본다
        _damage = CommonStatManager.Apply(CommonStat.AttackPower, CommonStatManager.Apply(category, PlayerAStat.Combat.AttackDamage));
        _damageRadius = PlayerAStat.Combat.DamageRadius;
        _hitMask = PlayerAStat.Combat.FireHitMask;
        _damageMask = PlayerAStat.Combat.DamageMask;
        _remainingDistance = PlayerAStat.Combat.FireRange;

        transform.rotation = Quaternion.LookRotation(_direction);
        _launchPosition = transform.position;
        _checkedStartOverlap = false;
        _launched = true;
    }

    // 스킬 탄처럼 수치를 따로 정해서 쏜다. 0 이하로 넘긴 값은 기본 총알 수치(PlayerAStat.Combat)를 그대로 쓴다.
    // damage는 이미 배율이 모두 곱해진 최종 피해량이다
    public void Launch(Vector3 direction, GameObject source, ITargetable homingTarget, Action<Vector3> onImpact,
        float speed, float damage, float damageRadius, float radius, float range, float homingTurnRate = 0f)
    {
        Launch(direction, source, homingTarget, onImpact);

        if (speed > 0f) _speed = speed;
        if (damage > 0f) _damage = damage;
        if (damageRadius > 0f) _damageRadius = damageRadius;
        if (radius > 0f) _radius = radius;
        if (range > 0f) _remainingDistance = range;
        if (homingTurnRate > 0f) _turnRate = homingTurnRate;
    }

    private void Update()
    {
        if (!_launched)
            return;

        float deltaTime = Time.deltaTime;

        // 히트스톱 등으로 시간이 멈춘 동안은 날지 않는다
        if (deltaTime <= 0f)
            return;

        // 적이 코앞이라 총구가 이미 콜라이더 안이면 SphereCast는 그 콜라이더를 \"맞았다\"고 알려 주지 않아 총알이 뚫고 지나간다.
        // 그래서 첫 프레임에 출발 지점이 겹쳐 있는지 먼저 보고, 겹쳐 있으면 그 자리에서 터뜨린다
        if (!_checkedStartOverlap)
        {
            _checkedStartOverlap = true;

            if (IsStartOverlapping(transform.position))
            {
                Explode(transform.position);
                return;
            }
        }

        SteerToTarget(deltaTime);

        float step = Mathf.Min(_speed * deltaTime, _remainingDistance);
        Vector3 position = transform.position;

        if (TryFindHit(position, step, out RaycastHit hit))
        {
            // 발사 직후 총구 바로 앞에서 터지면 무엇에 맞았는지 알려 준다 (총알이 안 보일 때 원인 찾기용).
            // 적처럼 맞아야 하는 대상은 근접 사격이면 정상이라 알리지 않고, 그 밖의 대상도 플레이마다 한 번만 알린다
            if (!s_warnedEarlyImpact
                && _launchPosition.HasValue && (hit.point - _launchPosition.Value).sqrMagnitude < EarlyImpactDistance * EarlyImpactDistance
                && hit.collider.GetComponentInParent<IDamageable>() == null)
            {
                s_warnedEarlyImpact = true;
                Debug.LogWarning(
                    $"PlayerAProjectile: 발사 직후 '{hit.collider.name}' (레이어 {LayerMask.LayerToName(hit.collider.gameObject.layer)})에 맞아 터졌습니다. " +
                    "총구가 콜라이더 안/바로 앞에 있거나 충돌 레이어(FireHitMask) 설정을 확인하세요.", hit.collider);
            }

            transform.position = hit.point;
            Explode(hit.point);
            return;
        }

        transform.position = position + _direction * step;
        _remainingDistance -= step;

        // 사거리 끝까지 아무것도 못 맞혔어도 그 자리에서 착탄으로 친다 (허공에서도 착탄 이펙트와 "탄이 맞을 때 발동" 연출이 나온다)
        if (_remainingDistance <= 0f)
        {
            _onImpact?.Invoke(transform.position);
            Despawn();
        }
    }

    // 타겟이 있으면 회전 속도 제한 안에서 타겟 쪽으로 방향을 꺾는다
    private void SteerToTarget(float deltaTime)
    {
        if (_homingTarget == null || _turnRate <= 0f)
            return;

        // 파괴된 오브젝트가 남아 있을 수 있으므로 UnityEngine.Object 비교를 먼저 한다
        if ((_homingTarget is UnityEngine.Object unityObject && unityObject == null) || !_homingTarget.IsTargetable)
        {
            _homingTarget = null;
            return;
        }

        Vector3 toTarget = _homingTarget.AimPosition - transform.position;

        // 타겟을 지나쳤으면(뒤에 있으면) 유도를 멈춘다. 계속 쫓으면 주위를 빙빙 돈다
        if (toTarget.sqrMagnitude < 0.0001f || Vector3.Dot(_direction, toTarget) <= 0f)
        {
            _homingTarget = null;
            return;
        }

        _direction = Vector3.RotateTowards(_direction, toTarget.normalized, _turnRate * Mathf.Deg2Rad * deltaTime, 0f);
        transform.rotation = Quaternion.LookRotation(_direction);
    }

    // 출발 지점의 총알 구가 자기 자신이 아닌 충돌 대상과 이미 겹쳐 있는지
    private bool IsStartOverlapping(Vector3 position)
    {
        int count = Physics.OverlapSphereNonAlloc(position, _radius, s_overlapBuffer, _hitMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (!CombatHit.IsOwn(s_overlapBuffer[i], _owner))
                return true;
        }

        return false;
    }

    // 이번 프레임 이동 구간에서 자기 자신을 뺀 가장 가까운 충돌을 찾는다
    private bool TryFindHit(Vector3 origin, float distance, out RaycastHit hit)
    {
        int count = Physics.SphereCastNonAlloc(
            origin, _radius, _direction, s_hitBuffer, distance,
            _hitMask, QueryTriggerInteraction.Ignore);

        return CombatHit.TryGetNearest(s_hitBuffer, count, _owner, out hit);
    }

    // 착탄 지점 구 범위 안의 피해 대상 모두에게 한 번씩 피해를 준다.
    // 대상을 먼저 모두 모은 뒤에 피해를 준다. TakeDamage가 연쇄 폭발 등으로 같은 static 버퍼를 다시 써도 이번 목록이 깨지지 않는다
    // (OverlapBuffer는 모으는 동안에만 쓰고, 목록은 이 호출이 쓰는 구간만 읽고 지운다)
    private void Explode(Vector3 center)
    {
        int count = Physics.OverlapSphereNonAlloc(
            center, _damageRadius, s_overlapBuffer,
            _damageMask, QueryTriggerInteraction.Ignore);

        int start = s_pendingDamage.Count;
        bool hitEnemy = false;

        for (int i = 0; i < count; i++)
        {
            Collider other = s_overlapBuffer[i];

            if (CombatHit.IsOwn(other, _owner))
                continue;

            IDamageable damageable = other.GetComponentInParent<IDamageable>();

            // 콜라이더가 여러 개인 대상이 한 발에 여러 번 맞지 않게 한다 (대상 수가 적어 선형 검사로 충분하다)
            if (damageable == null || ContainsPending(start, damageable))
                continue;

            s_pendingDamage.Add(damageable);

            if (!hitEnemy && other.GetComponentInParent<ITargetable>() != null)
                hitEnemy = true;
        }

        int end = s_pendingDamage.Count;

        // TakeDamage에서 예외가 나도 목록에 남지 않게 finally에서 내 구간을 지운다
        try
        {
            for (int i = start; i < end; i++)
            {
                IDamageable damageable = s_pendingDamage[i];

                // 앞선 대상의 피해 처리 중에 파괴됐을 수 있다
                if (damageable is UnityEngine.Object unityObject && unityObject == null)
                    continue;

                float amount = PlayerADamageFalloff.Apply(_damage, center, damageable, _damageRadius, out float quality);

                damageable.TakeDamage(new DamageInfo
                {
                    Amount = amount,
                    Element = DamageElement.Lightning,
                    Point = center,
                    Direction = _direction,
                    Source = _source,
                    HasDamageQuality = true,
                    DamageQuality = quality
                });
            }
        }
        finally
        {
            // 내 구간만 지운다. 안에서 터진 다른 총알은 자기 구간을 이미 지웠다
            s_pendingDamage.RemoveRange(start, end - start);
        }

        _onImpact?.Invoke(center);
        Impacted?.Invoke(center, hitEnemy);
        Despawn();
    }

    private static bool ContainsPending(int start, IDamageable damageable)
    {
        for (int i = start; i < s_pendingDamage.Count; i++)
        {
            if (s_pendingDamage[i] == damageable)
                return true;
        }

        return false;
    }

    // 사라지는 곳은 여기 하나다. 풀링을 붙이면 Destroy 대신 반납으로 바꾼다
    private void Despawn()
    {
        CachePoolState();
        if (_pooledInstance != null && _pooledInstance.Reusable && _pooledInstance.Owner != null)
        {
            _launched = false;
            _homingTarget = null;
            _onImpact = null;
            _source = null;
            _owner = null;
            _launchPosition = null;

            if (_trail != null && _trailLingerTime > 0f)
            {
                foreach (ParticleSystem particles in _trailParticles)
                    particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                foreach (TrailRenderer trail in _trailRenderers)
                    trail.emitting = false;
                _pooledInstance.Owner.Release(_pooledInstance, _trailLingerTime);
            }
            else
            {
                ResetForPool();
                _pooledInstance.Owner.Release(_pooledInstance);
            }
            return;
        }

        DetachTrail();
        ResetForPool();
        Destroy(gameObject);
    }

    private void CachePoolState()
    {
        if (_pooledInstance == null)
            TryGetComponent(out _pooledInstance);
        if (_trailParticles == null)
            _trailParticles = GetComponentsInChildren<ParticleSystem>(true);
        if (_trailRenderers == null)
            _trailRenderers = GetComponentsInChildren<TrailRenderer>(true);
    }

    public void ResetForPool()
    {
        _launched = false;
        _homingTarget = null;
        _source = null;
        _owner = null;
        _onImpact = null;
        _launchPosition = null;
        _checkedStartOverlap = false;
        _remainingDistance = 0f;
    }

    // 트레일을 총알에서 떼어 내 잠깐 남겨 둔다 (총알과 같이 지우면 꼬리가 착탄 순간 뚝 끊긴다).
    // 파티클이면 새 입자만 멈추고 남은 입자는 마저 재생한다. 풀링을 붙이면 떼지 말고 비운 뒤 다시 쓴다
    private void DetachTrail()
    {
        if (_trail == null)
            return;

        _trail.SetParent(null, true);

        if (_trail.TryGetComponent(out ParticleSystem particles))
            particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        Destroy(_trail.gameObject, _trailLingerTime);
        _trail = null;
    }
}
