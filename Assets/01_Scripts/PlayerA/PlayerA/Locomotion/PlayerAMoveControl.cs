using UnityEngine;

// 행동(공격, 대시, 이후 스킬)이 이동을 넘겨받을 때 "어떻게 움직일지"를 한 번에 선언하는 값.
// 행동은 시작할 때 PlayerAMove.BeginControl로 넘기고, 끝날 때 EndControl로 돌려놓는다.
// 다른 행동이 소유권을 가져가면 그 행동의 BeginControl이 통째로 덮어쓰므로 정리할 것이 남지 않는다.
// PlayerAMotor(이동/중력)와 PlayerARotation(회전)은 이 값을 읽기만 한다.
public readonly struct PlayerAMoveControl
{
    public enum HorizontalMode
    {
        Input,      // 이동 입력으로 움직인다 (행동 없음)
        Code,       // 코드가 정한 방향 x 속도로 움직인다 (평화 대시)
        RootMotion  // 애니메이션 루트모션이 움직인다 (공격, 전투 대시)
    }

    public enum VerticalMode
    {
        Gravity,    // 중력과 점프를 그대로 받는다
        Hold        // 수직 속도를 0으로 묶어 공중에 멈춘다 (공중 공격)
    }

    public readonly HorizontalMode Horizontal;
    public readonly VerticalMode Vertical;
    // 행동이 정한 방향 (수평, 정규화)
    public readonly Vector3 Facing;
    // 행동 중 몸을 Facing으로 돌릴지 (false면 몸은 그대로 두고 이동만 한다)
    public readonly bool RotateBody;
    // 몸을 Facing으로 돌리는 속도(도/초). 0이면 즉시 맞춘다 (공격 중 움직이는 타겟/카메라를 부드럽게 따라갈 때만 양수)
    public readonly float TurnSpeed;

    private PlayerAMoveControl(HorizontalMode horizontal, VerticalMode vertical, Vector3 facing, bool rotateBody, float turnSpeed = 0f)
    {
        Horizontal = horizontal;
        Vertical = vertical;
        Facing = Vector3.ProjectOnPlane(facing, Vector3.up).normalized;
        RotateBody = rotateBody;
        TurnSpeed = turnSpeed;
    }

    // 모드는 그대로 두고 방향만 바꾼 복사본 (행동 도중 바라보는 방향을 바꿀 때)
    public PlayerAMoveControl WithFacing(Vector3 facing) =>
        new PlayerAMoveControl(Horizontal, Vertical, facing, RotateBody, TurnSpeed);

    // 방향과 수평 방식은 그대로 두고 수직 방식만 바꾼 복사본 (행동 도중 공중 정지를 걸거나 풀 때)
    public PlayerAMoveControl WithVertical(VerticalMode vertical) =>
        new PlayerAMoveControl(Horizontal, vertical, Facing, RotateBody, TurnSpeed);

    // 행동이 이동을 넘겨받은 상태인지
    public bool IsActive => Horizontal != HorizontalMode.Input || Vertical != VerticalMode.Gravity;

    // 행동 없음: 입력으로 움직이고 중력을 받는다
    public static PlayerAMoveControl Free =>
        new PlayerAMoveControl(HorizontalMode.Input, VerticalMode.Gravity, Vector3.zero, true);

    // 코드가 이동시킨다. 속도는 PlayerAMove.SetControlSpeed로 프레임마다 정한다
    public static PlayerAMoveControl Code(Vector3 facing, bool rotateBody,
        VerticalMode vertical = VerticalMode.Gravity, float turnSpeed = 0f) =>
        new PlayerAMoveControl(HorizontalMode.Code, vertical, facing, rotateBody, turnSpeed);

    // 애니메이션 루트모션이 이동시킨다 (수평만. 수직은 vertical이 정한다)
    public static PlayerAMoveControl RootMotion(Vector3 facing, bool rotateBody,
        VerticalMode vertical = VerticalMode.Gravity, float turnSpeed = 0f) =>
        new PlayerAMoveControl(HorizontalMode.RootMotion, vertical, facing, rotateBody, turnSpeed);
}
