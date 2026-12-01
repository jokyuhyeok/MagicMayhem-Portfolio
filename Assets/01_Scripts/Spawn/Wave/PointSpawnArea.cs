using System.Collections.Generic;
using UnityEngine;

namespace Spawn.Wave
{
    // 엘리트, 보스처럼 정해진 자리에 1마리만 놓음
    public class PointSpawnArea : SpawnArea
    {
        public override int MaxCount => 1;

        public override void GetPoses(int count, List<Vector3> occupied, List<Pose> poses)
        {
            Vector3 position = SnapToNavMesh(transform.position);
            for (int i = 0; i < count; i++)
            {
                occupied.Add(position);
                poses.Add(new Pose(position, transform.rotation));
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.25f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, 0.5f);
            DrawFacing(Gizmos.color);
        }
    }
}
