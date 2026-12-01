using System.Collections.Generic;
using UnityEngine;

namespace Spawn.Wave
{
    // 원 안에서 랜덤 위치를 뽑되, 이미 정한 위치와 최소 간격 이상 떨어지게 놓음 (근거리, 원거리)
    public class CircleSpawnArea : SpawnArea
    {
        [SerializeField][Min(0.1f)] private float _radius = 3f;
        [SerializeField][Min(0f)] private float _minSpacing = 1.5f;
        [SerializeField][Min(1)] private int _maxTries = 30;

        [Header("Facing")]
        [Tooltip("비워 두면 모두 영역 방향(파란 화살표)을 본다. 넣으면 마리마다 이 지점(예: 기믹 입구)을 향한다")]
        [SerializeField] private Transform _faceTarget;
        [Tooltip("마리마다 바라보는 방향을 좌우로 무작위로 흔드는 최대 각도(도). 모두 같은 각도로 서 있지 않게 한다")]
        [SerializeField][Range(0f, 90f)] private float _facingJitter;

        public override void GetPoses(int count, List<Vector3> occupied, List<Pose> poses)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 position = PickPosition(occupied);
                occupied.Add(position);
                poses.Add(new Pose(position, PickRotation(position)));
            }
        }

        // 바라볼 지점이 있으면 그쪽(수평)을, 없으면 영역 방향을 기준으로 삼고 좌우로 흔듦
        private Quaternion PickRotation(Vector3 position)
        {
            Quaternion facing = transform.rotation;
            if (_faceTarget != null)
            {
                Vector3 toTarget = _faceTarget.position - position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.0001f)
                {
                    facing = Quaternion.LookRotation(toTarget);
                }
            }

            return Quaternion.Euler(0f, Random.Range(-_facingJitter, _facingJitter), 0f) * facing;
        }

        // 간격을 지키는 자리를 못 찾으면 마지막 후보를 써서 마릿수는 항상 지킴
        private Vector3 PickPosition(List<Vector3> occupied)
        {
            Vector3 candidate = transform.position;
            for (int i = 0; i < _maxTries; i++)
            {
                Vector2 offset = Random.insideUnitCircle * _radius;
                candidate = SnapToNavMesh(transform.position + transform.right * offset.x + transform.forward * offset.y);
                if (IsFarEnough(candidate, occupied))
                {
                    return candidate;
                }
            }

            Debug.LogWarning($"[Wave] {name}: 간격을 지킬 자리를 찾지 못해 겹쳐서 소환함. 반지름을 키우거나 간격을 줄일 것", this);
            return candidate;
        }

        // 높이 차이는 무시하고 바닥 평면 거리로만 간격을 잼
        private bool IsFarEnough(Vector3 candidate, List<Vector3> occupied)
        {
            float minSqr = _minSpacing * _minSpacing;
            foreach (Vector3 other in occupied)
            {
                Vector3 delta = candidate - other;
                delta.y = 0f;
                if (delta.sqrMagnitude < minSqr)
                {
                    return false;
                }
            }

            return true;
        }

        private void OnDrawGizmos()
        {
            const int Segments = 40;
            Gizmos.color = new Color(1f, 0.6f, 0.2f);
            Vector3 previous = transform.position + transform.right * _radius;
            for (int i = 1; i <= Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                Vector3 point = transform.position + (transform.right * Mathf.Cos(angle) + transform.forward * Mathf.Sin(angle)) * _radius;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }

            if (_faceTarget != null)
            {
                Gizmos.DrawLine(transform.position, _faceTarget.position);
                return;
            }

            DrawFacing(Gizmos.color);
        }
    }
}
