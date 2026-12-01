using UnityEngine;

namespace Spawn.Wave
{
    // 웨이브 전투 영역의 중심 표시. WavePoint의 자식으로 두고 전투 영역 한가운데(캐릭터 키 높이)에 놓는다.
    // 플레이어가 이 점에서 WaveLeaveWatcher의 반경 이상 벗어나면 이탈로 본다. 거리는 높이를 빼고 잰다.
    public class WaveLocation : MonoBehaviour
    {
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(transform.position, 0.3f);
        }

        // 선택했을 때만 이탈 반경을 보여 줌 (반경은 WaveLeaveWatcher 한 곳에서 관리)
        private void OnDrawGizmosSelected()
        {
            WaveLeaveWatcher watcher = FindFirstObjectByType<WaveLeaveWatcher>();
            if (watcher == null)
            {
                return;
            }

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, watcher.LeaveRadius);
        }
    }
}
