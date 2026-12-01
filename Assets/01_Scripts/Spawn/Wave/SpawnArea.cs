using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Spawn.Wave
{
    // 웨이브 몬스터를 놓을 위치를 정하는 영역. 원형, 고정 위치 등 배치 규칙만 자식이 정함
    public abstract class SpawnArea : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField][Min(0f)] private float _snapDistance = 3f; // 이 거리 안에서 NavMesh 위 지점을 찾음

        // 한 웨이브에서 이 영역에 놓을 수 있는 최대 마릿수
        public virtual int MaxCount => int.MaxValue;

        // count마리의 위치와 방향을 poses에 채움. occupied는 이번 웨이브에서 이미 정한 위치라 겹치지 않게 피하고, 새로 정한 위치를 추가함
        public abstract void GetPoses(int count, List<Vector3> occupied, List<Pose> poses);

        // NavMesh가 있으면 그 위로 맞추고, 아직 굽지 않은 씬에서는 원래 위치를 그대로 씀
        protected Vector3 SnapToNavMesh(Vector3 position)
        {
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, _snapDistance, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return position;
        }

        // 몬스터가 바라볼 방향을 Scene 뷰에 화살표로 표시함
        protected void DrawFacing(Color color)
        {
            Gizmos.color = color;
            Vector3 tip = transform.position + transform.forward * 1.5f;
            Gizmos.DrawLine(transform.position, tip);
            Gizmos.DrawLine(tip, tip - transform.forward * 0.4f + transform.right * 0.25f);
            Gizmos.DrawLine(tip, tip - transform.forward * 0.4f - transform.right * 0.25f);
        }
    }
}
