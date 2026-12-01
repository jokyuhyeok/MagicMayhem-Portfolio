using UnityEngine;

// B 이동·점프·중력 수치. 코드에서는 PlayerBStat.Locomotion으로 읽는다
// 파일 위치: Assets/Resources/Stat/PlayerB/PlayerBLocomotionStatData.asset
[CreateAssetMenu(fileName = "PlayerBLocomotionStatData", menuName = "PlayerB/Stat/Locomotion")]
public class PlayerBLocomotionStatData : ScriptableObject
{
    [Header("이동")]
    [Label("이동 속도", "지상/공중 입력 이동 속도 (m/s)")]
    public float MoveSpeed = 5f;

    [Label("회전 속도", "몸이 이동 방향으로 도는 속도 (도/초). 720이면 0.5초에 한 바퀴")]
    public float RotationSpeed = 720f;

    [Header("점프")]
    [Label("점프 속도", "땅에서 점프할 때 위로 솟는 처음 속도 (m/s)")]
    public float JumpSpeed = 8f;

    [Label("공중 점프 횟수", "공중에서 추가로 할 수 있는 점프 횟수 (0 = 끄기, 1 = 더블점프)")]
    public int MaxAirJumps = 0;

    [Label("공중 점프 속도", "공중 점프로 위로 솟는 속도 (m/s)")]
    public float AirJumpSpeed = 8f;

    [Header("중력")]
    [Label("중력", "아래로 가속하는 값(음수). -20이면 1초마다 아래로 20m/s씩 빨라진다")]
    public float Gravity = -20f;

    [Label("접지 유예 시간", "땅에서 아주 잠깐 떨어져도 땅에 있는 것으로 보는 시간(초). 계단·턱에서 공중 판정이 깜빡이는 것을 막는다")]
    public float GroundedGraceTime = 0.1f;

    // 인스펙터에서 음수를 넣어도 바로잡는다
    private void OnValidate()
    {
        MoveSpeed = Mathf.Max(0f, MoveSpeed);
        RotationSpeed = Mathf.Max(0f, RotationSpeed);
        JumpSpeed = Mathf.Max(0f, JumpSpeed);
        MaxAirJumps = Mathf.Max(0, MaxAirJumps);
        AirJumpSpeed = Mathf.Max(0f, AirJumpSpeed);
        GroundedGraceTime = Mathf.Max(0f, GroundedGraceTime);
    }
}
