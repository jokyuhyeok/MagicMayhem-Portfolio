using UnityEngine;

// 조각의 정한 시점에 낼 소리 (AudioManager 사용자 정의 탭의 이름)
// Count만큼 같은 소리를 한 번에 겹쳐 낸다 (강화 E: 분신과 같이 날리는 검기는 3겹)
[System.Serializable]
public class PlayerBSoundCue
{
    [Tooltip("조각 진행도(클립 0~1). 이 지점을 지나면 한 번 낸다")]
    [Range(0f, 1f)] public float At;

    [Tooltip("AudioManager 사용자 정의 탭의 이름")]
    public string Sound;

    [Tooltip("한 번에 겹쳐 낼 수. 겹치려면 그 소리의 최소 재생 간격(Cooldown)이 0이어야 한다")]
    [Min(1)] public int Count = 1;
}
