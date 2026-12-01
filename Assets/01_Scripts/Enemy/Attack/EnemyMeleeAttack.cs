using System;
using System.Collections;
using UnityEngine;

namespace Enemy
{
    [RequireComponent(typeof(EnemyPlayerDetector))]
    public class EnemyMeleeAttack : MonoBehaviour, IEnemyAttack
    {
        [Header("Timing")]
        [SerializeField, Min(0f)] private float _startDelay = 0.3f;
        [SerializeField, Min(0f)] private float _windupDuration = 0.7f;
        [SerializeField, Min(0f)] private float _strikeDuration = 0.15f;
        [SerializeField, Min(0f)] private float _recoveryDuration = 0.6f;
        [SerializeField, Min(0f)] private float _cooldown = 1f;

        [Header("Hit")]
        [SerializeField, Min(0f)] private float _damage = 10f;
        [SerializeField, Min(0.1f)] private float _hitReach = 2.5f;
        [SerializeField, Min(0.1f)] private float _hitWidth = 1.5f;
        [SerializeField, Min(0.1f)] private float _hitHeight = 2f;
        [SerializeField] private LayerMask _targetLayers = ~0;
        [Tooltip("피해 속성. None이면 속성 없는 피해를 준다")]
        [SerializeField] private DamageElement _element = DamageElement.None;

        private EnemyPlayerDetector _detector;
        // 없으면 회피 예고를 띄우지 않는다
        private EnemyDodgeCue _dodgeCue;
        private Coroutine _attackRoutine;
        private Vector3 _attackDirection;
        private float _nextAttackTime;

        public bool CanAttack => Time.time >= _nextAttackTime;

        public event Action<EnemyAttackPhase> OnPhaseChanged;
        public event Action OnFinished;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            TryGetComponent(out _dodgeCue);
            enabled = false;
        }

        private void OnEnable()
        {
            _attackRoutine = StartCoroutine(AttackRoutine());
        }

        private void OnDisable()
        {
            if (_dodgeCue != null)
                _dodgeCue.Cancel();

            if (_attackRoutine != null)
            {
                StopCoroutine(_attackRoutine);
                _attackRoutine = null;
            }
        }

        // 꺼지면 OnDisable이 진행 중인 공격 루틴(예약된 타격 포함)을 멈춘다
        public void ResetAttack()
        {
            enabled = false;
            _nextAttackTime = 0f;
        }

        private IEnumerator AttackRoutine()
        {
            if (_startDelay > 0f)
                yield return new WaitForSeconds(_startDelay);

            Transform target = _detector.CurrentTarget;

            if (target == null)
            {
                Finish();
                yield break;
            }

            LockDirection(target);

            OnPhaseChanged?.Invoke(EnemyAttackPhase.Windup);

            if (_dodgeCue != null)
                _dodgeCue.Schedule(_windupDuration);

            yield return new WaitForSeconds(_windupDuration);

            OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
            ApplyDamage();
            yield return new WaitForSeconds(_strikeDuration);

            OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
            yield return new WaitForSeconds(_recoveryDuration);

            Finish();
        }

        private void LockDirection(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;

            _attackDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_attackDirection, Vector3.up);
        }

        private void ApplyDamage()
        {
            EnemyMeleeHitBox.Apply(transform, _attackDirection, _hitReach, _hitWidth, _hitHeight, _targetLayers, _damage, _element);
        }

        private void Finish()
        {
            _attackRoutine = null;
            _nextAttackTime = Time.time + _cooldown;
            OnFinished?.Invoke();
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 direction = Application.isPlaying && _attackDirection != Vector3.zero
                ? _attackDirection
                : transform.forward;

            EnemyMeleeHitBox.DrawGizmo(transform.position, direction, _hitReach, _hitWidth, _hitHeight);
        }
    }
}
