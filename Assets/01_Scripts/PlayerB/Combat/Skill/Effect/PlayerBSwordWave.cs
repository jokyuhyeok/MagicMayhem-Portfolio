using System.Collections.Generic;
using UnityEngine;

// 스킬이 날리는 검기
// 앞으로 곧게 날아가며 지나간 길의 적을 한 번씩 맞힌다 → 적은 뚫고 지나가 여러 명을 맞힌다
// 피해와 불이 둘 다 0이면 보이기만 한다 (E: 맞히는 건 범위 타격이 하고 검기는 날아가는 모습만)
// 벽(적이 아닌 단단한 콜라이더)에 닿으면 그 자리에서 사라지고, 벽 너머 적은 맞지 않는다. 사거리를 다 가도 사라진다
// 사라질 때: 도착 이펙트(있으면)를 그 자리에 내고, 보이는 파티클은 떼어 내 새로 뿜지 않게 한 뒤 남은 꼬리가 자연스럽게 사라지게 둔다
//
// 프레임 사이를 놓치지 않게, 이번 프레임에 갈 거리만큼 상자를 밀어 보며(BoxCast) 검사한다
// 월드 물체라 월드 시간(Time.deltaTime)으로 움직인다 → 히트스톱·슬로우에 같이 느려진다
public class PlayerBSwordWave : MonoBehaviour
{
    private const int HitBufferSize = 32; // 한 번에 검사할 수 있는 콜라이더 수

    private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[HitBufferSize]; // 만들어 두고 재사용
    private static readonly Collider[] s_overlapBuffer = new Collider[HitBufferSize];

    [SerializeField, Min(0.1f)] private float _speed = 18f;   // 날아가는 속도(m/s)
    [SerializeField, Min(0.1f)] private float _range = 12f;   // 이만큼 가면 사라진다(m)
    [Tooltip("판정 상자의 절반 크기 (x = 좌우 폭, y = 높이, z = 두께). 바닥에 닿으면 벽으로 보고 바로 사라지니, 생기는 높이보다 y를 작게 둔다")]
    [SerializeField] private Vector3 _halfExtents = new Vector3(1f, 0.9f, 0.3f);
    [SerializeField] private LayerMask _wallMask = ~0;        // 벽으로 볼 레이어 (벽 레이어가 없어서 지금은 전부)

    [Header("End")]
    [Tooltip("사라지는 자리(타겟 도착·벽·사거리 끝)에 낼 이펙트. 검기와 같은 방향으로 생긴다. 비우면 없음")]
    [SerializeField] private GameObject _arriveEffect;
    [Tooltip("도착 이펙트를 지우기까지의 시간(초)")]
    [SerializeField, Min(0.1f)] private float _arriveEffectLifetime = 1f;
    [Tooltip("사라진 뒤 이미 나온 꼬리(불꽃·불씨)를 남겨 두는 시간(초). 0이면 바로 지운다")]
    [SerializeField, Min(0f)] private float _trailFadeTime = 0.6f;
    [Tooltip("맞은 적마다 몸 가운데에 낼 피격 이펙트. 검기 크기 배율에 비례해 커진다. 비우면 없음")]
    [SerializeField] private GameObject _hitEffect;
    [Tooltip("피격 이펙트 기본 크기 배율 (검기 크기 배율 1일 때)")]
    [SerializeField, Min(0.01f)] private float _hitEffectScale = 1f;
    [Tooltip("피격 이펙트를 지우기까지의 시간(초)")]
    [SerializeField, Min(0.1f)] private float _hitEffectLifetime = 1f;
    [Tooltip("사라질 때 날아온 길(출발 → 사라진 자리, 바닥 높이)을 따라 깔 바닥 흔적 (Q 돌진 바닥선과 같은 것). 비우면 없음")]
    [SerializeField] private PlayerBPathEffect[] _groundEffects;

