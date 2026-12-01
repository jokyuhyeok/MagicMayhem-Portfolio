using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    [RequireComponent(typeof(NavMeshAgent), typeof(EnemyPlayerDetector))]
    public class EnemyChase : MonoBehaviour, IEnemyPositioner
    {
        private const float BlockCheckInterval = 0.1f;

        private static readonly System.Collections.Generic.HashSet<string> s_reportedRadiusMismatch = new System.Collections.Generic.HashSet<string>();

        [Header("Settings")]
        [SerializeField, Min(0f)] private float _attackRange = 2f;
        [SerializeField, Min(0.02f)] private float _repathInterval = 0.2f;

        [SerializeField, Min(0f)] private float _attackRangeTolerance = 0.5f;

        // 켜면 정지 거리(_attackRange)보다 먼 거리에서 공격을 시작할 수 있다 (근거리와 원거리를 섞어 쓰는 엘리트)
        [SerializeField] private bool _separateAttackStartRange;
        [SerializeField, Min(0f), ShowIf(nameof(_separateAttackStartRange))] private float _attackStartRange = 8f;

        [Header("Slot")]
        [SerializeField, Min(0.1f)] private float _slotSampleRadius = 1.5f;
        [SerializeField, Min(0f)] private float _slotStoppingDistance = 0.1f;

        // 공격·경직으로 제자리에 서 있는 동안 쓰는 회피 우선순위. 숫자가 낮을수록 우선이라 다른 적이 비켜 간다
        [SerializeField, Range(0, 99)] private int _standingAvoidancePriority = 30;

        private NavMeshAgent _agent;
        private EnemyPlayerDetector _detector;
        private EnemyStateMachine _stateMachine;
        private EnemySlotAllocator _allocator;
        private Transform _slotTarget;
        private int _slotIndex = -1;
        private float _nextRepathTime;
        private int _baseAvoidancePriority;
        private float _nextBlockCheckTime;
        private bool _isPathBlocked;

        // 다가가서 멈춘 것으로 보는 거리 (정지 거리 + 허용 오차)
        public float ArrivalRange => _attackRange + _attackRangeTolerance;

        // 공격을 시작할 수 있는 거리 (허용 오차 포함)
        public float AttackStartRange => (_separateAttackStartRange ? _attackStartRange : _attackRange) + _attackRangeTolerance;

        // 배정받은 슬롯 번호. 없으면 -1 (계측용)
        public int SlotIndex => _slotIndex;

        // 안쪽 슬롯을 받지 못해 바깥에서 기다리는 중인지 (계측용). 슬롯 할당기가 없으면 항상 거짓이다
        public bool IsWaiting => UsesSlot && !_allocator.IsInner(_slotIndex);

        // 슬롯에 참여하는 적인지. 공격 시작 거리가 따로 있는 적(엘리트)과 할당기가 없는 적은 참여하지 않고 대상 위치로 직접 접근한다
        private bool UsesSlot => _allocator != null && !_separateAttackStartRange;

        public bool IsInAttackRange
        {
            get
            {
                Transform target = _detector.CurrentTarget;

                if (target == null)
                    return false;

                Vector3 toTarget = target.position - transform.position;
                toTarget.y = 0f;

                float range = AttackStartRange;

                if (toTarget.sqrMagnitude > range * range)
                    return false;

                return IsSlotAllowed() && !IsPathBlocked(target);
            }
        }

        // 슬롯에 참여하는 적은 안쪽 슬롯 보유자만 공격한다. 참여하지 않는 적은 슬롯 조건을 건너뛴다
        private bool IsSlotAllowed()
        {
            return !UsesSlot || _allocator.IsInner(_slotIndex);
        }

        // 적에서 대상 쪽으로 NavMesh 위에서 가로막는 가장자리가 있는지. 대상 위치를 NavMesh에 맞추지 못하면 막히지 않은 것으로 본다.
        // 상태 머신이 매 프레임 읽으므로 결과를 짧은 시간 재사용한다
        private bool IsPathBlocked(Transform target)
        {
            if (Time.time < _nextBlockCheckTime)
                return _isPathBlocked;

            _nextBlockCheckTime = Time.time + BlockCheckInterval;
            _isPathBlocked = _agent.isOnNavMesh
                && NavMesh.SamplePosition(target.position, out NavMeshHit end, _slotSampleRadius, _agent.areaMask)
                && NavMesh.Raycast(transform.position, end.position, out _, _agent.areaMask);

            return _isPathBlocked;
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _detector = GetComponent<EnemyPlayerDetector>();
            _agent.stoppingDistance = _attackRange;
            _baseAvoidancePriority = _agent.avoidancePriority;

            // 공격·경직 중에는 이 컴포넌트가 꺼지므로, 슬롯은 켜짐 여부가 아니라 상태 변화로 반납한다
            if (TryGetComponent(out _stateMachine))
                _stateMachine.OnStateChanged += OnStateChanged;

            enabled = false;
        }

        private void OnEnable()
        {
            _nextRepathTime = 0f;
        }

        private void OnDisable()
        {
            // 오브젝트째 꺼질 때(풀 반납 등)만 슬롯을 반납한다. 공격·경직으로 꺼질 때는 슬롯을 유지한다
            if (!gameObject.activeInHierarchy)
            {
                ReleaseSlot();
                RestoreAvoidancePriority();
            }

            if (_agent != null && _agent.isOnNavMesh)
                _agent.ResetPath();
        }

        private void OnDestroy()
        {
            if (_stateMachine != null)
                _stateMachine.OnStateChanged -= OnStateChanged;

            ReleaseSlot();
        }

        // 대기(발견 전)로 돌아가거나 죽으면 전투에서 빠진 것이므로 슬롯을 반납한다
        private void OnStateChanged(EnemyState state)
        {
            if (state is EnemyState.Idle or EnemyState.Dead or EnemyState.Returning)
                ReleaseSlot();

            // 공격·경직·그로기 중에는 제자리에 서 있으므로 우선순위를 높여 다른 적이 비켜 가게 하고, 그 밖의 상태에서는 원래 값으로 되돌린다
            if (state is EnemyState.Attack or EnemyState.Staggered or EnemyState.Groggy)
                _agent.avoidancePriority = _standingAvoidancePriority;
            else
                RestoreAvoidancePriority();
        }

        private void RestoreAvoidancePriority()
        {
            if (_agent != null)
                _agent.avoidancePriority = _baseAvoidancePriority;
        }

        // 스포너가 적을 풀에서 꺼낼 때마다 부른다. 없으면(씬에 직접 둔 적) 대상 위치로 직접 접근한다.
        // 슬롯 반경이 이 적의 공격 시작 거리보다 크면 슬롯에 도착해도 공격하지 못하므로 적 종류(프리팹)당 한 번 오류를 남긴다
        public void Initialize(EnemySlotAllocator allocator)
        {
            ReleaseSlot();
            _allocator = allocator;

            if (UsesSlot && _allocator.Radius > AttackStartRange && s_reportedRadiusMismatch.Add(GetPrefabName()))
            {
                Debug.LogError($"[Enemy] 슬롯 반경({_allocator.Radius})이 {GetPrefabName()}의 공격 시작 거리({AttackStartRange})보다 커서 슬롯에 도착해도 공격하지 못합니다.", this);
            }
        }

        private string GetPrefabName()
        {
            return name.Replace("(Clone)", string.Empty).Trim();
        }

        // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 비운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetReported() => s_reportedRadiusMismatch.Clear();

        private void Update()
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
            {
                ReleaseSlot();

                if (_agent.isOnNavMesh)
                    _agent.ResetPath();

                return;
            }

            if (Time.time < _nextRepathTime)
                return;

            _nextRepathTime = Time.time + _repathInterval;
            _agent.SetDestination(ResolveDestination(target));
        }

        // 배정받은 슬롯 위치를 목적지로 쓴다. 안쪽 슬롯이 없으면 바깥 슬롯이나 바깥 링 반경에서 기다린다.
        // 슬롯에 참여하지 않는 적(할당기가 없거나 공격 시작 거리가 따로 있는 적)은 대상 위치로 정지 거리까지 접근한다
        private Vector3 ResolveDestination(Transform target)
        {
            if (!UsesSlot)
                return ApproachTarget(target);

            // 대상이 바뀌었으면 이전 대상의 슬롯을 반납하고 새로 받는다
            if (_slotTarget != target)
                ReleaseSlot();

            if (_slotIndex < 0)
            {
                _slotIndex = _allocator.Acquire(target, this);
                _slotTarget = _slotIndex >= 0 ? target : null;
            }
            else if (!_allocator.IsInner(_slotIndex))
            {
                TryPromote(target);
            }

            // 두 링이 모두 가득 찼으면 슬롯 없이 바깥 링 반경에서 기다린다. 다음 재경로에 다시 슬롯을 요청한다
            if (_slotIndex < 0)
                return WaitAtOuterRing(target);

            Vector3 slot = _allocator.GetSlotPosition(target, _slotIndex);

            if (!NavMesh.SamplePosition(slot, out NavMeshHit hit, _slotSampleRadius, _agent.areaMask))
                return ApproachTarget(target);

            // 슬롯 자체가 목적지라 그 앞에서 멈추지 않는다
            _agent.stoppingDistance = _slotStoppingDistance;
            return hit.position;
        }

        // 바깥 슬롯 보유자가 안쪽 슬롯이 비었는지 다시 요청한다. 받으면 바깥 슬롯은 반납한다
        private void TryPromote(Transform target)
        {
            int inner = _allocator.Acquire(target, this, true);

            if (inner < 0)
                return;

            _allocator.Release(_slotTarget, _slotIndex, this);
            _slotIndex = inner;
        }

        // 대상에서 자기 쪽 방향으로 바깥 링 반경만큼 떨어진 지점
        private Vector3 WaitAtOuterRing(Transform target)
        {
            Vector3 away = transform.position - target.position;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;

            Vector3 point = target.position + away * _allocator.WaitRadius;

            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, _slotSampleRadius, _agent.areaMask))
                return ApproachTarget(target);

            _agent.stoppingDistance = _slotStoppingDistance;
            return hit.position;
        }

        private Vector3 ApproachTarget(Transform target)
        {
            _agent.stoppingDistance = _attackRange;
            return target.position;
        }

        private void ReleaseSlot()
        {
            if (_allocator != null && _slotIndex >= 0 && _slotTarget != null)
                _allocator.Release(_slotTarget, _slotIndex, this);

            _slotIndex = -1;
            _slotTarget = null;
        }
    }
}
