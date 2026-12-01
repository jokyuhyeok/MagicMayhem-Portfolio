using System;
using UnityEngine;

// PlayerA의 이동 수치: 이동, 점프/중력, 시점. 코드에서는 PlayerAStat.Locomotion으로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerALocomotionStatData.asset 에서 고친다.
// (Range/Min 같은 속성은 한글 라벨 드로어와 겹치므로 OnValidate에서 값을 보정한다)
[CreateAssetMenu(fileName = "PlayerALocomotionStatData", menuName = "PlayerA/Stat/Locomotion")]
public class PlayerALocomotionStatData : ScriptableObject
{
    // ───────── 이동 ─────────
    [Header("이동")]
    [Label("이동 속도", "지상/공중 입력 이동 속도 (m/s)")]
    public float MoveSpeed = 5f;

    [Label("가속", "이동 입력을 시작하거나 속도를 올릴 때 목표 속도까지 가는 가속 (m/s²). 클수록 출발이 칼같고 작을수록 부드럽다. 0이면 즉시")]
    public float Acceleration = 35f;

    [Label("감속", "이동 입력을 놓거나 속도를 줄일 때 멈추는 감속 (m/s²). 클수록 바로 서고 작을수록 미끄러진다. 0이면 즉시")]
    public float Deceleration = 40f;

    [Label("회전 속도", "몸이 이동 방향으로 도는 속도 (도/초)")]
    public float RotationSpeed = 720f;

    // ───────── 점프 / 중력 ─────────
    [Header("점프 / 중력")]
    [Label("점프 속도", "땅에서 점프할 때 위로 솟는 초기 속도 (m/s)")]
    public float JumpSpeed = 10f;

    [Label("공중 점프 횟수", "공중에서 추가로 할 수 있는 점프 횟수 (1 = 더블점프, 0 = 끄기)")]
    public int MaxAirJumps = 1;

    [Label("공중 점프 속도", "공중 점프로 위로 솟는 속도 (m/s)")]
    public float AirJumpSpeed = 10f;

    [Label("공중 점프 부유 시간(초)", "공중 점프 직후 이 시간 동안은 내려갈 때 중력을 약하게 걸어 회전 모션이 끝날 때까지 천천히 내려온다 (0이면 끄기). 공중 점프 모션 길이에 맞춘다")]
    public float AirJumpFloatTime = 1.1f;

    [Label("공중 점프 부유 중력 배율", "부유 시간 동안 내려갈 때 중력에 곱하는 값. 작을수록 천천히 내려온다")]
    public float AirJumpFloatGravityMultiplier = 0.3f;

    [Label("중력", "아래로 가속하는 값 (음수, m/s²)")]
    public float Gravity = -20f;

    [Label("접지 유예 시간(초)", "짧은 접지 끊김을 땅에 있는 것으로 보는 시간. 땅을 막 벗어난 뒤에도 이 시간 안에는 땅 점프를 할 수 있다 (코요테 타임)")]
    public float GroundedGraceTime = 0.1f;

    [Label("낙하 중력 배율", "내려가는 동안 중력에 곱하는 값. 클수록 점프가 묵직하고 빨리 떨어진다 (1이면 끄기). 행동(공중 공격, 스킬)이 이동을 가져간 동안에는 쓰지 않는다")]
    public float FallGravityMultiplier = 1.5f;

    [Label("점프 컷 배율", "점프 중 버튼을 일찍 떼면 위로 솟는 속도에 곱하는 값. 작을수록 짧게 눌렀을 때 낮게 뛴다 (1이면 높이 고정)")]
    public float JumpCutMultiplier = 0.5f;

    [Label("점프 입력 버퍼(초)", "착지 직전이나 행동 중에 누른 점프를 기억해 두는 시간. 조건이 되면 바로 뛴다")]
    public float JumpBufferTime = 0.15f;

    // ───────── 시점 ─────────
    [Header("시점")]
    [Label("최소 피치(도)", "위로 올려다보는 한계 (음수)")]
    public float MinPitch = -35f;

    [Label("최대 피치(도)", "아래로 내려다보는 한계")]
    public float MaxPitch = 70f;

    private void OnValidate()
    {
        MoveSpeed = Mathf.Max(0f, MoveSpeed);
        Acceleration = Mathf.Max(0f, Acceleration);
        Deceleration = Mathf.Max(0f, Deceleration);
        RotationSpeed = Mathf.Max(0f, RotationSpeed);
        JumpSpeed = Mathf.Max(0f, JumpSpeed);
        MaxAirJumps = Mathf.Max(0, MaxAirJumps);
        AirJumpSpeed = Mathf.Max(0f, AirJumpSpeed);
        AirJumpFloatTime = Mathf.Max(0f, AirJumpFloatTime);
        AirJumpFloatGravityMultiplier = Mathf.Max(0f, AirJumpFloatGravityMultiplier);
        GroundedGraceTime = Mathf.Max(0f, GroundedGraceTime);
        FallGravityMultiplier = Mathf.Max(0f, FallGravityMultiplier);
        JumpCutMultiplier = Mathf.Clamp01(JumpCutMultiplier);
        JumpBufferTime = Mathf.Max(0f, JumpBufferTime);
    }
}
