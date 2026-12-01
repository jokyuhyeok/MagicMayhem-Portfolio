using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    /// <summary>
    /// 패링당했을 때의 반응. 플레이어가 이 적의 공격을 패링으로 막으면 정해진 시간 동안 경직시키고, 패링한 쪽에서 멀어지는 방향으로 밀어낸다.
    /// 경직은 상태 머신이 맡는다 (공격이 끊기고 공격 이펙트도 함께 정리된다). 이 컴포넌트가 없는 적은 공격만 막히고 반응하지 않는다.
    /// 패링 처리를 넘겨 받은 쪽이 있으면(Lusif 찌르기의 튕김 등) 경직과 넉백 모두 그쪽이 정한다.
    /// </summary>
    [RequireComponent(typeof(EnemyStateMachine))]
    public class EnemyParryReaction : MonoBehaviour, IParryable
    {
        [SerializeField, Min(0f)] private float _staggerDuration = 1.5f;
        [Tooltip("경직이 끝난 뒤 다시 공격을 시작하기까지 기다리는 시간(초). 추적은 바로 다시 한다")]
        [SerializeField, Min(0f)] private float _attackDelayAfterStagger = 1f;

        [Header("Knockback")]
        [Tooltip("패링당했을 때 패링한 쪽에서 멀어지는 수평 방향으로 밀려나는 거리(미터). 0이면 밀려나지 않는다")]
        [SerializeField, Min(0f)] private float _knockbackDistance = 1.5f;
        [Tooltip("밀려나는 데 걸리는 시간(초). 처음에 빠르고 끝에 느려진다")]
        [SerializeField, Min(0.01f)] private float _knockbackDuration = 0.25f;

        private EnemyStateMachine _stateMachine;
        private NavMeshAgent _agent;
        private Coroutine _knockbackRoutine;
        // 엘리트·보스에만 있다
        private EnemyGroggyGauge _groggy;
        private EnemyHealth _health;
        // 패링 처리를 넘겨 받은 쪽. 있으면 경직·그로기 대신 이쪽에 알린다 (보스 Lusif의 마지막 전환)
        private Action<GameObject> _override;

        // 패링 처리를 넘겨 받는다. 넘겨 받은 쪽이 끝날 때 반드시 Release로 돌려준다
        public void TakeOver(Action<GameObject> handler)
        {
            _override = handler;
        }

        // 넘겨 받은 쪽이 같을 때만 돌려받는다
        public void Release(Action<GameObject> handler)
        {
            if (_override == handler)
                _override = null;
        }

        private void Awake()
        {
            _stateMachine = GetComponent<EnemyStateMachine>();
            TryGetComponent(out _groggy);
            TryGetComponent(out _health);
            TryGetComponent(out _agent);
        }

        private void OnDisable()
        {
            StopKnockback();
        }

        // 패링당한 순간. 처리를 넘겨 받은 쪽이 있어도 알린다 (소리처럼 반응 방식과 무관한 곳이 쓴다)
        public event Action Parried;

        public void OnParried(GameObject parrier)
        {
            if (!isActiveAndEnabled)
                return;

            Parried?.Invoke();

            if (_override != null)
            {
                _override(parrier);
                return;
            }

            _stateMachine.Stagger(_staggerDuration, _attackDelayAfterStagger);

            bool dead = _health != null && _health.IsDead;

            if (_groggy != null && !dead)
                _groggy.AccumulateParry();

            if (!dead)
                StartKnockback(parrier);
        }

        // 패링한 쪽에서 멀어지는 수평 방향으로 밀어낸다. 이미 밀려나는 중이면 새로 시작한다
        private void StartKnockback(GameObject parrier)
        {
            if (_knockbackDistance <= 0f || _agent == null || !_agent.isOnNavMesh)
                return;

            Vector3 direction = parrier != null ? transform.position - parrier.transform.position : -transform.forward;
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.0001f)
                direction = -transform.forward;

            StopKnockback();
            _knockbackRoutine = StartCoroutine(KnockbackRoutine(direction.normalized));
        }

        // NavMeshAgent.Move로 움직여 벽이나 NavMesh 끝을 넘지 않는다
        private IEnumerator KnockbackRoutine(Vector3 direction)
        {
            float start = Time.time;
            float travelled = 0f;

            while (true)
            {
                float progress = Mathf.Clamp01((Time.time - start) / _knockbackDuration);
                float next = _knockbackDistance * EnemyEasing.OutCubic(progress);

                if (_agent.isOnNavMesh)
                    _agent.Move(direction * (next - travelled));

                travelled = next;

                if (progress >= 1f)
                    break;

                yield return null;
            }

            _knockbackRoutine = null;
        }

        private void StopKnockback()
        {
            if (_knockbackRoutine == null)
                return;

            StopCoroutine(_knockbackRoutine);
            _knockbackRoutine = null;
        }
    }
}
