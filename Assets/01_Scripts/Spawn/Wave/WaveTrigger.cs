using UnityEngine;

namespace Spawn.Wave
{
    // 플레이어가 범위에 들어오면 연결된 WavePoint를 시작시키고, 진입으로 시작하는 지역(일반전투 등)에 붙임
    [RequireComponent(typeof(Collider))]
    public class WaveTrigger : MonoBehaviour
    {
        [SerializeField] private WavePoint _wavePoint;
        [SerializeField] private LayerMask _playerLayer;

        // 영역 안에 있는 동안 계속 시도함. 다른 웨이브가 진행 중이라 막혔던 경우에도 그 웨이브가 끝나면 시작됨 (이미 시작했거나 클리어했으면 ActivateWave가 무시)
        private void OnTriggerStay(Collider other)
        {
            if ((_playerLayer.value & (1 << other.gameObject.layer)) == 0)
            {
                return;
            }
            _wavePoint.ActivateWave();
        }
    }
}