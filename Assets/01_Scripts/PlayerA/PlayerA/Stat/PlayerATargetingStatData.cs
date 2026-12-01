using System;
using UnityEngine;

// PlayerA의 타겟팅 수치. 코드에서는 PlayerAStat.Targeting으로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerATargetingStatData.asset 에서 고친다.
[CreateAssetMenu(fileName = "PlayerATargetingStatData", menuName = "PlayerA/Stat/Targeting")]
public class PlayerATargetingStatData : ScriptableObject
{
    // ───────── 타겟팅 ─────────
    [Header("타겟팅")]
    [Label("타겟 획득 거리(m)", "이 거리 안에 있는 적만 새로 타겟으로 잡을 수 있다")]
    public float AcquireRange = 15f;

    [Label("타겟 해제 거리(m)", "락온 중 이 거리보다 멀어지면 타겟이 풀린다. 획득 거리보다 크게 둬야 잡았다 풀렸다 하지 않는다")]
    public float ReleaseRange = 20f;

    [Label("시야 여백(0~0.5)", "화면 가장자리에서 이만큼 안쪽에 있어야 '시야 안'으로 본다. 0이면 화면 끝까지 허용")]
    public float ViewMargin = 0.05f;

    [Label("근처 락온 거리(m)", "휠클릭 때 시야 안에 후보가 없으면, 이 거리 안에서 가장 가까운 대상을 화면 밖이라도 락온한다. 0이면 끈다")]
    public float NearbyRange = 10f;

    [Label("오토에임 범위 각도(도)", "락온 중 화면 중앙(카메라가 보는 방향)에서 타겟이 이 각도 이상 벗어나면 락온이 풀리고 카메라 방향으로 쏜다. 클수록 오토에임이 넓다")]
    public float BreakAngle = 45f;

    [Label("오토에임 이탈 유예(초)", "락온을 새로 잡거나 다시 잡은 직후 이 시간 동안은 화면 중앙에서 벗어나도 락온을 풀지 않는다 (카메라가 타겟을 따라잡는 시간). 휠클릭 락온은 이 판정 자체를 하지 않는다")]
    public float BreakGraceTime = 0.3f;

    [Label("타겟 전환 반경(0~0.5)", "락온 중 화면 중앙에서 이 반경 안에 다른 적이 있고 현재 타겟보다 중앙에 가까우면, 좌클릭할 때 그 적으로 타겟이 바뀐다")]
    public float SwitchRadius = 0.15f;

    // ───────── 락온 카메라 ─────────
    [Header("락온 카메라 (휠클릭으로 잡은 락온만)")]
    [Label("카메라 추적 시간(초)", "휠클릭으로 락온한 타겟을 카메라가 따라잡는 시간. 작을수록 빠르게 붙고, 0이면 바로 붙는다")]
    public float LockCameraFollowTime = 0.12f;

    [Label("카메라 상하 보정(도)", "타겟을 화면 정중앙이 아니라 조금 위나 아래에 두고 싶을 때 쓴다. +면 카메라가 더 아래를 봐서 타겟이 화면 위쪽으로 간다")]
    public float LockCameraPitchOffset = 0f;

    [Label("카메라 최소 각도(도)", "락온한 타겟이 높이 있어도 카메라가 이 각도보다 위를 보지 않는다 (위를 볼 때 -). 큰 보스에 가까이 붙으면 카메라가 낮게 내려가 지면 아래로 들어가는 것을 막는다")]
    public float LockCameraMinPitch = -5f;

    private void OnValidate()
    {
        AcquireRange = Mathf.Max(0f, AcquireRange);
        ReleaseRange = Mathf.Max(AcquireRange, ReleaseRange);
        ViewMargin = Mathf.Clamp(ViewMargin, 0f, 0.5f);
        NearbyRange = Mathf.Clamp(NearbyRange, 0f, AcquireRange);
        BreakAngle = Mathf.Clamp(BreakAngle, 0f, 180f);
        BreakGraceTime = Mathf.Max(0f, BreakGraceTime);
        SwitchRadius = Mathf.Clamp(SwitchRadius, 0f, 0.5f);
        LockCameraFollowTime = Mathf.Max(0f, LockCameraFollowTime);
    }
}
