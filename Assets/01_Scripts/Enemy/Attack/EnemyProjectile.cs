using System.Collections.Generic;
using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 적이 쏘는 투사체 한 발. 구간 SphereCast로 날아가 플레이어에게 한 번 피해를 주고 사라진다.
    /// 직선(Launch), 포물선(LaunchArc), 2차 베지어 곡선(LaunchBezier) 세 방식으로 날 수 있고, 발사한 쪽이 고른다. 충돌·피해·사라짐은 모두 같다.
    /// 자기 자신과 다른 적은 통과하고, 피해를 받지 않는 대상(벽 등)에 닿으면 피해 없이 사라진다.
    /// 관통(_piercing)을 켜면 피해를 받는 대상은 한 번씩만 맞히고 그대로 지나가 사거리·수명이 다하거나 벽에 닿을 때까지 난다.
    /// 패링 신호(ParrySignal)는 보내지 않는다. 일반 마물에는 패링 구간이 없고 회피로만 대응한다.
    /// </summary>
    public class EnemyProjectile : MonoBehaviour
    {
        private const int HitBufferSize = 8;

        private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[HitBufferSize];
        // 씬에 있는 적 투사체. 전투 경계에서 한 번에 지우기 위해 둔다
        private static readonly List<EnemyProjectile> s_active = new List<EnemyProjectile>();

        [Header("Flight")]
        [SerializeField, Min(0.1f)] private float _speed = 12f;
        [SerializeField, Min(0.01f)] private float _radius = 0.2f;
        [SerializeField, Min(0.1f)] private float _range = 20f;
        [SerializeField, Min(0.1f)] private float _lifetime = 3f;

        [Header("Arc")]
        // 포물선 발사(LaunchArc)에서 목표 지점까지 걸리는 시간(초). 목표에서 아무것도 맞히지 않으면 같은 곡선으로 계속 떨어진다
        [SerializeField, Min(0.05f)] private float _arcFlightTime = 0.8f;
        // 포물선 발사의 중력 가속도(m/s²). 비행 시간이 같으면 클수록 높이 떴다가 떨어진다
        [SerializeField, Min(0f)] private float _arcGravity = 20f;

        [Header("Hit")]
        [SerializeField] private LayerMask _hitMask = ~0;
        // 피해에 담는 속성. 기존 투사체는 속성 없음이다
        [SerializeField] private DamageElement _element;
        [Tooltip("켜면 플레이어 등 피해를 받는 대상을 맞혀도 사라지지 않고 지나간다. 같은 대상은 한 번만 맞힌다")]
        [SerializeField] private bool _piercing;

        [Header("Effects")]
        [Tooltip("사라질 때 부모에서 떼어 내 방출만 멈추고 남은 꼬리를 자연스럽게 사라지게 둘 자식")]
        [SerializeField] private Transform _trail;
        [Tooltip("떼어 낸 꼬리를 지우기까지 기다리는 시간(초). 꼬리 입자 중 가장 긴 수명보다 길게 둔다")]
        [SerializeField, Min(0f)] private float _trailFadeTime = 1.5f;
        [Tooltip("충돌한 지점에 만들 착탄 이펙트. 루트 Stop Action을 Destroy로 두어 스스로 사라지게 한다")]
        [SerializeField, AssetsOnly] private ParticleSystem _hitVfx;

        private Vector3 _direction;
        // 포물선 비행의 현재 속도. 직선 비행에서는 쓰지 않는다
        private Vector3 _velocity;
        private bool _isArc;
        // 베지어 비행의 시작·조절·끝 점과 진행도(0~1), 곡선 전체를 나는 데 걸리는 시간
        private bool _isBezier;
        private Vector3 _bezierStart;
        private Vector3 _bezierControl;
        private Vector3 _bezierEnd;
        private float _bezierProgress;
        private float _bezierDuration;
        private GameObject _source;
        private Transform _owner;
        private float _damage;
        // 콤보 마지막 타로 쏜 투사체인가. 발사할 때마다 꺼지고, 쏜 쪽이 발사 직후 MarkComboFinisher로 켠다
        private bool _isComboFinisher;
        // 관통 투사체가 이미 맞힌 대상. 같은 대상을 다시 맞히지 않는다
        private readonly HashSet<IDamageable> _piercedTargets = new HashSet<IDamageable>();
        // 무언가에 맞거나 막혀 사라지는 순간 그 위치와, 피해를 준 대상이었는지를 알린다. 사거리·수명으로 사라질 때는 알리지 않는다
        public event Action<Vector3, bool> OnImpact;
        // 어느 투사체든 발사된 순간과 무언가에 닿아 사라진 순간을 알린다 (소리처럼 투사체마다 구독할 수 없는 곳이 쓴다)
        public static event Action<EnemyProjectile> Launched;
        public static event Action<EnemyProjectile, Vector3, bool> Impacted;
        // 쏜 오브젝트
        public GameObject Source => _source;
        private float _remainingDistance;
        private float _elapsed;
        private bool _launched;

        // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 비운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_active.Clear();

        // 전투 경계(체크포인트 복귀, 새 전투 시작)에서 웨이브 쪽이 부른다. 남은 투사체를 피해와 착탄 이펙트 없이 지운다.
        // 같은 전투 안에서 적을 다시 쓸 때는 부르지 않는다 (전투 중에 날아가는 투사체는 그대로 둔다)
        public static void DespawnAll()
        {
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                EnemyProjectile projectile = s_active[i];

                // 이번 프레임에 이미 사라지는 중(파괴 대기)인 투사체는 건너뛴다
                if (projectile._launched)
                    projectile.Despawn(projectile.transform.position, -projectile._direction, false);
            }

            s_active.Clear();
        }

        private void OnEnable()
        {
            s_active.Add(this);
        }

        private void OnDisable()
        {
            s_active.Remove(this);
        }

        // direction은 정규화된 발사 방향이고, 위치는 만든 쪽이 미리 총구에 둔다.
        // source는 피해를 준 오브젝트이며 그 루트 아래 콜라이더는 자기 자신으로 보고 무시한다
        public void Launch(Vector3 direction, GameObject source, float damage)
        {
            _direction = direction.normalized;
            _isArc = false;
            _isBezier = false;

            transform.rotation = Quaternion.LookRotation(_direction);
            Begin(source, damage);
        }

        // 위치는 만든 쪽이 미리 던지는 지점에 둔다. 비행 시간(_arcFlightTime) 뒤 targetPoint에 닿는 포물선으로 난다.
        // 몸은 수평 진행 방향을 바라본 채 기울이지 않는다 (이펙트가 위로 흐르는 모양을 유지한다)
        public void LaunchArc(Vector3 targetPoint, GameObject source, float damage)
        {
            Vector3 toTarget = targetPoint - transform.position;
            Vector3 gravity = Vector3.down * _arcGravity;

            _velocity = toTarget / _arcFlightTime - 0.5f * _arcFlightTime * gravity;
            _direction = _velocity.sqrMagnitude > 0.0001f ? _velocity.normalized : transform.forward;
            _isArc = true;
            _isBezier = false;

            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);

            if (flat.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(flat);

            Begin(source, damage);
        }

        // 지금 위치에서 control을 거쳐 end로 휘어 가는 2차 베지어 곡선으로 난다. 곡선 길이를 _speed로 나눈 시간에 end에 닿고,
        // 그때까지 아무것도 맞히지 않으면 끝의 진행 방향 그대로 직선으로 계속 난다. 몸은 늘 진행 방향을 바라본다
        public void LaunchBezier(Vector3 control, Vector3 end, GameObject source, float damage)
        {
            _bezierStart = transform.position;
            _bezierControl = control;
            _bezierEnd = end;
            _bezierProgress = 0f;
            _bezierDuration = Mathf.Max(0.05f, EstimateBezierLength() / _speed);
            _isBezier = true;
            _isArc = false;

            Vector3 tangent = BezierTangent(0f);
            _direction = tangent.sqrMagnitude > 0.0001f ? tangent.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_direction);
            Begin(source, damage);
        }

        // 발사(Launch 계열) 뒤에 부른다. 이 투사체의 피해를 콤보 마지막 타로 표시한다(EnemyComboFinisher)
        public void MarkComboFinisher()
        {
            _isComboFinisher = true;
        }

        private void Begin(GameObject source, float damage)
        {
            _source = source;
            _owner = source != null ? source.transform.root : null;
            _damage = damage;
            _isComboFinisher = false;
            _remainingDistance = _range;
            _elapsed = 0f;
            _piercedTargets.Clear();
            _launched = true;
            Launched?.Invoke(this);
        }

        private void Update()
        {
            if (!_launched)
                return;

            float deltaTime = Time.deltaTime;

            // 히트스톱 등으로 시간이 멈춘 동안은 날지 않는다
            if (deltaTime <= 0f)
                return;

            _elapsed += deltaTime;

            float step = _isBezier ? StepBezier(deltaTime) : _isArc ? StepArc(deltaTime) : Mathf.Min(_speed * deltaTime, _remainingDistance);
            Vector3 position = transform.position;

            while (TryFindHit(position, step, out RaycastHit hit))
            {
                IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();

                // 관통 투사체는 피해를 받는 대상을 맞히고 그대로 지나간다. 같은 이동 구간의 다음 충돌을 다시 찾는다
                if (_piercing && damageable != null)
                {
                    ApplyDamage(damageable, hit.point);
                    _piercedTargets.Add(damageable);
                    continue;
                }

                transform.position = hit.point;
                bool damaged = damageable != null && ApplyDamage(damageable, hit.point);
                Despawn(hit.point, hit.normal, true, damaged);
                return;
            }

            transform.position = position + _direction * step;
            _remainingDistance -= step;

            if (_isBezier)
            {
                transform.rotation = Quaternion.LookRotation(_direction);

                // 곡선 끝에 닿으면 끝의 진행 방향 그대로 직선 비행으로 바꾼다
                if (_bezierProgress >= 1f)
                    _isBezier = false;
            }

            // 사거리는 직선과 베지어에만 쓴다. 포물선은 무언가에 닿거나 수명이 다할 때 사라진다
            if ((!_isArc && _remainingDistance <= 0f) || _elapsed >= _lifetime)
                Despawn(transform.position, -_direction, false);
        }

        // 이번 프레임 베지어 이동 거리를 돌려주고, 이동 방향(_direction)을 이번 구간 방향으로 바꾼다
        private float StepBezier(float deltaTime)
        {
            Vector3 from = transform.position;
            _bezierProgress = Mathf.Min(1f, _bezierProgress + deltaTime / _bezierDuration);
            Vector3 delta = BezierPoint(_bezierProgress) - from;
            float distance = delta.magnitude;

            if (distance > 0.0001f)
                _direction = delta / distance;

            return distance;
        }

        private Vector3 BezierPoint(float t)
        {
            float u = 1f - t;
            return u * u * _bezierStart + 2f * u * t * _bezierControl + t * t * _bezierEnd;
        }

        private Vector3 BezierTangent(float t)
        {
            return 2f * (1f - t) * (_bezierControl - _bezierStart) + 2f * t * (_bezierEnd - _bezierControl);
        }

        private float EstimateBezierLength()
        {
            const int Segments = 16;
            float length = 0f;
            Vector3 previous = _bezierStart;

            for (int i = 1; i <= Segments; i++)
            {
                Vector3 point = BezierPoint(i / (float)Segments);
                length += Vector3.Distance(previous, point);
                previous = point;
            }

            return length;
        }

        // 이번 프레임 포물선 이동 거리를 돌려주고, 이동 방향(_direction)과 속도를 다음 프레임 값으로 바꾼다
        private float StepArc(float deltaTime)
        {
            Vector3 gravity = Vector3.down * _arcGravity;
            Vector3 displacement = _velocity * deltaTime + 0.5f * deltaTime * deltaTime * gravity;
            _velocity += gravity * deltaTime;

            float distance = displacement.magnitude;

            if (distance > 0.0001f)
                _direction = displacement / distance;

            return distance;
        }

        // 이번 프레임 이동 구간에서 자기 자신과 다른 적을 뺀 가장 가까운 충돌을 찾는다
        private bool TryFindHit(Vector3 origin, float distance, out RaycastHit nearest)
        {
            int count = Physics.SphereCastNonAlloc(
                origin,
                _radius,
                _direction,
                s_hitBuffer,
                distance,
                _hitMask,
                QueryTriggerInteraction.Ignore);

            float nearestDistance = float.MaxValue;
            bool found = false;
            nearest = default;

            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = s_hitBuffer[i];

                if (candidate.distance >= nearestDistance ||
                    CombatHit.IsOwn(candidate.collider, _owner) ||
                    candidate.collider.GetComponentInParent<EnemyHealth>() != null)
                    continue;

                if (_piercedTargets.Count > 0)
                {
                    IDamageable damageable = candidate.collider.GetComponentInParent<IDamageable>();

                    if (damageable != null && _piercedTargets.Contains(damageable))
                        continue;
                }

                nearestDistance = candidate.distance;
                nearest = candidate;
                found = true;
            }

            // 이동 시작 위치에서 이미 겹쳐 있던 충돌은 위치가 (0,0,0)으로 온다. 그대로 쓰면 착탄 이펙트·장판이 맵 원점에 생기므로 지금 위치를 착탄 지점으로 쓴다
            if (found && nearest.distance <= 0f)
            {
                nearest.point = origin;
                nearest.normal = -_direction;
            }

            return found;
        }

        // 피해를 받을 수 있는 대상에게 한 번 피해를 준다. 피해를 줬으면 true다
        private bool ApplyDamage(IDamageable damageable, Vector3 point)
        {
            using (EnemyComboFinisher.Begin(_isComboFinisher))
            {
                damageable.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(_damage),
                    Element = _element,
                    Point = point,
                    Direction = _direction,
                    Source = _source
                });
            }

            return true;
        }

        // 사라지는 곳은 여기 하나다. 무언가에 닿았을 때만(피해 여부와 무관) 착탄 이펙트를 남기고 착탄 위치를 알린다.
        // 사거리·수명이 다해 사라질 때는 폭발 없이 꼬리만 정리한다.
        // TODO: 풀링을 붙이면 Destroy 대신 풀에 반납한다(Redcode.Pools, MonsterPool/WaveMonster 방식 참고)
        private void Despawn(Vector3 point, Vector3 normal, bool hit, bool damaged = false)
        {
            _launched = false;

            DetachTrail();

            if (hit && _hitVfx != null)
                Instantiate(_hitVfx, point, Quaternion.LookRotation(normal));

            if (hit)
            {
                OnImpact?.Invoke(point, damaged);
                Impacted?.Invoke(this, point, damaged);
            }

            OnImpact = null;
            Destroy(gameObject);
        }

        // 꼬리는 본체와 함께 지워지지 않도록 떼어 내고, 새 입자만 멈춰 남은 입자가 사라진 뒤 지운다
        private void DetachTrail()
        {
            if (_trail == null)
                return;

            _trail.SetParent(null, true);

            foreach (ParticleSystem system in _trail.GetComponentsInChildren<ParticleSystem>())
                system.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            Destroy(_trail.gameObject, _trailFadeTime);
        }
    }
}
