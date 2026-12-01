using Enemy;
using UnityEngine;
using UnityEngine.AI;

namespace Spawn.Ambient
{
    [DefaultExecutionOrder(-50)]
    public class AmbientEnemyLeash : MonoBehaviour
    {
        private Transform _center;
        private Vector3 _home;
        private Quaternion _rotation;
        private float _radius;
        private float _stoppingDistance;
        private float _returnStarted;
        private EnemyStateMachine _brain;
        private EnemyPlayerDetector _detector;
        private EnemyHealth _health;
        private NavMeshAgent _agent;

        public void Bind(Transform center, Vector3 home, Quaternion rotation, float radius)
        {
            _brain = GetComponent<EnemyStateMachine>();
            _detector = GetComponent<EnemyPlayerDetector>();
            _health = GetComponent<EnemyHealth>();
            _agent = GetComponent<NavMeshAgent>();
            _center = center;
            _home = home;
            _rotation = rotation;
            _radius = radius;
            _stoppingDistance = _agent.stoppingDistance;
            enabled = true;
        }

        public void Unbind()
        {
            if (_agent != null) _agent.stoppingDistance = _stoppingDistance;
            _center = null;
            enabled = false;
        }

        private static float Distance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        private void Update()
        {
            if (_center == null || _health.IsDead || !_agent.enabled || !_agent.isOnNavMesh) return;
            Transform target = _detector.CurrentTarget;
            bool outside = target == null || Distance(target.position, _center.position) > _radius ||
                Distance(transform.position, _center.position) > _radius - 1f;
            if (_brain.State != EnemyState.Returning)
            {
                if (!outside) return;
                _brain.BeginReturn();
                _returnStarted = Time.time;
            }

            _agent.isStopped = false;
            _agent.stoppingDistance = 0.25f;
            _agent.SetDestination(_home);
            if (Distance(transform.position, _home) <= 0.6f)
            {
                _agent.ResetPath();
                transform.rotation = _rotation;
                _agent.stoppingDistance = _stoppingDistance;
                // 범위 밖 플레이어에게 바로 재반응하지 않도록 복귀 상태를 유지한다.
                if (!outside) _brain.FinishReturn();
            }
            else if (Time.time - _returnStarted > 10f &&
                (target == null || Distance(target.position, transform.position) > 30f))
            {
                _agent.Warp(_home);
            }
        }

        private void OnDisable()
        {
            if (_agent != null) _agent.stoppingDistance = _stoppingDistance;
            _center = null;
        }
    }
}
