using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 웜홀 레이저 입자가 닿았을 때 피해를 준다. WormholeVfxInstance가 웜홀 VFX를 만들 때,
// 충돌 메시지가 켜진 파티클(레이저)이 붙은 오브젝트에 이 컴포넌트를 코드로 붙인다.
// (OnParticleCollision은 파티클 시스템이 붙은 오브젝트에서만 불리므로, 외부 에셋 프리팹을 고치지 않고 런타임에 붙인다)
//
// 피해는 평소 총알(PlayerAProjectile)과 같이 IDamageable.TakeDamage로 준다. 자기 자신과 피해 레이어가 아닌 것은 건너뛴다.
// 적에게 맞을 때 띄울 이펙트(SetHitEffects)를 주면 맞은 곳 이펙트도 여기서 낸다:
//   적(피해 대상)에 맞으면 그 이펙트, 그 밖(땅, 벽 등)에 맞으면 원래 프리팹의 땅 이펙트(Laser hit 등)를 띄운다.
//   원래 이펙트를 내던 HS_ParticleCollisionInstance는 설정(이펙트 목록, 회전 등)을 읽어 둔 뒤 목록을 비워 아무것도 내지 못하게 하고, 그 설정을 그대로 써서 직접 낸다.
//   이펙트를 주지 않으면 원래대로 HS_ParticleCollisionInstance가 모든 충돌에 같은 이펙트를 낸다.
// 같은 대상이 짧은 시간에 여러 번 맞지 않게 대상별 최소 간격을 둔다 (레이저는 0.1초마다 한 발씩 나간다).
[RequireComponent(typeof(ParticleSystem))]
public class WormholeLaserDamage : MonoBehaviour
{
    private const int EventBufferSize = 8;
    private const int MaxTrackedTargets = 16;
    private const int MaxEffectsPerCall = 2;
    private const float EffectInterval = 0.05f;
    private const string GroundEffectScriptName = "HS_ParticleCollisionInstance";

    private readonly List<ParticleCollisionEvent> _events = new List<ParticleCollisionEvent>(EventBufferSize);
    private readonly Dictionary<IDamageable, float> _lastHitTime = new Dictionary<IDamageable, float>();

    private ParticleSystem _particles;
    private float _damage;
    private DamageElement _element;
    private float _hitInterval;
    private GameObject _source;
    private Transform _owner;
    private LayerMask _damageMask;
    private int _dotChannel = 1;
    private float _nextEffectTime = float.NegativeInfinity;

    private bool _takeoverHitEffects;
    private GameObject _enemyHit;
    private float _enemyHitLifetime = 2f;
    private GameObject[] _groundHits = System.Array.Empty<GameObject>();
    private float _groundLifetime = 1f;
    private float _groundOffset;
    private Vector3 _groundRotationOffset;
    private bool _groundUseOnlyRotationOffset = true;
    private bool _groundUseFirePointRotation;

    // damage는 이미 배율이 모두 곱해진 최종 피해량이다. owner(시전자 루트) 아래의 콜라이더는 맞히지 않는다
    public void Setup(float damage, DamageElement element, float hitInterval, GameObject source, Transform owner, LayerMask damageMask)
    {
        _particles = GetComponent<ParticleSystem>();
        _damage = damage;
        _element = element;
        _hitInterval = hitInterval;
        _source = source;
        _owner = owner;
        _damageMask = damageMask;
        _lastHitTime.Clear();
        _nextEffectTime = float.NegativeInfinity;
    }

    // 이 레이저가 속한 웜홀의 도트 채널. 웜홀마다 다르면 플로팅 데미지 숫자도 웜홀마다 따로 뜬다
    public void SetDotChannel(int channel)
    {
        _dotChannel = channel;
    }

    // 적에게 맞았을 때 띄울 이펙트를 준다. 비어 있으면 아무것도 바꾸지 않는다 (원래 HS_ParticleCollisionInstance가 모든 충돌에 이펙트를 낸다)
    public void SetHitEffects(GameObject enemyHit, float enemyHitLifetime)
    {
        _takeoverHitEffects = false;
        _enemyHit = enemyHit;
        _enemyHitLifetime = Mathf.Max(0.1f, enemyHitLifetime);

        if (enemyHit == null)
            return;

        _takeoverHitEffects = true;

        // 원래 땅 이펙트를 내던 스크립트의 설정을 읽어 오고, 그 스크립트는 끈다 (끄지 않으면 적에게 맞아도 땅 이펙트가 같이 뜬다)
        MonoBehaviour[] behaviours = GetComponents<MonoBehaviour>();

        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour behaviour = behaviours[i];

            if (behaviour == null || behaviour.GetType().Name != GroundEffectScriptName)
                continue;

            System.Type type = behaviour.GetType();

            _groundHits = ReadField(type, behaviour, "EffectsOnCollision", _groundHits);
            _groundLifetime = ReadField(type, behaviour, "DestroyTimeDelay", _groundLifetime);
            _groundOffset = ReadField(type, behaviour, "Offset", _groundOffset);
            _groundRotationOffset = ReadField(type, behaviour, "rotationOffset", _groundRotationOffset);
            _groundUseOnlyRotationOffset = ReadField(type, behaviour, "useOnlyRotationOffset", _groundUseOnlyRotationOffset);
            _groundUseFirePointRotation = ReadField(type, behaviour, "UseFirePointRotation", _groundUseFirePointRotation);

            // 끄는 것만으로는 부족하다. OnParticleCollision은 SendMessage로 오기 때문에 꺼진 스크립트에도 불린다.
            // 이펙트 목록을 비워야 그 스크립트가 아무것도 만들지 않는다
            FieldInfo effects = type.GetField("EffectsOnCollision", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            if (effects != null)
                effects.SetValue(behaviour, System.Array.Empty<GameObject>());

            behaviour.enabled = false;
            break;
        }
    }