    [Header("Ground Line / Rise (일반 공격 3타)")]
    [Tooltip("켜면 쏘는 순간 벽까지 거리를 미리 재서 바닥 흔적을 끝까지 한 번에 깐다. 끄면 사라질 때 날아온 길에 깐다 (E)")]
    [SerializeField] private bool _groundAtLaunch;
    [Tooltip("출발할 때 보이는 부분(자식)을 이만큼(m, 프리팹 크기 기준) 바닥 아래로 내린다. 0이면 그대로")]
    [SerializeField] private float _sinkStart;
    [Tooltip("사거리 끝에서의 내림 정도(m). 출발 → 끝까지 날아간 거리에 비례해 SinkStart에서 이 값으로 올라온다")]
    [SerializeField] private float _sinkEnd;

    private readonly HashSet<IDamageable> _hitTargets = new HashSet<IDamageable>(); // 이미 맞힌 적 (같은 적은 한 번만)
    private Transform _owner;   // 날린 B (자기 몸 제외, 피해 정보의 공격자)
    private float _damage;      // 적 하나에 주는 피해
    private float _elementAmount; // 적 하나에 쌓을 불
    private bool _canBurst;     // 날릴 때 B를 조작 중이었나 (퇴장 중에 날린 검기는 폭발 불가)
    private float _traveled;    // 지금까지 날아간 거리
    private bool _launched;     // Launch로 출발했나
    private bool _visualOnly;   // 피해·불이 0이라 보이기만 하나
    private float _maxRange;    // 이번에 날아갈 거리 (타겟까지만 날릴 때 짧아진다)
    private Vector3 _startPosition; // 날아가기 시작한 자리 (바닥 흔적의 시작)
    private float _sizeScale = 1f;  // 크기 배율 (모양·판정·바닥 흔적)
    private float _holdTime;        // 나오자마자 거의 멈춰 떠 있는 시간(초)
    private float _holdSpeed;       // 떠 있는 동안 밀리는 속도(m/s)
    private float _dashSpeed;       // 떠 있다가 튕겨 나가는 속도(m/s, 0 = 프리팹 속도)
    private GameFeelProfile _arriveFeel; // 박히는 순간 연출
    private float _age;             // 날린 뒤 지난 시간(초)
    private bool _groundSpawned;    // 바닥 흔적을 이미 깔았나 (GroundAtLaunch면 출발할 때)
    private Vector3[] _childBase;   // 보이는 부분(자식)의 원래 자리 (가라앉음 계산 기준)

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // 날리기 전에 (Launch 전): 크기와 "멈칫 → 튕겨 나감" 움직임, 박히는 순간 연출을 정한다
    public void SetMotion(float scale, float holdTime, float holdSpeed, float dashSpeed, GameFeelProfile arriveFeel)
    {
        _sizeScale = scale;
        transform.localScale *= scale;
        _holdTime = holdTime;
        _holdSpeed = holdSpeed;
        _dashSpeed = dashSpeed;
        _arriveFeel = arriveFeel;
    }

    // 날린다. 방향은 이 오브젝트의 앞쪽. 생기는 자리에 이미 겹쳐 있는 적도 맞힌다
    // elementAmount = 적 하나에 쌓을 불. maxRange가 0보다 크면 그만큼만 날아가고 사라진다 (타겟에 닿는 순간 사라지게)
    public void Launch(Transform owner, float damage, float elementAmount, float maxRange = 0f)
    {
        _owner = owner;
        _damage = CommonStatManager.Apply(CommonStat.AttackPower, damage);
        _elementAmount = elementAmount;
        _canBurst = PlayerBElement.IsControlled(PlayerBElement.FindInput(owner));
        _traveled = 0f;
        _age = 0f;
        _hitTargets.Clear();
        _launched = true;
        _visualOnly = damage <= 0f && elementAmount <= 0f;
        _maxRange = _range;
        _startPosition = transform.position;

        if (maxRange > 0f) _maxRange = Mathf.Min(_range, maxRange);

        _groundSpawned = false;

        // 쏘는 순간 바닥 흔적을 벽까지(없으면 사거리 끝까지) 한 번에 깐다
        if (_groundAtLaunch)
        {
            SpawnGroundEffects(transform.position + transform.forward * GetWallDistance(_maxRange));
            _groundSpawned = true;
        }

        RecordChildren();
        ApplySink();
        HitOverlapping();
    }

