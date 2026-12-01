using System;
using System.Collections.Generic;
using UnityEngine;

// B를 실제로 움직이는 유일한 스크립트 (CharacterController로 움직여 벽·바닥에 막힌다)
//
// 평소 이동: PlayerBMove의 수평 속도 + PlayerBJump의 점프 + 중력을 합쳐 매 프레임 움직인다
// 행동 이동: 공격·스킬 조각이 정한 방식으로 추가로 움직인다
//   - 루트모션: PlayerBPiecePlayer가 SetRootMotion/StopRootMotion으로 켜고 끈다 (켜는 곳은 그곳 하나뿐)
//   - 코드 이동: 스킬의 타겟 접근·돌기, 회피가 MoveHorizontal로 직접 옮긴다
//   - 루트 회전: 회피(뒤돌기)가 SetRootRotation으로 켜면 모션의 좌우 회전을 몸에 그대로 적용한다
//   - 적 통과: 돌진이 PassThroughEnemies로 경로 주변 적과의 충돌을 잠시 끈다 (벽·바닥은 그대로 막힌다)
//   - 높이 제어: 공중 스킬이 SetHeightControl로 켜면 중력을 멈추고, 높이는 MoveBy로 스킬이 직접 옮긴다
// 땅에 닿았는지도 여기서 판단한다
[DefaultExecutionOrder(PlayerBExecutionOrder.Motor)]
public class PlayerBMotor : MonoBehaviour
{
    public enum MovementState
    {
        Grounded, // 땅에 서 있음
        Rising,   // 공중에서 올라가는 중
        Falling   // 공중에서 떨어지는 중
    }

    // 땅에 서 있는 동안의 수직 속도. 0이면 경사·턱에서 살짝 떠서 공중으로 판정되므로 아래로 눌러 둔다
    private const float GroundStickVelocity = -2f;

    private const int PassThroughBufferSize = 32;  // 한 번에 통과할 수 있는 적 콜라이더 수
    private const float PassThroughMargin = 1f;    // 경로 옆으로 비켜 있는 적까지 넉넉히 잡는 여유(m)

    private static readonly Collider[] s_passThroughBuffer = new Collider[PassThroughBufferSize]; // 만들어 두고 재사용

    [Header("References")]
    [SerializeField] private PlayerBMove _playerMove;
    [SerializeField] private PlayerBJump _playerJump;

    private CharacterController _characterController;
    private float _verticalVelocity;     // 위아래 속도 (+ 위, - 아래)
    private float _airTime;              // 땅에서 떨어진 뒤 흐른 시간
    private bool _isGrounded;            // 지난 Move 결과 땅에 닿아 있었나
    private float _rootMotionScale;      // 루트모션 배율. 0이면 루트모션을 쓰지 않는다
    private bool _rootMotionForwardOnly; // true면 루트모션에서 앞뒤만 쓰고 옆 이동은 버린다
    private bool _useRootRotation;       // true면 모션의 좌우 회전을 몸에 적용한다
    private bool _heightControlled;      // true면 중력을 멈추고 높이를 스킬이 정한다
    private readonly List<Collider> _ignoredColliders = new List<Collider>(); // 지금 충돌을 꺼 둔 적 콜라이더

    public MovementState CurrentState { get; private set; }
    public bool IsGrounded => CurrentState == MovementState.Grounded;

    // 잠깐 뜬 것(턱, 경사)은 무시하고 땅으로 본다 (GroundedGraceTime 동안)
    public bool IsGroundedStable => _airTime < PlayerBStat.Locomotion.GroundedGraceTime;

    public float VerticalVelocity => _verticalVelocity;

    // 공중 점프(2단 점프)가 실제로 나간 순간 (PlayerBAnimator가 전용 모션을 재생한다)
    public event Action AirJumped;
    public event Action GroundJumped; // 땅에서 뛰어오른 순간 (점프 소리용)

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        _characterController = GetComponent<CharacterController>();

        if (_playerMove == null) _playerMove = GetComponent<PlayerBMove>();
        if (_playerJump == null) _playerJump = GetComponent<PlayerBJump>();

