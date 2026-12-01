using UnityEngine;

namespace Enemy
{
    // 적 속성 게이지의 감소 수치. 모든 적이 같은 에셋 하나를 참조한다.
    // 준비 상태는 시간으로 풀리지 않으므로 지속시간은 없고, 최대치 100은 판정 기준이라 여기에 두지 않는다.
    [CreateAssetMenu(fileName = "ElementGaugeData", menuName = "Enemy/Element Gauge Data")]
    public class ElementGaugeData : ScriptableObject
    {
        // 마지막 축적 이후 감소가 시작되기까지의 대기 시간 (초, 게임 시간)
        [SerializeField, Min(0f)] private float _decayDelay = 2f;
        // 감소 시작 후 초당 줄어드는 양
        [SerializeField, Min(0f)] private float _decayPerSecond = 10f;
        // 플레이어가 속성 축적량을 채우지 않고 Element만 보낸 명중에 임시로 쓰는 명중당 축적량.
        // 플레이어가 ElementAmount를 채워 보내면 쓰이지 않는다
        [SerializeField, Min(0f)] private float _fallbackHitAmount = 10f;

        public float DecayDelay => _decayDelay;
        public float DecayPerSecond => _decayPerSecond;
        public float FallbackHitAmount => _fallbackHitAmount;
    }
}
