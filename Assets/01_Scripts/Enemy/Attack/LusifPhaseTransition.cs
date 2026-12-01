using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum LusifPhaseTransitionStep
    {
        // 포효와 함께 양초가 생긴 순간
        Begin,
        // 충전이 시작된 순간. 이 뒤 필드 전체 공격까지 양초를 켤 시간이다
        Charge,
        // 충전을 마친 구체가 떨어지기 시작한 순간. 땅에 닿은 뒤 필드 전체 공격으로 터진다
        Drop,
        // 필드 전체 공격이 터진 순간
        Blast,
        // 정상적으로 끝나 양초를 치운 순간
        End,
        // 공격이 꺼지거나 리셋되어 중간에 끊긴 순간
        Cancel
    }

    /// <summary>
    /// 보스 Lusif의 페이즈 전환 공격 기믹을 실행한다. 양초 생성·제거, 보스 무적 켜고 끄기,
    /// 필드 전체 공격 순간 대상이 켜진 양초의 보호막 안인지 판정해 피해 주기, 단계 알림을 맡는다.
    /// 언제 어떤 단계를 실행할지(시간 흐름)는 LusifAttack이 정한다. 스스로 코루틴을 갖지 않으므로 공격이 꺼지면 함께 멈춘다.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth))]
    public class LusifPhaseTransition : MonoBehaviour
    {
        [SerializeField, Required, AssetsOnly] private LusifCandle _candlePrefab;
        [SerializeField, Min(1)] private int _candleCount = 3;
        // 전환을 시작한 보스 위치에서 양초까지의 수평 거리
        [SerializeField, Min(0f)] private float _candleRingRadius = 7f;
        // 보호막 밖에서 필드 전체 공격을 맞으면 받는 피해
        [SerializeField, Min(0f)] private float _blastDamage = 150f;

        private readonly List<LusifCandle> _candles = new List<LusifCandle>();
        private EnemyHealth _health;
        private TargetableEnemy _targetable;

        [ShowInInspector, ReadOnly] public bool IsRunning { get; private set; }
        public IReadOnlyList<LusifCandle> Candles => _candles;
        // 마지막 낙하 단계에서 받은, 낙하 시작부터 폭발까지의 시간(초)
        public float DropDuration { get; private set; }

        // 단계와, 필드 전체 공격 단계에서는 대상이 보호막으로 막았는지를 알린다 (다른 단계는 false)
        public event Action<LusifPhaseTransitionStep, bool> OnStep;

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _targetable = GetComponent<TargetableEnemy>();
        }

        // 보스를 무적으로 만들고(자동 조준에서도 빼서 플레이어 공격이 양초로 향하게 한다), 보스 위치를 중심으로 양초를 원형으로 놓는다. 첫 양초는 보스 정면 쪽이다
        public void Begin()
        {
            Clear();
            IsRunning = true;
            _health.SetInvulnerable(true);

            if (_targetable != null)
                _targetable.SetAutoAimExcluded(true);

            Vector3 center = transform.position;
            float baseAngle = Mathf.Atan2(transform.forward.z, transform.forward.x);

            for (int i = 0; i < _candleCount; i++)
            {
                float angle = baseAngle + i * Mathf.PI * 2f / _candleCount;
                Vector3 position = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * _candleRingRadius;

                if (NavMesh.SamplePosition(position, out NavMeshHit hit, _candleRingRadius, NavMesh.AllAreas))
                    position = hit.position;

                Vector3 toCenter = center - position;
                toCenter.y = 0f;
                Quaternion rotation = toCenter.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toCenter, Vector3.up) : Quaternion.identity;
                _candles.Add(Instantiate(_candlePrefab, position, rotation));
            }

            OnStep?.Invoke(LusifPhaseTransitionStep.Begin, false);
        }

        public void Charge()
        {
            OnStep?.Invoke(LusifPhaseTransitionStep.Charge, false);
        }

        // 폭발까지 남은 시간을 함께 받아 둔다. 연출은 구체가 이 시간 동안 떨어져 폭발 순간 땅에 닿게 한다
        public void Drop(float timeUntilBlast)
        {
            DropDuration = timeUntilBlast;
            OnStep?.Invoke(LusifPhaseTransitionStep.Drop, false);
        }

        // 대상이 켜진 양초 하나의 보호막 안이면 막고, 밖이면 대상에게 피해를 준다. 대상이 없으면 막은 것으로 본다
        public bool Blast(Transform target)
        {
            bool blocked = target == null || IsShielded(target.position);

            if (!blocked)
            {
                IDamageable damageable = target.GetComponentInChildren<IDamageable>();

                damageable?.TakeDamage(new DamageInfo
                {
                    Amount = EnemyAttackDamage.Calculate(_blastDamage),
                    Point = target.position,
                    Direction = GetFlatDirection(transform.position, target.position),
                    Source = gameObject
                });
            }

            OnStep?.Invoke(LusifPhaseTransitionStep.Blast, blocked);
            return blocked;
        }

        public void End()
        {
            Clear();
            OnStep?.Invoke(LusifPhaseTransitionStep.End, false);
        }

        // 진행 중일 때만 정리한다. 무적이 켜진 채 남으면 보스를 잡을 수 없으므로 끊긴 경우에도 반드시 끈다
        public void Cancel()
        {
            if (!IsRunning)
                return;

            Clear();
            OnStep?.Invoke(LusifPhaseTransitionStep.Cancel, false);
        }

        private bool IsShielded(Vector3 point)
        {
            foreach (LusifCandle candle in _candles)
            {
                if (candle != null && candle.IsShielding(point))
                    return true;
            }

            return false;
        }

        private void Clear()
        {
            foreach (LusifCandle candle in _candles)
            {
                if (candle != null)
                    Destroy(candle.gameObject);
            }

            _candles.Clear();
            IsRunning = false;
            _health.SetInvulnerable(false);

            if (_targetable != null)
                _targetable.SetAutoAimExcluded(false);
        }

        private static Vector3 GetFlatDirection(Vector3 from, Vector3 to)
        {
            Vector3 direction = to - from;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        }

        private void OnDestroy()
        {
            // 보스가 사라지면 남은 양초도 치운다
            foreach (LusifCandle candle in _candles)
            {
                if (candle != null)
                    Destroy(candle.gameObject);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.1f);
            Vector3 center = transform.position;
            float baseAngle = Mathf.Atan2(transform.forward.z, transform.forward.x);

            for (int i = 0; i < _candleCount; i++)
            {
                float angle = baseAngle + i * Mathf.PI * 2f / _candleCount;
                Gizmos.DrawWireSphere(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * _candleRingRadius, 0.4f);
            }
        }
    }
}
