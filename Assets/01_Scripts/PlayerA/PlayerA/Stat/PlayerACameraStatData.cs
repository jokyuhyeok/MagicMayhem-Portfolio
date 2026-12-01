using System;
using UnityEngine;

// PlayerA의 카메라 추적 수치. 코드에서는 PlayerAStat.Camera로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerACameraStatData.asset 에서 고친다.
[CreateAssetMenu(fileName = "PlayerACameraStatData", menuName = "PlayerA/Stat/Camera")]
public class PlayerACameraStatData : ScriptableObject
{
    // ───────── 카메라 ─────────
    [Header("카메라")]
    [Label("수평 추적 지연(초)", "캐릭터가 수평으로 움직일 때 카메라가 따라잡는 데 걸리는 시간. 클수록 느긋하게 따라온다. 0이면 딱 붙는다")]
    public float FollowHorizontalTime = 0.12f;

    [Label("수직 추적 지연(초)", "점프, 낙하 때 카메라가 위아래로 따라잡는 시간. 수평보다 크게 두면 점프할 때 카메라가 덜 출렁인다")]
    public float FollowVerticalTime = 0.25f;

    [Label("최대 뒤처짐 거리(m)", "카메라가 캐릭터에서 이 거리 이상 뒤처지지 않게 한다 (대시, 빠른 이동 때 놓치지 않게). 0이면 제한 없음")]
    public float MaxLag = 1.5f;

    // ───────── 흐름 (룩어헤드 / 거리) ─────────
    [Header("흐름")]
    [Label("룩어헤드 최대 거리(m)", "이동 방향 쪽으로 카메라 중심이 최대 이만큼 앞서 간다. 캐릭터가 화면 중앙보다 살짝 뒤에 놓여 가는 방향이 더 보인다. 0이면 끈다")]
    public float LookAheadDistance = 1.2f;

    [Label("룩어헤드 기준 속도(m/s)", "이 속도 이상이면 룩어헤드가 최대가 된다. 작을수록 느린 걸음에도 크게 앞서 간다")]
    public float LookAheadSpeed = 6f;

    [Label("룩어헤드 전환 시간(초)", "룩어헤드가 생기고 사라지는 데 걸리는 시간. 클수록 방향을 바꿔도 느긋하게 넘어간다")]
    public float LookAheadSmoothTime = 0.45f;

    [Label("속도 거리 추가(m)", "빠르게 움직일 때 카메라가 뒤로 벌어지는 최대 거리 (대시, 돌진 때 시야가 넓어진다). 0이면 끈다")]
    public float DistanceExtra = 1.0f;

    [Label("거리 전환 시간(초)", "카메라 거리가 벌어지고 돌아오는 데 걸리는 시간")]
    public float DistanceSmoothTime = 0.6f;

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