    // --------------------- Unity 함수 -------------------------------------------------

    private void Update()
    {
        if (!_launched) return;

        // 처음 HoldTime 동안은 천천히 밀리며 떠 있다가, 그 뒤 튕겨 나간다
        _age += Time.deltaTime;

        float speed = _dashSpeed > 0f ? _dashSpeed : _speed;

        if (_age < _holdTime) speed = _holdSpeed;

        float step = Mathf.Min(speed * Time.deltaTime, _maxRange - _traveled);
        bool blocked = Sweep(step, out float allowed);

        transform.position += transform.forward * allowed;
        _traveled += allowed;
        ApplySink();

        if (blocked || _traveled >= _maxRange) End();
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 출발 자리 → endPosition 길을 따라 바닥 흔적을 한 번에 깐다 (출발·도착 자리를 바닥 높이로 내려서)
    private void SpawnGroundEffects(Vector3 endPosition)
    {
        if (_groundEffects == null || _groundEffects.Length == 0) return;

        Vector3 start = PlayerBEffectCue.SnapToGround(_startPosition, _owner);
        Vector3 end = PlayerBEffectCue.SnapToGround(endPosition, _owner);
        Vector3 along = end - start;
        along.y = 0f;

        float length = along.magnitude;

        if (length < 0.1f) return;

        for (int i = 0; i < _groundEffects.Length; i++)
        {
            if (_groundEffects[i].Prefab != null) PlayerBSkillPathEffects.SpawnSegment(_groundEffects[i], start, along / length, length, _sizeScale);
        }
    }

    // 사라진다: 도착 이펙트 → 박히는 연출 → 바닥 흔적 → 꼬리 남기기 → 검기 지우기
    private void End()
    {
        _launched = false;

        if (_arriveEffect != null)
        {
            GameObject effect = Instantiate(_arriveEffect, transform.position, transform.rotation);
            Destroy(effect, _arriveEffectLifetime);
        }

        if (_arriveFeel != null) GameFeel.Play(_arriveFeel);

        if (!_groundSpawned) SpawnGroundEffects(transform.position);

        ReleaseTrails();
        Destroy(gameObject);
    }

    // 보이는 파티클(자식)을 떼어 내고, _trailFadeTime 뒤에 지운다
    // 검기와 같이 움직이는 것(Local, 단검 본체)은 바로 지우고, 지나온 자리에 남는 것(World, 꼬리)은 새로 뿜지만 않고 자연스럽게 사라지게 둔다
    private void ReleaseTrails()
    {
        if (_trailFadeTime <= 0f) return;

        // 떼어 내면 자식 목록이 바뀌므로 뒤에서부터 본다
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            child.SetParent(null, true);

            ParticleSystem[] systems = child.GetComponentsInChildren<ParticleSystem>();

            for (int k = 0; k < systems.Length; k++)
            {
                bool movesWithWave = systems[k].main.simulationSpace == ParticleSystemSimulationSpace.Local;
                ParticleSystemStopBehavior stop = movesWithWave ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting;
                systems[k].Stop(false, stop);
            }

            Destroy(child.gameObject, _trailFadeTime);
        }
    }