        if (_playerMove == null || _playerJump == null)
        {
            Debug.LogError("PlayerBMotor에 PlayerBMove, PlayerBJump를 연결해주세요.", this);
            enabled = false;
        }
    }

    // 꺼질 때 적과의 충돌이 꺼진 채로 남지 않게 되돌린다
    private void OnDisable()
    {
        StopPassThrough();
        _heightControlled = false;
    }

    private void Update()
    {
        float deltaTime = PlayerTime.DeltaTime;

        // 1. 점프 요청 처리
        PlayerBJump.JumpType jump = _playerJump.ConsumeJumpRequest(_isGrounded);

        if (_isGrounded)
        {
            // 땅: 공중 점프 횟수 초기화, 바닥에 붙이기
            _playerJump.ResetAirJumps();
            _verticalVelocity = GroundStickVelocity;

            if (jump == PlayerBJump.JumpType.Ground)
            {
                _verticalVelocity = _playerJump.JumpSpeed;
                GroundJumped?.Invoke();
            }
        }
        else if (jump == PlayerBJump.JumpType.Air)
        {
            // 공중 점프는 떨어지던 속도와 상관없이 새로 솟는다
            _verticalVelocity = _playerJump.AirJumpSpeed;
            AirJumped?.Invoke();
        }

        // 2. 중력 (공중 스킬이 높이를 정하는 동안은 멈춘다)
        if (_heightControlled) _verticalVelocity = 0f;
        else _verticalVelocity += PlayerBStat.Locomotion.Gravity * deltaTime;

        // 3. 이번 프레임 이동량 = 속도 x 시간
        Vector3 displacement = _playerMove.HorizontalVelocity * deltaTime;
        displacement.y = _verticalVelocity * deltaTime;

        // 4. 움직이고 결과 기록
        _characterController.Move(displacement);
        _isGrounded = _characterController.isGrounded;
        _airTime = _isGrounded ? 0f : _airTime + deltaTime;

        UpdateMovementState();
    }

    // --------------------- 행동 이동 -------------------------------------------------

    // 루트모션을 켠다. scale = 발 움직임 배율 (0 = 제자리), forwardOnly = 앞뒤로만
    public void SetRootMotion(float scale, bool forwardOnly)
    {
        _rootMotionScale = Mathf.Max(0f, scale);
        _rootMotionForwardOnly = forwardOnly;
    }

    // 루트모션을 끈다 (평소 이동으로 돌아감, 또는 코드 이동 중)
    public void StopRootMotion()
    {
        _rootMotionScale = 0f;
        _rootMotionForwardOnly = false;
    }

    // 모션의 좌우 회전을 몸에 적용할지 (회전 Bake Into Pose를 끈 클립에서만 회전이 나온다)
    public void SetRootRotation(bool use)
    {
        _useRootRotation = use;
    }

    // PlayerBRootMotion이 매 프레임 애니메이션 이동량과 회전량을 넘긴다
    // 수평만 쓴다 (위아래는 점프·중력이 맡는다)
    public void ApplyRootMotion(Vector3 delta, Quaternion deltaRotation)
    {
        if (!isActiveAndEnabled) return;

        // 회전: 좌우(y축)만 쓴다
        if (_useRootRotation)
        {
            transform.rotation = Quaternion.Euler(0f, deltaRotation.eulerAngles.y, 0f) * transform.rotation;
        }

        if (_rootMotionScale <= 0f) return;

        delta.y = 0f;

        // 앞뒤만: 이동량을 몸 정면 방향으로 투영해 옆 성분을 없앤다
        if (_rootMotionForwardOnly)
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();
            delta = forward * Vector3.Dot(delta, forward);
        }

        _characterController.Move(delta * _rootMotionScale);
    }

    // 행동이 코드로 직접 옮길 때 (스킬의 타겟 접근·돌기). 수평만 쓴다
    public void MoveHorizontal(Vector3 delta)
    {
        if (!isActiveAndEnabled) return;

        delta.y = 0f;
        _characterController.Move(delta);
    }

    // 행동이 위아래까지 코드로 옮길 때 (공중 스킬, 급강하). 땅·벽에 닿으면 막힌다
    // 무엇에 닿았는지 돌려준다 (Below = 바닥에 닿음 → 급강하 착지)
    public CollisionFlags MoveBy(Vector3 delta)
    {
        if (!isActiveAndEnabled) return CollisionFlags.None;

        return _characterController.Move(delta);
    }

    // 발이 feet 위치에 오도록 순간이동한다 (교체 등장의 출발 지점). 떨어지던 속도도 지운다
    // CharacterController는 켜진 채로 위치를 바꾸면 되돌아가므로 잠깐 끄고 옮긴다
    public void TeleportFeet(Vector3 feet)
    {
        float feetOffset = _characterController.height * 0.5f - _characterController.center.y; // 몸 기준점에서 발까지
        _characterController.enabled = false;
        transform.position = feet + Vector3.up * feetOffset;
        _characterController.enabled = true;
        _verticalVelocity = 0f;
    }

    // 위아래 속도를 0으로 (공중 회피 시작: 떨어지던 중이어도 잠깐 멈칫하고, 그 뒤로 다시 중력을 받는다)
    public void StopVerticalVelocity()
    {
        _verticalVelocity = 0f;
    }

    // 공중 스킬이 높이를 정하는 동안 중력을 멈춘다. 끄면 그 자리에서 다시 중력을 받는다
    public void SetHeightControl(bool controlled)
    {
        _heightControlled = controlled;

        if (controlled) _verticalVelocity = 0f;
    }

    // --------------------- 적 통과 ---------------------------------------------------

    // 돌진처럼 적을 뚫고 지나가야 할 때: from → to 경로 주변 적(IDamageable)의 콜라이더와 B의 충돌을 끈다
    // 적이 아닌 것(벽·바닥)은 그대로 막힌다. 앞서 꺼 둔 것은 먼저 되돌린다
    public void PassThroughEnemies(Vector3 from, Vector3 to)
    {
        StopPassThrough();

        float radius = _characterController.radius + PassThroughMargin;
        int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, s_passThroughBuffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider other = s_passThroughBuffer[i];

            if (CombatHit.IsOwn(other, transform)) continue;             // 자기 몸
            if (other.GetComponentInParent<IDamageable>() == null) continue; // 적이 아니면 (벽·바닥) 막힌다

            Physics.IgnoreCollision(_characterController, other, true);
            _ignoredColliders.Add(other);
        }
    }

    // 꺼 둔 적과의 충돌을 되돌린다 (돌진이 끝날 때, 스킬이 끝나거나 끊길 때)
    public void StopPassThrough()
    {
        for (int i = 0; i < _ignoredColliders.Count; i++)
        {
            Collider other = _ignoredColliders[i];

            if (other != null) Physics.IgnoreCollision(_characterController, other, false); // 그새 없어진 적은 건너뛴다
        }

        _ignoredColliders.Clear();
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void UpdateMovementState()
    {
        if (_isGrounded) CurrentState = MovementState.Grounded;
        else if (_verticalVelocity > 0f) CurrentState = MovementState.Rising;
        else CurrentState = MovementState.Falling;
    }
}
