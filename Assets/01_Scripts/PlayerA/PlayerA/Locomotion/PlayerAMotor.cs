using UnityEngine;

// 실제로 움직인다: PlayerAMove의 수평 속도와 이동 제어(Control), 중력, 점프를 CharacterController에 적용하고
// 땅에 닿았는지 판단한다. 어떤 행동이 진행 중인지는 모르고, 이동 제어 값만 본다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Motor)]
[RequireComponent(typeof(CharacterController))]
public class PlayerAMotor : MonoBehaviour
{
    public enum MovementState
    {
        Grounded,
        Rising,
        Falling
    }

    [Header("Components")]
    [SerializeField] private PlayerAMove _playerMove;
    [SerializeField] private PlayerAJump _playerJump;

    // 정해진 길을 따라가는 이동(호 이동)의 경로. normalized(0~1)일 때 있어야 할 발 위치를 돌려준다. false면 중단한다
    public delegate bool PathProvider(float normalized, out Vector3 position);

    // 땅에 서 있는 동안의 수직 속도. 0이면 경사나 턱에서 접지가 끊기므로 살짝 아래로 눌러 둔다
    private const float GroundStickVelocity = -2f;

    // 궤도 이동에서 타겟과 이 거리보다 가까우면 이 값으로 본다 (너무 가까우면 각속도가 폭주한다)
    private const float OrbitMinRadius = 0.75f;

    // 궤도 중심(수평 위치로만 쓴다)을 매 프레임 알려 주는 함수. 타겟을 잃으면 false
    public delegate bool OrbitCenterProvider(out Vector3 center);

    public MovementState CurrentState { get; private set; }
    public bool IsGrounded => CurrentState == MovementState.Grounded;

    // 짧은 접지 끊김을 무시한 안정된 접지 상태
    public bool IsGroundedStable => _airTime < PlayerAStat.Locomotion.GroundedGraceTime;

    public float VerticalVelocity => _verticalVelocity;

    // 순간이동했을 때 (이동 전 위치, 이동 후 위치). 잔상/이펙트가 구독한다
    public event System.Action<Vector3, Vector3> Teleported;

    // 경로 이동이 시작되고 끝났을 때 (잔상, 트레일 등이 구독한다)
    public event System.Action PathMoveStarted;
    public event System.Action PathMoveEnded;

    public bool IsPathMoving => _pathProvider != null;

    // 몸(이 오브젝트)이 보는 방향과 위치. 행동 컴포넌트(공격, 대시, 패링, 스킬 등)는 몸의 자식 오브젝트(Controller/Combat 등)에 붙어 있으므로
    // 자기 transform을 몸처럼 읽거나 돌리면 안 된다 (자식을 돌려도 몸은 돌지 않는다). 항상 이 멤버로 읽고 돌린다
    public Vector3 Forward => transform.forward;
    public Vector3 Position => transform.position;

    // 몸을 direction(수평만 본다) 쪽으로 즉시 돌린다. 방향이 거의 0이면 무시
    public void FaceSnap(Vector3 direction)
    {
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);

        if (flat.sqrMagnitude < 0.0001f)
            return;

        transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
    }

    // 몸의 발 위치. 수평은 몸 위치, 높이는 콜라이더 맨 아래다 (transform 기준점이 발에 있지 않아도 정확하다)
    public Vector3 FeetPosition
    {
        get
        {
            Vector3 position = transform.position;

            if (_characterController != null)
                position.y = _characterController.bounds.min.y;

            return position;
        }
    }

    // 실제로 움직인 수평 속도(m/s). 루트모션 이동도 포함한다
    public float HorizontalSpeed
    {
        get
        {
            Vector3 v = _characterController.velocity;
            v.y = 0f;
            return v.magnitude;
        }
    }

    private CharacterController _characterController;
    private Vector3 _impulseVelocity;
    private float _impulseDrag = -1f;   // 0 이하면 공용 감속값(공격 추가 이동 감속)을 쓴다. 넉백처럼 따로 정한 감속이 있을 때만 양수
    private float _impulseCurveAngle;   // 멈출 때까지 총 회전할 각도(도). +면 오른쪽으로 휜다
    private float _impulseCurveSpeed;   // 곡선 회전량 계산의 기준이 되는 시작 속도
    private OrbitCenterProvider _orbitProvider;  // 있으면 곡선 각도 대신 타겟 주위를 돈다
    private float _orbitSign;           // +1이면 타겟을 앞에 두고 오른쪽으로, -1이면 왼쪽으로 돈다
    private float _verticalVelocity;
    private float _pendingVerticalVelocity;
    private bool _hasPendingVerticalVelocity;
    private float _airTime;
    private bool _groundedFromUpdateMove;
    private float _airJumpFloatTimer;  // 공중 점프 직후 약한 중력으로 내려오는 남은 시간
    private bool _jumpCutArmed;       // 점프로 솟는 중이라 버튼을 떼면 속도를 줄일 수 있는지
    private PathProvider _pathProvider;
    private float _pathDuration;
    private float _pathElapsed;

    private void Awake()
    {
        _characterController = GetComponent<CharacterController>();

        if (_playerMove == null || _playerJump == null)
        {
            Debug.LogError("PlayerAMotor에 PlayerAMove, PlayerAJump를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        // 루트모션 Move(수평만)가 isGrounded를 덮어쓰므로, 이 Update의 Move 결과를 따로 저장해 쓴다
        bool groundedBeforeMove = _groundedFromUpdateMove;
        // 땅을 막 벗어난 짧은 순간(코요테)에도 땅 점프를 허용한다. 올라가는 중에는 쓰지 않는다 (점프 직후 한 번 더 뛰는 것 방지)
        bool coyote = !groundedBeforeMove && IsGroundedStable && _verticalVelocity <= 0f;
        PlayerAJump.JumpType jump = _playerJump.ConsumeJumpRequest(groundedBeforeMove || coyote);

        // 경로 이동 중에는 입력/중력/점프 대신 경로가 위치를 정한다
        if (_pathProvider != null)
        {
            UpdatePathMove();
            return;
        }

        if (groundedBeforeMove)
        {
            _playerJump.ResetAirJumps();
            _verticalVelocity = GroundStickVelocity;
            _jumpCutArmed = false;
            _airJumpFloatTimer = 0f;

            if (jump == PlayerAJump.JumpType.Ground)
            {
                _verticalVelocity = _playerJump.JumpSpeed;
                _jumpCutArmed = true;
            }
        }
        else if (jump == PlayerAJump.JumpType.Ground)
        {
            // 코요테 점프: 땅을 막 벗어난 직후의 땅 점프는 낙하 속도를 덮어쓴다
            _verticalVelocity = _playerJump.JumpSpeed;
            _jumpCutArmed = true;
        }
        else if (jump == PlayerAJump.JumpType.Air)
        {
            // 공중 점프는 낙하 속도를 덮어써서 같은 높이로 솟는다
            _verticalVelocity = _playerJump.AirJumpSpeed;
            _jumpCutArmed = true;
            _airJumpFloatTimer = PlayerAStat.Locomotion.AirJumpFloatTime;
        }

        // 행동이 요청한 수직 속도(스킬의 솟구침). 접지 보정/점프 처리 뒤에 덮어써서 항상 그 속도로 시작한다
        if (_hasPendingVerticalVelocity)
        {
            _verticalVelocity = _pendingVerticalVelocity;
            _hasPendingVerticalVelocity = false;
            _jumpCutArmed = false;
            _airJumpFloatTimer = 0f;
        }

        // 점프 버튼을 일찍 떼면 위로 솟는 속도를 줄여 낮게 뛴다 (가변 높이)
        if (_jumpCutArmed)
            ApplyJumpCut();

        // 행동이 수직을 묶었으면(공중 공격) 낙하하지 않고 그 자리에 멈춰 있는다
        if (_playerMove.IsHoldingVertical)
            _verticalVelocity = 0f;
        else
            _verticalVelocity += GetGravity() * PlayerTime.DeltaTime;

        // 코드 이동 (입력 이동, 또는 평화 대시의 방향 x 커브 속도. 루트모션 중에는 0)
        Vector3 displacement = _playerMove.HorizontalVelocity * PlayerTime.DeltaTime;
        displacement.y = _verticalVelocity * PlayerTime.DeltaTime;

        // 한 번 가해진 추가 이동(AddForce). 시간이 지나면 지수적으로 줄어든다 (수평만)
        if (_impulseVelocity.sqrMagnitude > 0.0001f)
        {
            displacement += GetImpulseDisplacement(PlayerTime.DeltaTime);

            float speedBefore = _impulseVelocity.magnitude;
            float drag = _impulseDrag > 0f ? _impulseDrag : PlayerAStat.Combat.AttackImpulseDrag;
            _impulseVelocity *= Mathf.Exp(-drag * PlayerTime.DeltaTime);

            // 줄어든 속도 비율만큼 방향을 돌린다: 멈출 때까지 합치면 정확히 _impulseCurveAngle만큼 휜다
            if (_orbitProvider == null && _impulseCurveAngle != 0f && _impulseCurveSpeed > 0.0001f)
            {
                float lost = speedBefore - _impulseVelocity.magnitude;
                float turn = _impulseCurveAngle * lost / _impulseCurveSpeed;
                _impulseVelocity = Quaternion.AngleAxis(turn, Vector3.up) * _impulseVelocity;
            }
        }
        else
        {
            _impulseVelocity = Vector3.zero;
            _impulseCurveAngle = 0f;
            _orbitProvider = null;
        }

        _characterController.Move(displacement);

        _groundedFromUpdateMove = _characterController.isGrounded;
        _airTime = _groundedFromUpdateMove ? 0f : _airTime + PlayerTime.DeltaTime;
        UpdateMovementState();
    }

    // 점프 버튼이 떼어져 있으면 솟는 속도를 한 번 줄이고 끝낸다. 올라가는 중이 아니거나 행동이 이동을 가져갔으면 해제만 한다
    private void ApplyJumpCut()
    {
        if (_verticalVelocity <= 0f || _playerMove.Control.IsActive)
        {
            _jumpCutArmed = false;
            return;
        }

        if (_playerJump.IsJumpHeld)
            return;

        _verticalVelocity *= PlayerAStat.Locomotion.JumpCutMultiplier;
        _jumpCutArmed = false;
    }

    // 내려갈 때는 중력을 더 세게 걸어 점프가 둥둥 뜨지 않게 한다. 행동이 이동을 가져간 동안(공중 공격, 스킬)은 원래 중력을 쓴다
    private float GetGravity()
    {
        PlayerALocomotionStatData stat = PlayerAStat.Locomotion;
        float gravity = stat.Gravity;

        // 공중 점프 회전 모션이 도는 동안은 약한 중력으로 천천히 내려온다
        if (_airJumpFloatTimer > 0f)
        {
            _airJumpFloatTimer -= PlayerTime.DeltaTime;

            if (_verticalVelocity < 0f && !_playerMove.Control.IsActive)
                return gravity * stat.AirJumpFloatGravityMultiplier;

            return gravity;
        }

        if (_verticalVelocity < 0f && !_playerMove.Control.IsActive)
            gravity *= stat.FallGravityMultiplier;

        return gravity;
    }

    // 한 번 밀어 준다: 이 속도(m/s)로 시작해서 PlayerAStat.Combat.AttackImpulseDrag로 줄어들며 멈춘다. 수평만 쓴다.
    // curveAngle(도)이 0이 아니면 멈출 때까지 그 각도만큼 휘어서 간다 (+ 오른쪽, - 왼쪽).
    // 이미 진행 중인 추가 이동이 있으면 더해진다 (곡선은 새로 가한 힘의 값으로 바뀐다).
    // drag가 0보다 크면 공용 감속값 대신 이 값으로 줄어든다 (이동 거리는 속도 / drag). 0 이하면 공용 감속값
    public void AddImpulse(Vector3 velocity, float curveAngle = 0f, float drag = 0f)
    {
        velocity.y = 0f;
        _impulseVelocity += velocity;
        _impulseCurveAngle = curveAngle;
        _impulseCurveSpeed = _impulseVelocity.magnitude;
        _orbitProvider = null;
        _impulseDrag = drag > 0f ? drag : -1f;
    }

    // 타겟 주위를 도는 밀기: 지금 위치에서 타겟까지의 거리를 유지한 채 호를 그리며 간다.
    // 진행 방향(velocity)이 타겟을 앞에 둔 기준으로 오른쪽이면 오른쪽, 왼쪽이면 왼쪽으로 돈다.
    // 속도는 일반 밀기와 같이 줄어들고, 거리는 힘 / 감속값만큼 호를 따라 간다.
    // 타겟을 잃으면 그 순간의 방향으로 직선 이동한다
    public void AddOrbitImpulse(Vector3 velocity, OrbitCenterProvider orbitCenter)
    {
        velocity.y = 0f;

        if (orbitCenter == null
            || !orbitCenter(out Vector3 center)
            || !TryGetHorizontalOffset(center, out Vector3 toCenter, out _))
        {
            AddImpulse(velocity);
            return;
        }

        Vector3 tangent = Vector3.Cross(Vector3.up, toCenter.normalized);
        _orbitSign = Vector3.Dot(velocity, tangent) >= 0f ? 1f : -1f;

        _impulseVelocity += velocity;
        _impulseCurveAngle = 0f;
        _impulseCurveSpeed = _impulseVelocity.magnitude;
        _orbitProvider = orbitCenter;
        _impulseDrag = -1f;
    }

    // 진행 중인 추가 이동(AddForce)의 방향을 direction(수평) 쪽으로 maxDegrees만큼 돌린다. 속도(크기)는 그대로다.
    // 타겟 주위를 도는 중이면 그 순간의 진행 방향(접선)에서 직선 이동으로 바꿔 입력 방향으로 틀어 준다. 진행 중인 추가 이동이 없으면 아무것도 안 한다
    public void SteerImpulse(Vector3 direction, float maxDegrees)
    {
        direction.y = 0f;

        if (_impulseVelocity.sqrMagnitude < 0.0001f || direction.sqrMagnitude < 0.0001f)
            return;

        float speed = _impulseVelocity.magnitude;
        Vector3 current = _impulseVelocity / speed;

        if (_orbitProvider != null)
        {
            if (_orbitProvider(out Vector3 center) && TryGetHorizontalOffset(center, out Vector3 toCenter, out _))
                current = (-_orbitSign * Vector3.Cross(Vector3.up, -toCenter)).normalized;

            _orbitProvider = null;
        }

        _impulseCurveAngle = 0f;
        _impulseVelocity = Vector3.RotateTowards(current, direction.normalized, maxDegrees * Mathf.Deg2Rad, 0f) * speed;
    }

    // 이번 프레임의 추가 이동량. 궤도 중이면 타겟과의 거리를 그대로 두고 각도만큼 돌린 위치와의 차이다
    private Vector3 GetImpulseDisplacement(float deltaTime)
    {
        Vector3 straight = _impulseVelocity * deltaTime;

        if (_orbitProvider == null)
            return straight;

        if (!_orbitProvider(out Vector3 center) || !TryGetHorizontalOffset(center, out _, out float distance))
        {
            _orbitProvider = null;   // 타겟을 잃음: 지금 방향 그대로 직선
            return straight;
        }

        float radius = Mathf.Max(distance, OrbitMinRadius);
        float arcAngle = _impulseVelocity.magnitude * deltaTime / radius * Mathf.Rad2Deg;

        Vector3 fromCenter = transform.position - center;
        fromCenter.y = 0f;

        // +각도는 위에서 볼 때 시계 방향이라 타겟을 앞에 둔 기준 왼쪽으로 돈다. 오른쪽이면 부호를 뒤집는다
        Vector3 rotated = Quaternion.AngleAxis(-_orbitSign * arcAngle, Vector3.up) * fromCenter;
        Vector3 displacement = rotated - fromCenter;
        displacement.y = 0f;
        return displacement;
    }

    private bool TryGetHorizontalOffset(Vector3 center, out Vector3 toCenter, out float distance)
    {
        toCenter = center - transform.position;
        toCenter.y = 0f;
        distance = toCenter.magnitude;
        return distance > 0.01f;
    }

    // duration초(실제 플레이어 시간) 동안 provider가 정하는 경로를 따라 간다. 진행 중이던 추가 이동과 수직 속도는 없어진다.
    // 이동은 CharacterController로 하므로 벽에 막히면 그 자리에서 미끄러진다. 끝나면 일반 이동/중력으로 돌아간다
    public void BeginPathMove(PathProvider provider, float duration)
    {
        if (provider == null)
            return;

        ClearImpulse();
        _verticalVelocity = 0f;
        _hasPendingVerticalVelocity = false;

        _pathProvider = provider;
        _pathDuration = Mathf.Max(0.01f, duration);
        _pathElapsed = 0f;

        PathMoveStarted?.Invoke();
    }

    // 진행 중인 경로 이동을 그 자리에서 멈춘다 (스킬이 끊겼을 때)
    public void CancelPathMove()
    {
        if (_pathProvider == null)
            return;

        _pathProvider = null;
        PathMoveEnded?.Invoke();
    }

    private void UpdatePathMove()
    {
        _pathElapsed += PlayerTime.DeltaTime;

        float normalized = Mathf.Clamp01(_pathElapsed / _pathDuration);
        bool keepGoing = _pathProvider(normalized, out Vector3 target);

        if (keepGoing)
            _characterController.Move(target - transform.position);

        _verticalVelocity = 0f;
        _groundedFromUpdateMove = _characterController.isGrounded;
        _airTime = _groundedFromUpdateMove ? 0f : _airTime + PlayerTime.DeltaTime;
        UpdateMovementState();

        if (!keepGoing || normalized >= 1f)
        {
            _pathProvider = null;
            PathMoveEnded?.Invoke();
        }
    }

    // 수직 속도(m/s, +위)를 이 값으로 정한다. 다음 Update에서 적용되고 그 뒤로는 중력이 끌어내린다.
    // 수직이 묶인(Hold) 단계에서는 바로 0으로 돌아가므로 효과가 없다
    public void SetVerticalVelocity(float velocity)
    {
        _pendingVerticalVelocity = velocity;
        _hasPendingVerticalVelocity = true;
    }

    // 위치를 바로 옮긴다 (스킬의 순간이동). 진행 중인 추가 이동은 없애고, 수직 속도는 그대로 둔다.
    // CharacterController는 transform을 직접 바꾸면 되돌려 버리므로 잠깐 껐다 켠다
    public void Teleport(Vector3 position)
    {
        Vector3 from = transform.position;

        CancelPathMove();

        _characterController.enabled = false;
        transform.position = position;
        _characterController.enabled = true;

        Physics.SyncTransforms();
        ClearImpulse();

        Teleported?.Invoke(from, position);
    }

    // 진행 중인 추가 이동을 바로 없앤다 (공격이 다른 행동에 끊겼을 때)
    public void ClearImpulse()
    {
        _impulseVelocity = Vector3.zero;
        _impulseCurveAngle = 0f;
        _orbitProvider = null;
        _impulseDrag = -1f;
    }

    // PlayerARootMotion.OnAnimatorMove가 Animator 평가 직후 호출한다.
    // 루트모션 중(공격, 전투 대시)일 때만 수평 이동량을 즉시 적용한다 (수직은 Update의 중력/점프가 담당).
    // 루트모션 이동량에 곱하는 배율. 1이 평소. 전투 구르기가 거리를 늘릴 때 PlayerADodge가 올린다
    public float RootMotionScale { get; set; } = 1f;

    public void ApplyRootMotion(Vector3 delta)
    {
        if (!isActiveAndEnabled || !_playerMove.IsRootMotionActive || _pathProvider != null)
            return;

        delta.y = 0f;
        delta *= RootMotionScale;

        // 공격 중 이동 입력이 있으면 애니메이션이 정한 이동량(크기)은 그대로 두고 방향만 입력 방향으로 돌린다
        if (_playerMove.SteerRootMotion && _playerMove.HasMoveInput)
        {
            Vector3 steer = Vector3.ProjectOnPlane(_playerMove.InputDirection, Vector3.up);

            if (steer.sqrMagnitude > 0.0001f)
                delta = steer.normalized * delta.magnitude;
        }

        _characterController.Move(delta);
    }

    private void UpdateMovementState()
    {
        if (_groundedFromUpdateMove)
            CurrentState = MovementState.Grounded;
        else if (_verticalVelocity > 0f)
            CurrentState = MovementState.Rising;
        else
            CurrentState = MovementState.Falling;
    }
}