    // step만큼 상자를 밀어 본다
    // 1. 가장 가까운 벽까지의 거리를 찾는다 (벽이 없으면 step 전부)
    // 2. 그 거리 안의 적만 맞힌다 (벽 너머는 맞지 않는다)
    // 벽에 막혔으면 true, allowed = 실제로 갈 수 있는 거리
    private bool Sweep(float step, out float allowed)
    {
        int count = Physics.BoxCastNonAlloc(transform.position, _halfExtents * _sizeScale, transform.forward, s_hitBuffer,
            transform.rotation, step, _wallMask, QueryTriggerInteraction.Ignore);

        allowed = step;
        bool blocked = false;

        for (int i = 0; i < count; i++)
        {
            Collider other = s_hitBuffer[i].collider;

            if (IsWall(other) && s_hitBuffer[i].distance < allowed)
            {
                allowed = s_hitBuffer[i].distance;
                blocked = true;
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (s_hitBuffer[i].distance <= allowed) TryHit(s_hitBuffer[i].collider, s_hitBuffer[i].point);
        }

        return blocked;
    }

    // 앞으로 distance까지 밀어 봤을 때 가장 가까운 벽까지의 거리 (없으면 distance). 적은 맞히지 않는다
    private float GetWallDistance(float distance)
    {
        int count = Physics.BoxCastNonAlloc(transform.position, _halfExtents * _sizeScale, transform.forward, s_hitBuffer,
            transform.rotation, distance, _wallMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (IsWall(s_hitBuffer[i].collider) && s_hitBuffer[i].distance < distance) distance = s_hitBuffer[i].distance;
        }

        return distance;
    }

    // 보이는 부분(자식)의 원래 자리를 기억한다
    private void RecordChildren()
    {
        if (_sinkStart == 0f && _sinkEnd == 0f) return;

        _childBase = new Vector3[transform.childCount];

        for (int i = 0; i < _childBase.Length; i++)
        {
            _childBase[i] = transform.GetChild(i).localPosition;
        }
    }

    // 날아간 거리에 맞춰 보이는 부분을 바닥 아래에서 끌어올린다 (출발 SinkStart → 끝 SinkEnd)
    private void ApplySink()
    {
        if (_childBase == null) return;

        float t = _maxRange > 0f ? Mathf.Clamp01(_traveled / _maxRange) : 1f;
        float sink = Mathf.Lerp(_sinkStart, _sinkEnd, t);

        for (int i = 0; i < _childBase.Length && i < transform.childCount; i++)
        {
            transform.GetChild(i).localPosition = _childBase[i] + Vector3.down * sink;
        }
    }

    // 생긴 자리에 겹친 적 (BoxCast는 시작부터 겹친 것을 못 잡는다)
    private void HitOverlapping()
    {
        int count = Physics.OverlapBoxNonAlloc(transform.position, _halfExtents * _sizeScale, s_overlapBuffer, transform.rotation,
            _wallMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            TryHit(s_overlapBuffer[i], PlayerBHitRule.ClosestPoint(s_overlapBuffer[i], transform.position));
        }
    }

    // 적이면 한 번만 피해를 준다
    private void TryHit(Collider other, Vector3 point)
    {
        if (_visualOnly || CombatHit.IsOwn(other, _owner)) return;

        IDamageable target = other.GetComponentInParent<IDamageable>();

        // Add는 처음 넣으면 true, 이미 있으면 false → 이미 맞힌 적이면 건너뛴다
        if (target == null || !_hitTargets.Add(target)) return;

        PlayerBRecentTarget.Remember(other); // 최근에 때린 적 (R 중심 고르기)

        target.TakeDamage(new DamageInfo
        {
            Amount = _damage,
            Element = DamageElement.Fire,
            Point = point,
            Direction = transform.forward,
            Source = _owner != null ? _owner.gameObject : gameObject,
            ElementAmount = _elementAmount,
            CanTriggerBurst = _canBurst
        });

        // 맞은 적 몸 가운데에 피격 이펙트 (검기를 향해 보이게)
        PlayerBEffectCue.SpawnOnce(_hitEffect, other.bounds.center, Quaternion.LookRotation(-transform.forward, Vector3.up), _hitEffectScale * _sizeScale, _hitEffectLifetime);
    }

    // 자기 몸도 적도 아닌 콜라이더 = 벽 (PlayerBHitRule과 같은 기준)
    private bool IsWall(Collider other)
    {
        if (CombatHit.IsOwn(other, _owner)) return false;

        return other.GetComponentInParent<IDamageable>() == null;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.4f, 0f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, _halfExtents * 2f);
    }
}
