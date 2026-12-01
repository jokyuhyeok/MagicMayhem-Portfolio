using System;
using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 엘리트 근거리 패턴 동안 손(뼈)에서 뻗는 레이저. 근거리 예고가 시작된 뒤 정한 구간 동안 켜지고,
    /// 레이저마다 손목에서 손끝 쪽 수평 방향을 정한 각도만큼 아래로 기울여 쏘아 막는 것에 닿는 지점까지의 길이를 구한다.
    /// 레이저는 회전 모션을 따라 빠르게 돌므로, 매 프레임 이전 방향부터 지금 방향까지 훑어 닿은 대상에게 피해를 준다.
    /// 같은 대상은 정한 시간 안에 다시 맞지 않는다(두 레이저를 합쳐서).
    /// 근거리 판정 박스 피해는 <see cref="EliteAttack"/>이 따로 준다. 연출은 <see cref="EliteMeleeLaserVfx"/>가 이 결과를 읽어 그린다.
    /// </summary>
    public class EliteMeleeLaser : MonoBehaviour
    {
        private const int HitBufferSize = 16;
        // 한 프레임에 레이저가 이 각도(도)보다 많이 돌면 사이를 나눠 검사한다
        private const float SweepStepAngle = 5f;
        private const int MaxSweepSteps = 12;
        private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[HitBufferSize];

        // 레이저 한 줄. 수평 방향은 AimFrom에서 Origin으로 향하는 방향이고, 거기서 정한 각도만큼 아래로 기운다
        [Serializable]
        private class Beam
        {
            public Transform Origin;
            public Transform AimFrom;
            [NonSerialized] public Vector3 Direction;
            [NonSerialized] public float Length;
            [NonSerialized] public Vector3 PreviousDirection;
            [NonSerialized] public bool HasPrevious;
        }

        [SerializeField] private EliteAttack _attack;
        [SerializeField] private Beam[] _beams;
        // 근거리 예고가 시작된 뒤 레이저를 켜기까지의 시간(초). 회전 모션이 시작되는 시점에 맞춘다
        [SerializeField, Min(0f)] private float _startDelay = 0.53f;
        // 근거리 예고가 시작된 뒤 레이저를 끄는 시간(초)
        [SerializeField, Min(0f)] private float _endTime = 1.45f;
        // 레이저를 수평에서 아래로 기울이는 각도(도). 손이 높아 수평 레이저는 서 있는 대상의 머리 위로 지나가므로, 아래로 쏘아 바닥을 긁으며 돌게 한다
        [SerializeField, Range(0f, 80f)] private float _downAngle = 30f;
        [SerializeField, Min(0.1f)] private float _maxLength = 10f;
        [SerializeField, Min(0.01f)] private float _radius = 0.35f;
        // 레이저를 막는 것(바닥, 벽)
        [SerializeField] private LayerMask _obstacleLayers = ~0;
        // 레이저에 맞을 수 있는 것
        [SerializeField] private LayerMask _targetLayers = ~0;
        [SerializeField, Min(0f)] private float _damage = 5f;
        // 같은 대상이 다시 맞기까지의 시간(초)
        [SerializeField, Min(0.02f)] private float _hitCooldown = 0.25f;

        private readonly Dictionary<IDamageable, float> _nextHitTimes = new Dictionary<IDamageable, float>();
        private float _meleeStartTime = -1f;

        public bool IsFiring { get; private set; }
        public int BeamCount => _beams.Length;

        public Vector3 GetOrigin(int index) => _beams[index].Origin.position;
        public Vector3 GetDirection(int index) => _beams[index].Direction;
        public Vector3 GetEndPoint(int index) => GetOrigin(index) + _beams[index].Direction * _beams[index].Length;

        private void Awake()
        {
            if (_attack == null)
                _attack = GetComponentInParent<EliteAttack>();
        }

        private void OnEnable()
        {
            _attack.OnPhaseChanged += OnPhaseChanged;
            _attack.OnFinished += Stop;
            Stop();
        }

        private void OnDisable()
        {
            _attack.OnPhaseChanged -= OnPhaseChanged;
            _attack.OnFinished -= Stop;
            Stop();
        }

        private void OnPhaseChanged(EnemyAttackPhase phase)
        {
            if (phase == EnemyAttackPhase.Windup && _attack.CurrentPattern == EliteAttackPattern.Melee)
                _meleeStartTime = Time.time;
        }

        // 손뼈가 애니메이션으로 움직인 뒤에 레이저 방향을 정한다
        private void LateUpdate()
        {
            if (_meleeStartTime < 0f)
                return;

            // 공격이 피격·그로기·사망으로 끊기면 끝 알림이 오지 않으므로 직접 끈다
            if (!_attack.enabled)
            {
                Stop();
                return;
            }

            float elapsed = Time.time - _meleeStartTime;

            if (elapsed >= _endTime)
            {
                Stop();
                return;
            }

            if (elapsed < _startDelay)
                return;

            IsFiring = true;

            foreach (Beam beam in _beams)
            {
                AimBeam(beam);
                SweepDamage(beam);
                beam.PreviousDirection = beam.Direction;
                beam.HasPrevious = true;
            }
        }

        private void AimBeam(Beam beam)
        {
            Vector3 flat = beam.Origin.position - beam.AimFrom.position;
            flat.y = 0f;
            flat = flat.sqrMagnitude > 0.0001f ? flat.normalized : transform.forward;
            beam.Direction = Quaternion.AngleAxis(_downAngle, Vector3.Cross(Vector3.up, flat)) * flat;
            beam.Length = FindBlockDistance(beam.Origin.position, beam.Direction);
        }

        // 적과 피해 대상은 통과시키고, 그 밖의 가장 가까운 것(바닥, 벽)에서 멈춘다
        private float FindBlockDistance(Vector3 origin, Vector3 direction)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, s_hitBuffer, _maxLength, _obstacleLayers, QueryTriggerInteraction.Ignore);
            float nearest = _maxLength;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_hitBuffer[i];

                if (hit.distance >= nearest)
                    continue;

                if (hit.collider.GetComponentInParent<EnemyHealth>() != null || hit.collider.GetComponentInParent<IDamageable>() != null)
                    continue;

                nearest = hit.distance;
            }

            return nearest;
        }

        // 이전 프레임 방향에서 지금 방향까지 나눠 검사해, 빠르게 도는 레이저가 대상을 건너뛰지 않게 한다
        private void SweepDamage(Beam beam)
        {
            Vector3 origin = beam.Origin.position;
            Vector3 from = beam.HasPrevious ? beam.PreviousDirection : beam.Direction;
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Angle(from, beam.Direction) / SweepStepAngle), 1, MaxSweepSteps);

            for (int s = 1; s <= steps; s++)
            {
                Vector3 direction = Vector3.Slerp(from, beam.Direction, (float)s / steps);
                float length = s == steps ? beam.Length : FindBlockDistance(origin, direction);
                DamageAlong(origin, direction, length);
            }
        }

        private void DamageAlong(Vector3 origin, Vector3 direction, float length)
        {
            int count = Physics.SphereCastNonAlloc(origin, _radius, direction, s_hitBuffer, length, _targetLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = s_hitBuffer[i].collider;

                // 자신과 다른 적은 맞지 않는다
                if (hitCollider.GetComponentInParent<EnemyHealth>() != null)
                    continue;

                IDamageable damageable = hitCollider.GetComponentInParent<IDamageable>();

                if (damageable == null)
                    continue;

                if (_nextHitTimes.TryGetValue(damageable, out float nextTime) && Time.time < nextTime)
                    continue;

                _nextHitTimes[damageable] = Time.time + _hitCooldown;
                damageable.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(_damage),
                    Element = DamageElement.Lightning,
                    Point = s_hitBuffer[i].point == Vector3.zero ? hitCollider.bounds.center : s_hitBuffer[i].point,
                    Direction = direction,
                    Source = _attack.gameObject
                });
            }
        }

        private void Stop()
        {
            _meleeStartTime = -1f;
            IsFiring = false;
            _nextHitTimes.Clear();

            if (_beams == null)
                return;

            foreach (Beam beam in _beams)
                beam.HasPrevious = false;
        }

        private void OnDrawGizmosSelected()
        {
            if (!IsFiring)
                return;

            Gizmos.color = new Color(0.7f, 0.4f, 1f);

            for (int i = 0; i < _beams.Length; i++)
                Gizmos.DrawLine(GetOrigin(i), GetEndPoint(i));
        }
    }
}
