using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 원거리 공격. 예고(Windup) → 타격(Strike) → 빈틈(Recovery) 순서로 진행하며 타격 단계에서 투사체를 한 발 발사한다.
    /// 발사 방향은 예고를 시작하는 순간 한 번만 읽어 고정한다.
    /// 중간에 꺼지면 진행 중인 흐름만 정리하고, 이미 날아간 투사체는 그대로 둔다.
    /// 패링 신호는 보내지 않는다.
    /// </summary>
    [RequireComponent(typeof(EnemyPlayerDetector))]
    public class EnemyRangedAttack : MonoBehaviour, IEnemyAttack
    {
        [Header("Timing")]
        [SerializeField, Min(0f)] private float _startDelay = 0.3f;
        [SerializeField, Min(0f)] private float _windupDuration = 0.7f;
        [SerializeField, Min(0f)] private float _strikeDuration = 0.15f;
        [SerializeField, Min(0f)] private float _recoveryDuration = 0.6f;
        [SerializeField, Min(0f)] private float _cooldown = 1f;

        [Header("Fire")]
        [SerializeField, Min(0f)] private float _damage = 10f;
        [SerializeField, Required] private Transform _muzzle;
        [SerializeField, Required, AssetsOnly] private EnemyProjectile _projectilePrefab;

        private EnemyPlayerDetector _detector;
        // 없으면 회피 예고를 띄우지 않는다
        private EnemyDodgeCue _dodgeCue;
        private Coroutine _attackRoutine;
        private Vector3 _attackDirection;
        // 예고 시작 순간에 고정한 대상의 몸 중심. 총구에서 이 지점을 향해 쏜다 (총구 높이가 달라도 대상에 닿게)
        private Vector3 _aimPoint;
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

            // 이미 발사된 투사체는 날아가게 둔다. 전투 경계(체크포인트 복귀, 새 전투 시작)에서 EnemyProjectile.DespawnAll로 정리된다
            if (_attackRoutine != null)
            {
                StopCoroutine(_attackRoutine);
                _attackRoutine = null;
            }
        }

        // 꺼지면 OnDisable이 진행 중인 공격 루틴(예약된 발사 포함)을 멈춘다. 날아간 투사체는 건드리지 않는다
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

            // 원거리는 발사 순간을 타격 순간으로 본다
            if (_dodgeCue != null)
                _dodgeCue.Schedule(_windupDuration);

            yield return new WaitForSeconds(_windupDuration);

            OnPhaseChanged?.Invoke(EnemyAttackPhase.Strike);
            Fire();
            yield return new WaitForSeconds(_strikeDuration);

            OnPhaseChanged?.Invoke(EnemyAttackPhase.Recovery);
            yield return new WaitForSeconds(_recoveryDuration);

            Finish();
        }

        // 예고를 시작하는 순간 한 번만 읽는다. 이후 대상이 움직이거나 교체돼도 다시 읽지 않는다
        private void LockDirection(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;

            _attackDirection = toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_attackDirection, Vector3.up);
            _aimPoint = EnemyPlayerDetector.GetAimPoint(target);
        }

        private void Fire()
        {
            Vector3 toAim = _aimPoint - _muzzle.position;
            Vector3 direction = toAim.sqrMagnitude > 0.0001f ? toAim.normalized : _attackDirection;

            EnemyProjectile projectile = Instantiate(
                _projectilePrefab,
                _muzzle.position,
                Quaternion.LookRotation(direction, Vector3.up));

            projectile.Launch(direction, gameObject, _damage);
        }

        private void Finish()
        {
            _attackRoutine = null;
            _nextAttackTime = Time.time + _cooldown;
            OnFinished?.Invoke();
        }
    }
}
