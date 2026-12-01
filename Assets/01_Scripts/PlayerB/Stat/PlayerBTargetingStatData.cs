using UnityEngine;

// B 적 고정(휠 클릭) 수치. 코드에서는 PlayerBStat.Targeting으로 읽는다
// 고르기·해제 수치는 A(PlayerATargetingStatData)와 같은 값으로 맞춘다 (교체 때 고정을 넘겨주므로)
// 파일 위치: Assets/Resources/Stat/PlayerB/PlayerBTargetingStatData.asset
[CreateAssetMenu(fileName = "PlayerBTargetingStatData", menuName = "PlayerB/Stat/Targeting")]
public class PlayerBTargetingStatData : ScriptableObject
{
    [Label("고정 획득 거리", "휠 클릭 때 이 거리(m) 안에 있는 적만 고정할 수 있다 (A와 같은 값)")]
    public float AcquireRange = 15f;

    [Label("고정 해제 거리", "고정 중 이 거리(m)보다 멀어지면 풀린다. 획득 거리보다 크게 둬야 잡았다 풀렸다 하지 않는다 (A와 같은 값)")]
    public float ReleaseRange = 20f;

    [Label("고정 시야 여백", "화면 가장자리에서 이만큼(0~0.5) 안쪽에 있어야 고정 후보가 된다 (A와 같은 값)")]
    public float ViewMargin = 0.05f;

    [Label("근처 고정 거리", "휠 클릭 때 시야 안에 적이 없으면, 이 거리(m) 안에서 가장 가까운 적을 화면 밖이라도 고정한다. 0이면 끈다 (A와 같은 값)")]
    public float NearbyRange = 10f;

    [Label("고정 카메라 따라가기 속도", "고정 중 카메라가 적 쪽으로 도는 빠르기. 클수록 빨리 돈다 (3이면 약 0.3초에 2/3)")]
    public float CameraFollowSpeed = 3f;

    [Label("고정 카메라 마우스 우선 시간", "마우스를 움직인 뒤 이 시간(초) 동안은 카메라가 적을 따라가지 않는다")]
    public float CameraResumeDelay = 0.5f;

    // 인스펙터에서 잘못된 값을 넣어도 바로잡는다
    private void OnValidate()
    {
        AcquireRange = Mathf.Max(0f, AcquireRange);
        ReleaseRange = Mathf.Max(AcquireRange, ReleaseRange);
        ViewMargin = Mathf.Clamp(ViewMargin, 0f, 0.5f);
        NearbyRange = Mathf.Clamp(NearbyRange, 0f, AcquireRange);
        CameraFollowSpeed = Mathf.Max(0f, CameraFollowSpeed);
        CameraResumeDelay = Mathf.Max(0f, CameraResumeDelay);
    }
}
