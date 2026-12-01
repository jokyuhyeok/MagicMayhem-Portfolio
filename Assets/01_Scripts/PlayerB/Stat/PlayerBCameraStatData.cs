using UnityEngine;

// B 시점·카메라 추적 수치. 코드에서는 PlayerBStat.Camera로 읽는다
// 파일 위치: Assets/Resources/Stat/PlayerB/PlayerBCameraStatData.asset
[CreateAssetMenu(fileName = "PlayerBCameraStatData", menuName = "PlayerB/Stat/Camera")]
public class PlayerBCameraStatData : ScriptableObject
{
    [Header("시점")]
    [Label("최소 피치 각도", "위로 올려다볼 수 있는 한계(음수)")]
    public float MinPitch = -35f;

    [Label("최대 피치 각도", "아래로 내려다볼 수 있는 한계")]
    public float MaxPitch = 70f;

    [Header("추적")]
    [Label("수평 추적 지연", "캐릭터가 수평으로 움직일 때 카메라가 따라잡는 시간. 클수록 느긋하게 따라온다. 0이면 딱 붙는다")]
    public float FollowHorizontalTime = 0.12f;

    [Label("수직 추적 지연", "점프, 낙하 때 카메라가 위아래로 따라잡는 시간. 수평보다 크게 두면 점프할 때 덜 출렁인다")]
    public float FollowVerticalTime = 0.25f;

    [Label("최대 뒤처짐 거리", "카메라가 캐릭터에서 이 거리 이상 뒤처지지 않게 한다. 0이면 제한 없음")]
    public float MaxLag = 1.5f;

    // A 카메라와 같은 흐름 (PlayerACameraStatData와 같은 항목)
    [Header("흐름 (룩어헤드 / 거리)")]
    [Label("룩어헤드 최대 거리(m)", "이동 방향 쪽으로 카메라 중심이 최대 이만큼 앞서 간다. 가는 방향이 더 보인다. 0이면 끈다")]
    public float LookAheadDistance = 2f;

    [Label("룩어헤드 기준 속도(m/s)", "이 속도 이상이면 룩어헤드가 최대가 된다. 작을수록 느린 걸음에도 크게 앞서 간다")]
    public float LookAheadSpeed = 8f;

    [Label("룩어헤드 전환 시간(초)", "룩어헤드가 생기고 사라지는 데 걸리는 시간. 클수록 방향을 바꿔도 느긋하게 넘어간다")]
    public float LookAheadSmoothTime = 0.45f;

    [Label("속도 거리 추가(m)", "빠르게 움직일 때 카메라가 뒤로 벌어지는 최대 거리 (돌진 때 시야가 넓어진다). 0이면 끈다")]
    public float DistanceExtra = 1f;

    [Label("거리 전환 시간(초)", "카메라 거리가 벌어지고 돌아오는 데 걸리는 시간")]
    public float DistanceSmoothTime = 0.6f;

    // 인스펙터에서 음수를 넣어도 바로잡는다
    private void OnValidate()
    {
        FollowHorizontalTime = Mathf.Max(0f, FollowHorizontalTime);
        FollowVerticalTime = Mathf.Max(0f, FollowVerticalTime);
        MaxLag = Mathf.Max(0f, MaxLag);
        LookAheadDistance = Mathf.Max(0f, LookAheadDistance);
        LookAheadSpeed = Mathf.Max(0.1f, LookAheadSpeed);
        LookAheadSmoothTime = Mathf.Max(0f, LookAheadSmoothTime);
        DistanceExtra = Mathf.Max(0f, DistanceExtra);
        DistanceSmoothTime = Mathf.Max(0f, DistanceSmoothTime);
    }
}
