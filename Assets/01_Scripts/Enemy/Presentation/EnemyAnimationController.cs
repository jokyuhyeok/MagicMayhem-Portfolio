using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    [RequireComponent(typeof(EnemyStateMachine), typeof(EnemyHealth))]
    [RequireComponent(typeof(NavMeshAgent))]
    [InfoBox("IEnemyAttack을 구현한 공격 컴포넌트(EnemyMeleeAttack, EnemyRangedAttack 등)가 필요합니다.", InfoMessageType.Error, nameof(IsAttackMissing))]
    public class EnemyAnimationController : MonoBehaviour
    {
        private static readonly int s_speedParameter = Animator.StringToHash("Speed");
        private static readonly int s_attackParameter = Animator.StringToHash("Attack");
        private static readonly int s_hitParameter = Animator.StringToHash("Hit");
        private static readonly int s_isDeadParameter = Animator.StringToHash("IsDead");
        private static readonly int s_isGroggyParameter = Animator.StringToHash("IsGroggy");

        [Header("Settings")]
        [SerializeField, Min(0f)] private float _speedDampTime = 0.1f;
        [Tooltip("Attack 트리거를 거는 공격 단계. 공격 모션의 타격 시점이 이 단계와 맞도록 고른다.")]
        [SerializeField] private EnemyAttackPhase _attackTriggerPhase = EnemyAttackPhase.Windup;
        [Tooltip("위 단계가 시작된 뒤 Attack 트리거를 걸기까지 기다리는 시간(초). 모션의 타격 시점이 예고보다 짧을 때 (예고 시간 - 모션의 타격 시점)으로 두면 모션 정점이 타격과 맞는다. 0이면 바로 건다.")]
        [SerializeField, Min(0f)] private float _attackTriggerDelay;

        private Animator _animator;
        private NavMeshAgent _agent;
        private EnemyStateMachine _stateMachine;
        private IEnemyAttack _attack;
        private EnemyHealth _health;
        // 공격이 패턴마다 다른 모션을 쓰면 있다 (엘리트, 보스). 없으면 기본 Attack 트리거를 설정한 단계·지연으로 건다
        private IEnemyAttackMotion _attackMotion;
        // 지연 중인 트리거 (지연이 끝났을 때 걸 트리거)
        private int _pendingAttackTrigger;
        private float _lastHealthRatio = 1f;
        private Coroutine _attackTriggerRoutine;
        private int _lastHitFrame = -1;

        private bool IsAttackMissing => GetComponent<IEnemyAttack>() == null;

        private void Awake()
        {
            _animator = GetComponentInChildren<Animator>();
            _agent = GetComponent<NavMeshAgent>();
            _stateMachine = GetComponent<EnemyStateMachine>();
            _attack = GetComponent<IEnemyAttack>();
            _health = GetComponent<EnemyHealth>();
            _attackMotion = GetComponent<IEnemyAttackMotion>();
        }

        private void OnEnable()
        {
            _stateMachine.OnStateChanged += OnStateChanged;
            _attack.OnPhaseChanged += OnPhaseChanged;
            _health.OnHealthChanged += OnHealthChanged;

            // 꺼져 있는 동안 죽었다면 놓친 사망 알림을 여기서 따라잡는다
            if (_stateMachine.State == EnemyState.Dead)
                _animator.SetBool(s_isDeadParameter, true);

            _animator.SetBool(s_isGroggyParameter, _stateMachine.IsGroggy);
        }

        private void OnDisable()
        {
            _stateMachine.OnStateChanged -= OnStateChanged;
            _attack.OnPhaseChanged -= OnPhaseChanged;
            _health.OnHealthChanged -= OnHealthChanged;

            CancelPendingAttackTrigger();
        }

        private void Update()
        {
            float speed = _agent.velocity.magnitude;

            // 등장 연출로 제자리에서 돌아서는 동안에는 걷기 모션을 보인다
            if (_stateMachine.IsTurningInPlace)
                speed = Mathf.Max(speed, _agent.speed);

            _animator.SetFloat(s_speedParameter, speed, _speedDampTime, Time.deltaTime);
        }

        private void OnStateChanged(EnemyState state)
        {
            if (state == EnemyState.Returning)
            {
                CancelPendingAttackTrigger();
                ResetAttackTriggers();
            }
            if (state == EnemyState.Dead)
                _animator.SetBool(s_isDeadParameter, true);

            // 경직: 걸려 있던 공격 모션을 거두고 피격 모션으로 휘청인다
            if (state == EnemyState.Staggered)
            {
                CancelPendingAttackTrigger();
                ResetAttackTriggers();
                TriggerHit();
            }

            // 그로기: 걸려 있던 공격·피격 모션을 거두고 그로기 모션을 재생한다. 그로기가 끝나면(다른 상태로 바뀌면) 끈다
            if (state == EnemyState.Groggy)
            {
                CancelPendingAttackTrigger();
                ResetAttackTriggers();
                _animator.ResetTrigger(s_hitParameter);
            }

            _animator.SetBool(s_isGroggyParameter, state == EnemyState.Groggy);
        }

        // 재등장·체크포인트 복귀 뒤 호출된다. 남은 모션 예약과 트리거를 지우고 Animator를 처음 상태로 되돌린 뒤
        // 복원된 상태(사망 여부, HP 비율)에 맞춘다. 복원은 피해가 아니므로 Hit을 걸지 않는다
        public void ResetForRestore()
        {
            CancelPendingAttackTrigger();
            _animator.Rebind();
            _animator.Update(0f);
            _animator.SetBool(s_isDeadParameter, _stateMachine.State == EnemyState.Dead);
            _animator.SetBool(s_isGroggyParameter, _stateMachine.IsGroggy);
            _lastHealthRatio = _health.HealthRatio;
            _lastHitFrame = -1;
        }

        private void OnPhaseChanged(EnemyAttackPhase phase)
        {
            int trigger = _attackMotion != null ? _attackMotion.CurrentMotionTrigger : s_attackParameter;

            // 준비 동작이 클립에 들어 있는 공격(엘리트 콤보, 보스)은 공격이 시작될 때(예고) 설정한 단계와 무관하게 바로 모션에 들어간다
            if (_attackMotion != null && _attackMotion.CurrentMotionTiming == EnemyAttackMotionTiming.AtStart)
            {
                if (phase == EnemyAttackPhase.Windup)
                {
                    CancelPendingAttackTrigger();
                    _animator.SetTrigger(trigger);
                }

                return;
            }

            if (phase != _attackTriggerPhase)
                return;

            CancelPendingAttackTrigger();

            if (_attackTriggerDelay <= 0f)
            {
                _animator.SetTrigger(trigger);
                return;
            }

            _pendingAttackTrigger = trigger;
            _attackTriggerRoutine = StartCoroutine(TriggerAttackAfterDelay());
        }

        // 경직·그로기 때 소비되지 않은 공격 모션 요청을 지운다
        private void ResetAttackTriggers()
        {
            _animator.ResetTrigger(s_attackParameter);

            if (_attackMotion == null)
                return;

            foreach (int trigger in _attackMotion.MotionTriggers)
                _animator.ResetTrigger(trigger);
        }

        private IEnumerator TriggerAttackAfterDelay()
        {
            yield return new WaitForSeconds(_attackTriggerDelay);

            _attackTriggerRoutine = null;

            // 기다리는 동안 공격이 피격이나 사망으로 끊겼다면 모션만 늦게 재생하지 않는다
            if (_attack.enabled)
                _animator.SetTrigger(_pendingAttackTrigger);
        }

        private void CancelPendingAttackTrigger()
        {
            if (_attackTriggerRoutine == null)
                return;

            StopCoroutine(_attackTriggerRoutine);
            _attackTriggerRoutine = null;
        }

        private void OnHealthChanged(float ratio)
        {
            bool tookDamage = ratio < _lastHealthRatio;
            _lastHealthRatio = ratio;

            if (tookDamage && ratio > 0f)
                TriggerHit();
        }

        // Hit을 거는 유일한 입구. HP 감소와 경직 진입이 같은 프레임에 겹쳐도(폭발) 한 번만 건다.
        // 그로기 중에는 피격 모션이 그로기 모션을 끊지 않도록 건 하지 않는다 (무방비 중에는 피해가 늘어 피격이 잦다)
        private void TriggerHit()
        {
            if (_stateMachine.IsGroggy || _lastHitFrame == Time.frameCount)
                return;

            _lastHitFrame = Time.frameCount;
            _animator.SetTrigger(s_hitParameter);
        }
    }
}
