using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    /// <summary>
    /// 원거리 적의 위치 잡기. 공격 거리 밖이면 접근하고, 대상이 후퇴 범위 안이면 한 번 후퇴한 뒤 공격 가능 신호를 낸다.
    /// 공격이 끝나 추적 상태로 돌아오면 다시 켜지면서 같은 순서를 새로 시작한다.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent), typeof(EnemyPlayerDetector))]
    public class EnemyKiting : MonoBehaviour, IEnemyPositioner
    {
        private const float ArriveTolerance = 0.1f;

        [Header("Range")]
        [SerializeField, Min(0f)] private float _attackRange = 8f;
        [SerializeField, Min(0f)] private float _attackRangeTolerance = 0.5f;
        [SerializeField, Min(0f)] private float _retreatRange = 3f;
        [SerializeField, Min(0.1f), ValidateInput(nameof(IsRetreatDistanceValid), "후퇴 거리는 (공격 범위 - 후퇴 범위)보다 작아야 한다")]
        private float _retreatDistance = 3f;

        [Header("Settings")]
        [SerializeField, Min(0.02f)] private float _repathInterval = 0.2f;
        [SerializeField, Min(0.1f)] private float _retreatSampleRadius = 2f;

        private NavMeshAgent _agent;
        private EnemyPlayerDetector _detector;
        private float _nextRepathTime;
        private bool _isRetreating;
        private bool _hasRetreated;

        public bool IsInAttackRange
        {
            get
            {
                Transform target = _detector.CurrentTarget;

                if (target == null || _isRetreating)
                    return false;

                if (_hasRetreated)
                    return true;

                float distance = GetFlatDistance(target);
                float range = _attackRange + _attackRangeTolerance;
                return distance >= _retreatRange && distance <= range;
            }
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _detector = GetComponent<EnemyPlayerDetector>();
            enabled = false;
        }

        private void OnEnable()
        {
            _nextRepathTime = 0f;
            _isRetreating = false;
            _hasRetreated = false;
            _agent.stoppingDistance = _attackRange;
        }

        private void OnDisable()
        {
            _isRetreating = false;

            if (_agent == null)
                return;

            _agent.updateRotation = true;

            if (_agent.isOnNavMesh)
                _agent.ResetPath();
        }

        private void Update()
        {
            Transform target = _detector.CurrentTarget;

            if (target == null)
            {
                if (_agent.isOnNavMesh)
                    _agent.ResetPath();

                return;
            }

            if (_isRetreating)
            {
                UpdateRetreat(target);
                return;
            }

            if (_hasRetreated)
                return;

            if (GetFlatDistance(target) < _retreatRange)
            {
                StartRetreat(target);
                return;
            }

            Approach(target);
        }

        private void Approach(Transform target)
        {
            if (Time.time < _nextRepathTime)
                return;

            _nextRepathTime = Time.time + _repathInterval;
            _agent.SetDestination(target.position);
        }

        private void StartRetreat(Transform target)
        {
            Vector3 away = transform.position - target.position;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -transform.forward;

            Vector3 candidate = transform.position + away * _retreatDistance;

            // 후퇴 지점을 구하지 못하면 후퇴를 마친 것으로 보고 바로 공격 가능 신호를 낸다
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, _retreatSampleRadius, _agent.areaMask))
            {
                _hasRetreated = true;
                return;
            }

            _isRetreating = true;
            _agent.stoppingDistance = 0f;
            _agent.updateRotation = false;
            _agent.SetDestination(hit.position);
        }

        private void UpdateRetreat(Transform target)
        {
            FaceTarget(target);

            if (_agent.pathPending)
                return;

            if (_agent.hasPath && _agent.remainingDistance > _agent.stoppingDistance + ArriveTolerance)
                return;

            _isRetreating = false;
            _hasRetreated = true;
            _agent.updateRotation = true;
            _agent.stoppingDistance = _attackRange;
            _agent.ResetPath();
        }

        private void FaceTarget(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;

            if (toTarget.sqrMagnitude < 0.0001f)
                return;

            Quaternion look = Quaternion.LookRotation(toTarget, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, _agent.angularSpeed * Time.deltaTime);
        }

        private float GetFlatDistance(Transform target)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            return toTarget.magnitude;
        }

        private bool IsRetreatDistanceValid(float value)
        {
            return value < _attackRange - _retreatRange;
        }
    }
}
