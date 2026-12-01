using UnityEngine;

// 이동 "의도"를 만든다: 카메라 기준 입력 방향, 그리고 지금 이동을 누가 어떻게 제어하는지(PlayerAMoveControl).
// 실제 이동과 중력은 PlayerAMotor, 회전은 PlayerARotation이 이 값을 읽어서 한다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Move)]
public class PlayerAMove : MonoBehaviour
{
    [SerializeField] private PlayerInputHandler _inputHandler;
    [SerializeField] private Transform _cameraTransform;

    // 이 크기(0~1) 이하의 입력은 이동 입력으로 보지 않는다 (스틱 미세 흔들림 방지)
    private const float MoveInputThreshold = 0.1f;

    private PlayerAMoveControl _control = PlayerAMoveControl.Free;
    private float _controlSpeed;
    private Vector3 _freeVelocity;  // 입력 이동의 현재 수평 속도 (가속/감속을 거친 값)
    private bool _steerRootMotion;  // 루트모션 이동 방향을 이동 입력 방향으로 돌릴지 (공격이 켠다. 제어가 바뀌면 꺼진다)

    // 카메라 기준 입력 방향 (크기 0~1)
    public Vector3 InputDirection { get; private set; }

    // 이동 입력이 있는지. 행동 후반의 "이동으로 끊기"가 이 값을 본다
    public bool HasMoveInput => InputDirection.sqrMagnitude > MoveInputThreshold * MoveInputThreshold;

    // 지금 이동 제어 방식. 행동이 없으면 Free. 소유권(누가 바꿀 수 있는지)은 PlayerAState.ActionState가 정한다
    public PlayerAMoveControl Control => _control;

    // 수평 이동량을 애니메이션 루트모션이 만드는지
    public bool IsRootMotionActive => _control.Horizontal == PlayerAMoveControl.HorizontalMode.RootMotion;

    // 루트모션 이동량을 이동 입력 방향으로 돌려 쓰는지 (이동 입력이 있을 때만 PlayerAMotor가 적용한다)
    public bool SteerRootMotion => _steerRootMotion && IsRootMotionActive;

    // 수직 속도를 0으로 묶어 공중에 멈춰 있는지
    public bool IsHoldingVertical => _control.Vertical == PlayerAMoveControl.VerticalMode.Hold;

    // 코드가 만드는 수평 속도 (루트모션 중에는 0. 이동량은 PlayerAMotor.ApplyRootMotion이 따로 받는다)
    public Vector3 HorizontalVelocity
    {
        get
        {
            switch (_control.Horizontal)
            {
                case PlayerAMoveControl.HorizontalMode.Code: return _control.Facing * _controlSpeed;
                case PlayerAMoveControl.HorizontalMode.RootMotion: return Vector3.zero;
                default: return _freeVelocity;
            }
        }
    }

    private void Awake()
    {
        if (_cameraTransform == null)
            Debug.LogWarning("PlayerAMove에 카메라가 연결되지 않아 캐릭터 기준으로 이동 방향을 정합니다.", this);

        if (_inputHandler == null)
        {
            Debug.LogError("PlayerAMove에 PlayerInputHandler가 연결되지 않았습니다.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        Vector2 input = Vector2.ClampMagnitude(_inputHandler.MoveInput, 1f);

        Transform reference = _cameraTransform != null
            ? _cameraTransform
            : transform;

        Vector3 forward =
            Vector3.ProjectOnPlane(reference.forward, Vector3.up).normalized;
        Vector3 right =
            Vector3.ProjectOnPlane(reference.right, Vector3.up).normalized;

        InputDirection = forward * input.y + right * input.x;
        UpdateFreeVelocity();
    }

    // 입력 이동 속도를 목표 속도(입력 방향 x 이동 속도)로 가속/감속시킨다.
    // 목표보다 느려지거나 방향을 틀 때는 감속, 목표가 더 빠를 때는 가속을 쓴다 (반대로 꺾으면 0을 거쳐 돈다).
    // 행동이 이동을 가져간 동안은 목표 속도를 그대로 따라가 두어, 행동이 끝나는 순간 속도가 끊기지 않고 이어진다
    private void UpdateFreeVelocity()
    {
        PlayerALocomotionStatData stat = PlayerAStat.Locomotion;
        Vector3 target = InputDirection * CommonStatManager.Apply(CommonStat.MoveSpeed, stat.MoveSpeed);

        if (_control.Horizontal != PlayerAMoveControl.HorizontalMode.Input)
        {
            _freeVelocity = target;
            return;
        }

        float rate = target.sqrMagnitude > _freeVelocity.sqrMagnitude ? stat.Acceleration : stat.Deceleration;

        _freeVelocity = rate > 0f
            ? Vector3.MoveTowards(_freeVelocity, target, rate * PlayerTime.DeltaTime)
            : target;
    }

    // 행동이 쓸 방향: 이동 입력 방향, 입력이 없으면 fallback(보통 지금 바라보는 방향)
    public Vector3 GetActionDirection(Vector3 fallback)
    {
        Vector3 direction = Vector3.ProjectOnPlane(InputDirection, Vector3.up);

        if (direction.sqrMagnitude < 0.001f)
            direction = Vector3.ProjectOnPlane(fallback, Vector3.up);

        return direction.normalized;
    }

    // 행동이 이동을 넘겨받는다. 이전 제어(다른 행동의 것 포함)를 통째로 덮어쓴다
    public void BeginControl(PlayerAMoveControl next)
    {
        _control = next;
        _controlSpeed = 0f;
        _steerRootMotion = false;
    }

    // 지금 행동의 루트모션 이동 방향을 이동 입력(WASD) 방향으로 돌린다. BeginControl 뒤에 부른다 (다음 BeginControl/EndControl에서 꺼진다)
    public void SetSteerRootMotion(bool steer)
    {
        _steerRootMotion = steer && IsRootMotionActive;
    }

    // 행동 도중 바라보는 방향만 바꾼다 (이동 모드와 속도는 그대로). 행동이 없을 때는 무시한다
    public void SetFacing(Vector3 facing)
    {
        if (!_control.IsActive)
            return;

        _control = _control.WithFacing(facing);
    }

    // 행동 도중 수직 방식만 바꾼다 (공중 정지를 걸거나 푼다. 이동 모드, 방향, 속도는 그대로). 행동이 없을 때는 무시한다
    public void SetVertical(PlayerAMoveControl.VerticalMode vertical)
    {
        if (!_control.IsActive)
            return;

        _control = _control.WithVertical(vertical);
    }

    // Code 방식일 때 이번 프레임의 속도(m/s)
    public void SetControlSpeed(float speed)
    {
        _controlSpeed = speed;
    }

    // 행동이 끝나서 입력 이동으로 돌려놓는다. 소유권을 가진 행동만 부른다
    public void EndControl()
    {
        _control = PlayerAMoveControl.Free;
        _controlSpeed = 0f;
        _steerRootMotion = false;
    }

    private void OnDisable()
    {
        InputDirection = Vector3.zero;
        _freeVelocity = Vector3.zero;
        EndControl();
    }
}
