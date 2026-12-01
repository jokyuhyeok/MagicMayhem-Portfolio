using System;
using System.Collections;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    public enum EnemyState
    {
        Idle,
        Alert,
        Chase,
        Attack,
        // 패링당하는 등으로 잠깐 멈춘 상태. 이동, 공격, 감지를 모두 끄고 정해진 시간 뒤 추적으로 돌아간다
        Staggered,
        // 그로기 게이지가 가득 차 무방비로 멈춘 상태. 경직과 같이 이동, 공격, 감지를 모두 끄고 정해진 시간 뒤 추적으로 돌아간다.
        // 경직보다 우선한다 (경직을 대체하고, 그로기 중의 경직 요청과 그로기 재진입은 무시한다)
        Groggy,
        Dead,
        Returning
    }

    [RequireComponent(typeof(EnemyPlayerDetector))]
    [RequireComponent(typeof(EnemyHealth))]
    [InfoBox("IEnemyAttack을 구현한 공격 컴포넌트(EnemyMeleeAttack, EnemyRangedAttack 등)가 필요합니다.", InfoMessageType.Error, nameof(IsAttackMissing))]
    [InfoBox("IEnemyPositioner를 구현한 위치 잡기 컴포넌트(EnemyChase, EnemyKiting 등)가 필요합니다.", InfoMessageType.Error, nameof(IsPositionerMissing))]
    public class EnemyStateMachine : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField, Min(0f)] private float _alertDuration = 0.5f;

        private EnemyPlayerDetector _detector;
        private IEnemyPositioner _positioner;
        private IEnemyAttack _attack;
        private EnemyHealth _health;
        // 엘리트·보스에만 있다 (없으면 그로기에 들어가지 않는다)
        private EnemyGroggyGauge _groggyGauge;
        // 제자리에서 돌아설 때 회전 속도를 읽는다 (없으면 기본값)
        private NavMeshAgent _agent;
        private Coroutine _alertRoutine;
        private Coroutine _staggerRoutine;
        private Coroutine _groggyRoutine;
        private float _attackBlockedUntil;  // 이 시각(게임 시간)까지는 추적 중이어도 공격을 시작하지 않는다 (경직 직후)
        private bool _held;  // 등장 연출이 붙잡는 동안 추적 상태여도 이동·공격하지 않고 플레이어 쪽으로 돌아서기만 한다 (Hold ~ ReleaseHold)
        private float _holdUntil;  // 이 시각(게임 시간)까지는 추적 상태여도 제자리에 서 있는다 (등장 연출 직후)
        private int _turnDirection;  // 등장 연출 중 제자리에서 도는 방향. 1이면 시계, -1이면 반시계(위에서 볼 때), 0이면 아직 정하지 않음
        private bool _hasState;

        private bool IsAttackMissing => GetComponent<IEnemyAttack>() == null;
        private bool IsPositionerMissing => GetComponent<IEnemyPositioner>() == null;

        public EnemyState State { get; private set; }

        // 등장 연출로 제자리에 선 채 플레이어 쪽으로 돌고 있는지 (EnemyAnimationController가 걷기 모션을 보인다)
        public bool IsTurningInPlace { get; private set; }

        // 그로기(무방비) 중인지
        public bool IsGroggy => State == EnemyState.Groggy;

        public event Action<EnemyState> OnStateChanged;

        private void Awake()
        {
            _detector = GetComponent<EnemyPlayerDetector>();
            _positioner = GetComponent<IEnemyPositioner>();
            _attack = GetComponent<IEnemyAttack>();
            _health = GetComponent<EnemyHealth>();
            TryGetComponent(out _groggyGauge);
            TryGetComponent(out _agent);
        }

        private void Start()
        {
            // 처음 켜질 때 OnEnable이 이미 상태를 정했다면(죽음, 발견) 덮어쓰지 않는다
            if (!_hasState)
                SetState(EnemyState.Idle);
        }

        private void OnEnable()
        {
            _detector.OnDetected += OnDetected;
            _attack.OnFinished += OnAttackFinished;
            _health.OnDied += OnDied;

            if (_groggyGauge != null)
                _groggyGauge.OnFull += OnGroggyFull;

            // 꺼져 있는 동안 죽었다면 놓친 사망 알림을 여기서 따라잡는다
            if (_health.IsDead)
            {
                if (State != EnemyState.Dead)
                    SetState(EnemyState.Dead);

                return;
            }

            switch (State)
            {
                case EnemyState.Idle:
                    // 꺼져 있는 동안 발견했다면 놓친 발견 알림을 여기서 따라잡는다
                    if (_detector.HasDetected)
                        SetState(EnemyState.Alert);

                    break;
                case EnemyState.Alert:
                    _alertRoutine = StartCoroutine(AlertRoutine());
                    break;
                case EnemyState.Attack:
                case EnemyState.Staggered:
                case EnemyState.Groggy:
                    // 꺼져 있는 동안 중단된 공격, 경직, 그로기는 이어 하지 않고 추적으로 돌아간다
                    if (State == EnemyState.Groggy)
                        EndGroggyGauge();

                    SetState(EnemyState.Chase);
                    break;
            }
        }

        private void OnDisable()
        {
            _detector.OnDetected -= OnDetected;
            _attack.OnFinished -= OnAttackFinished;
            _health.OnDied -= OnDied;

            if (_groggyGauge != null)
                _groggyGauge.OnFull -= OnGroggyFull;

            StopAlertRoutine();
            StopStaggerRoutine();
            StopGroggyRoutine();
            IsTurningInPlace = false;

            if (State == EnemyState.Attack)
                _attack.enabled = false;
        }

        // 하던 일(추적, 공격)을 끊고 duration초 동안 멈췄다가 추적으로 돌아간다. 이미 경직 중이면 시간을 새로 센다.
        // 추적으로 돌아간 뒤에도 attackDelay초 동안은 공격을 시작하지 않는다 (끊긴 공격은 쿨다운이 걸리지 않으므로 바로 다시 공격하지 않게 한다).
        // 죽었거나 아직 플레이어를 발견하기 전(대기, 경계)이거나 그로기 중이면 무시한다 (그로기가 경직보다 우선한다)
        public void Stagger(float duration, float attackDelay)
        {
            if (!isActiveAndEnabled || State is EnemyState.Dead or EnemyState.Idle or EnemyState.Alert or EnemyState.Groggy or EnemyState.Returning)
                return;

            StopStaggerRoutine();
            SetState(EnemyState.Staggered);
            _staggerRoutine = StartCoroutine(StaggerRoutine(duration, attackDelay));
        }

        // 하던 일(추적, 공격, 경직)을 끊고 duration초 동안 무방비로 멈췄다가 추적으로 돌아간다. 경직 중이면 경직을 대체한다.
        // 추적으로 돌아간 뒤에도 attackDelay초 동안은 공격을 시작하지 않는다.
        // 죽었거나 아직 플레이어를 발견하기 전(대기, 경계)이거나 이미 그로기 중이면 무시한다 (시간을 새로 세지 않는다).
        // 진입했으면 true, 무시했으면 false
        public bool EnterGroggy(float duration, float attackDelay)
        {
            if (!isActiveAndEnabled || State is EnemyState.Dead or EnemyState.Idle or EnemyState.Alert or EnemyState.Groggy or EnemyState.Returning)
                return false;

            StopStaggerRoutine();
            SetState(EnemyState.Groggy);
            _groggyRoutine = StartCoroutine(GroggyRoutine(duration, attackDelay));
            return true;
        }

        // 그로기 게이지가 가득 찼을 때. 들어가면 지속시간에 걸쳐 게이지를 줄이고, 진입이 거절되면 그 축적은 무시하고 게이지를 비운다
        // (비우지 않으면 가득 찬 채로 남아 이후 가득 참 알림이 다시 나지 않는다)
        private void OnGroggyFull()
        {
            float duration = _groggyGauge.GroggyDuration;

            if (EnterGroggy(duration, _groggyGauge.AttackDelayAfterGroggy))
                _groggyGauge.BeginDrain(duration);
            else
                _groggyGauge.ResetGroggy();
        }

        // 그로기가 끝나 추적으로 복귀할 때 게이지를 비우고 재축적 제한을 시작한다
        private void EndGroggyGauge()
        {
            if (_groggyGauge != null)
                _groggyGauge.EndGroggy();
        }

        // 등장 연출(WaveIntroCamera)이 시작될 때 부른다. 발견·경계는 그대로 하지만, ReleaseHold를 부를 때까지
        // 이동도 공격도 하지 않고 제자리에서 플레이어 쪽으로 돌아서기만 한다
        public void Hold()
        {
            _held = true;
            _turnDirection = 0;

            if (State == EnemyState.Chase)
                _positioner.enabled = false;
        }

        // 등장 연출이 끝날 때 부른다. duration초 동안 더 제자리에 서 있다가 추적·공격을 시작한다
        public void ReleaseHold(float duration)
        {
            _held = false;
            _holdUntil = Time.time + duration;
            _attackBlockedUntil = Mathf.Max(_attackBlockedUntil, _holdUntil);

            if (State == EnemyState.Chase)
                _positioner.enabled = false;

            // 걷던 중이었으면 미끄러지지 않고 바로 선다
            if (duration > 0f && _agent != null && _agent.isOnNavMesh)
                _agent.velocity = Vector3.zero;
        }

        // 재등장·체크포인트 복귀용. 진행 중인 경계·경직·그로기와 공격 차단을 정리하고 대기(살아 있음) 또는 사망 상태로 바로 둔다
        public void ResetState(bool isDead)
        {
            StopAlertRoutine();
            StopStaggerRoutine();
            StopGroggyRoutine();
            _attackBlockedUntil = 0f;
            _held = false;
            _holdUntil = 0f;
            _turnDirection = 0;
            IsTurningInPlace = false;
            SetState(isDead ? EnemyState.Dead : EnemyState.Idle);
        }

        public void BeginReturn()
        {
            if (_health.IsDead) return;
            ResetState(false);
            SetState(EnemyState.Returning);
            _detector.SetSuppressed(true);
        }

        public void FinishReturn()
        {
            if (_health.IsDead) return;
            _detector.ResetDetection();
            SetState(EnemyState.Idle);
        }

        private void Update()
        {
            // 등장 연출 뒤 제자리에 세워 둔 시간이 지나면 다시 움직이게 한다
            if (State == EnemyState.Chase && !_positioner.enabled && !_held && Time.time >= _holdUntil)
                _positioner.enabled = true;

            // 등장 연출이 붙잡아 둔 동안에는 제자리에서 플레이어 쪽으로 돌아선다 (평소에는 걸어가거나 공격을 시작할 때 돌아선다)
            IsTurningInPlace = State == EnemyState.Chase && (_held || Time.time < _holdUntil) && IsStandingStill() && FaceTarget();

            if (State == EnemyState.Chase && !_held && _attack.CanAttack && Time.time >= _attackBlockedUntil && _positioner.IsInAttackRange)
                SetState(EnemyState.Attack);
        }

        private bool IsStandingStill()
        {
            return _agent == null || _agent.velocity.sqrMagnitude < 0.04f;
        }

        // 플레이어 쪽으로 한 프레임만큼 돈다. 아직 덜 돌았으면 true.
        // 연출이 붙잡은 동안에는 플레이어가 바라보는 방향 기준 왼쪽에 있으면 반시계, 오른쪽에 있으면 시계 방향으로만 다 돌 때까지 돈다 (그 밖에는 가까운 쪽으로)
        private bool FaceTarget()
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
                return false;

            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude < 0.0001f)
                return false;

            float current = transform.eulerAngles.y;
            float delta = Mathf.DeltaAngle(current, Quaternion.LookRotation(toTarget, Vector3.up).eulerAngles.y);

            if (Mathf.Abs(delta) < 0.5f)
            {
                transform.Rotate(0f, delta, 0f, Space.World);
                _turnDirection = 0;
                return false;
            }

            if (_held)
            {
                if (_turnDirection == 0)
                {
                    float side = Vector3.Cross(target.forward, transform.position - target.position).y;
                    _turnDirection = side >= 0f ? 1 : -1;
                }

                if (_turnDirection > 0 && delta < 0f)
                    delta += 360f;
                else if (_turnDirection < 0 && delta > 0f)
                    delta -= 360f;
            }

            float turnSpeed = _agent != null ? _agent.angularSpeed : 360f;
            float step = turnSpeed * Time.deltaTime;
            transform.Rotate(0f, Mathf.Clamp(delta, -step, step), 0f, Space.World);
            return true;
        }

        private void OnDetected()
        {
            if (State == EnemyState.Idle)
                SetState(EnemyState.Alert);
        }

        private void OnAttackFinished()
        {
            if (State == EnemyState.Attack)
                SetState(EnemyState.Chase);
        }

        private void OnDied(EnemyHealth health)
        {
            StopAlertRoutine();
            StopStaggerRoutine();
            StopGroggyRoutine();
            SetState(EnemyState.Dead);
        }

        private void StopStaggerRoutine()
        {
            if (_staggerRoutine == null)
                return;

            StopCoroutine(_staggerRoutine);
            _staggerRoutine = null;
        }

        private void StopGroggyRoutine()
        {
            if (_groggyRoutine == null)
                return;

            StopCoroutine(_groggyRoutine);
            _groggyRoutine = null;
        }

        private IEnumerator GroggyRoutine(float duration, float attackDelay)
        {
            yield return new WaitForSeconds(duration);
            _groggyRoutine = null;
            EndGroggyGauge();
            _attackBlockedUntil = Time.time + attackDelay;
            SetState(EnemyState.Chase);
        }

        private IEnumerator StaggerRoutine(float duration, float attackDelay)
        {
            yield return new WaitForSeconds(duration);
            _staggerRoutine = null;
            _attackBlockedUntil = Time.time + attackDelay;
            SetState(EnemyState.Chase);
        }

        private void StopAlertRoutine()
        {
            if (_alertRoutine == null)
                return;

            StopCoroutine(_alertRoutine);
            _alertRoutine = null;
        }

        private void SetState(EnemyState state)
        {
            State = state;
            _hasState = true;

            _detector.enabled = state == EnemyState.Idle;
            _positioner.enabled = state == EnemyState.Chase && !_held && Time.time >= _holdUntil;
            _attack.enabled = state == EnemyState.Attack;

            if (state == EnemyState.Alert)
                _alertRoutine = StartCoroutine(AlertRoutine());

            OnStateChanged?.Invoke(state);
        }

        private IEnumerator AlertRoutine()
        {
            yield return new WaitForSeconds(_alertDuration);
            _alertRoutine = null;
            SetState(EnemyState.Chase);
        }
    }
}
