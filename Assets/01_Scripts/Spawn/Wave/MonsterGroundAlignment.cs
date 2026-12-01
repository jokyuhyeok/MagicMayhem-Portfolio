using UnityEngine;
using UnityEngine.AI;

namespace Spawn.Wave
{
    // NavMesh의 복셀 높이 오차만 보정한다. XZ 이동/경로는 에이전트가 계속 담당한다.
    public class MonsterGroundAlignment : MonoBehaviour
    {
        private NavMeshAgent _agent;
        private float _originalOffset;
        private float _nextCheck;

        public void Configure(NavMeshAgent agent, float originalOffset, bool align)
        {
            _agent = agent;
            _originalOffset = originalOffset;
            _agent.baseOffset = originalOffset;
            enabled = align;
            if (align) Align();
        }

        public static bool TryGetGround(Vector3 navPosition, out Vector3 ground)
        {
            ground = navPosition;
            float nearest = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(navPosition + Vector3.up, Vector3.down, 2f,
                ~0, QueryTriggerInteraction.Ignore))
            {
                var collider = hit.collider;
                if (hit.normal.y < 0.5f || collider.attachedRigidbody != null ||
                    collider is CharacterController || collider.GetComponentInParent<WaveMonster>() != null)
                    continue;
                if (hit.distance >= nearest) continue;
                nearest = hit.distance;
                ground = hit.point;
            }
            return nearest < float.MaxValue;
        }

        private void LateUpdate()
        {
            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.1f;
            Align();
        }

        private void Align()
        {
            if (_agent == null || !_agent.isActiveAndEnabled || !_agent.isOnNavMesh) return;
            var filter = new NavMeshQueryFilter { agentTypeID = _agent.agentTypeID, areaMask = _agent.areaMask };
            if (NavMesh.SamplePosition(transform.position, out var nav, 1.5f, filter) &&
                TryGetGround(nav.position, out var ground))
                _agent.baseOffset = _originalOffset + ground.y - nav.position.y;
        }

        private void OnDisable()
        {
            if (_agent != null) _agent.baseOffset = _originalOffset;
            _nextCheck = 0f;
        }
    }
}