    private static T ReadField<T>(System.Type type, object instance, string name, T fallback)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        return field != null && field.GetValue(instance) is T value ? value : fallback;
    }

    private void OnParticleCollision(GameObject other)
    {
        if (_particles == null || other == null)
            return;

        IDamageable damageable = null;

        if ((_damageMask.value & (1 << other.layer)) != 0 && (_owner == null || !other.transform.IsChildOf(_owner)))
            damageable = other.GetComponentInParent<IDamageable>();

        // 파괴된 오브젝트가 남아 있을 수 있으므로 UnityEngine.Object 비교를 먼저 한다
        bool isTarget = damageable != null && !(damageable is UnityEngine.Object unityObject && unityObject == null);
        int count = _particles.GetCollisionEvents(other, _events);

        if (_takeoverHitEffects)
            SpawnHitEffects(count, isTarget);

        if (!isTarget)
            return;

        float now = Time.time;

        if (_lastHitTime.TryGetValue(damageable, out float lastHit) && now - lastHit < _hitInterval)
            return;

        // 대상 수가 적으므로 가득 차면 통째로 비운다 (사라진 대상의 기록이 쌓이지 않게)
        if (_lastHitTime.Count >= MaxTrackedTargets)
            _lastHitTime.Clear();

        _lastHitTime[damageable] = now;

        Vector3 point = count > 0 ? _events[0].intersection : other.transform.position;
        Vector3 direction = count > 0 && _events[0].velocity.sqrMagnitude > 0.0001f
            ? _events[0].velocity.normalized
            : point - transform.position;

        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;

        float amount = PlayerADamageFalloff.Apply(_damage, point, damageable, 0f, out float quality);
        damageable.TakeDamage(new DamageInfo
        {
            Amount = amount,
            Element = _element,
            Point = point,
            Direction = direction.normalized,
            Source = _source,
            IsDot = true,
            DotChannel = _dotChannel,
            HasDamageQuality = true,
            DamageQuality = quality
        });
    }

    // 충돌 지점마다 이펙트를 띄운다. 적이면 적 이펙트, 아니면 원래 땅 이펙트
    private void SpawnHitEffects(int count, bool isTarget)
    {
        if (count <= 0 || Time.time < _nextEffectTime)
            return;

        _nextEffectTime = Time.time + EffectInterval;
        int spawnCount = Mathf.Min(count, MaxEffectsPerCall);

        for (int i = 0; i < spawnCount; i++)
        {
            ParticleCollisionEvent hit = _events[i];

            if (isTarget)
            {
                Quaternion rotation = hit.normal.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(hit.normal) : Quaternion.identity;

                SpawnEffect(_enemyHit, hit.intersection, rotation, _enemyHitLifetime);
                continue;
            }

            Vector3 position = hit.intersection + hit.normal * _groundOffset;

            for (int e = 0; e < _groundHits.Length; e++)
            {
                if (_groundHits[e] != null)
                    SpawnEffect(_groundHits[e], position, GroundRotation(hit, position), _groundLifetime);
            }
        }
    }

    // 원래 HS_ParticleCollisionInstance와 같은 방식으로 방향을 정한다
    private Quaternion GroundRotation(ParticleCollisionEvent hit, Vector3 position)
    {
        if (_groundUseFirePointRotation)
        {
            Vector3 toEmitter = transform.position - position;

            return toEmitter.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toEmitter) : Quaternion.identity;
        }

        if (_groundRotationOffset != Vector3.zero && _groundUseOnlyRotationOffset)
            return Quaternion.Euler(_groundRotationOffset);

        Quaternion look = hit.normal.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(hit.normal) : Quaternion.identity;

        return look * Quaternion.Euler(_groundRotationOffset);
    }

    private static void SpawnEffect(GameObject prefab, Vector3 position, Quaternion rotation, float lifetime)
    {
        PlayerACombatPool.Instance.SpawnEffect(prefab, position, rotation, null, lifetime, true);
    }
}
