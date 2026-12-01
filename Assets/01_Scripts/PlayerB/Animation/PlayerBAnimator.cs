using UnityEngine;

// B의 Animator를 다루는 유일한 창구
//
// 이동 모션: 매 프레임 이동 상태(속도, 땅, 수직 속도)를 Animator 파라미터로 넘긴다 (읽기만 한다)
// 행동 모션: 공격·스킬이 PlayAction으로 상태를 직접 재생하고, 끝나면 PlayLocomotion으로 돌아온다
// 조각 모션(일반 공격·스킬): PlayClip으로 클립만 넘기면 공용 상태 ActionSlot_0~2에 바꿔 끼워 재생한다 (11/25)
//   → 새 모션을 넣을 때 Animator 파일을 고치지 않아도 된다 (여러 사람이 동시에 작업해도 Animator 충돌이 없다)
//   → 3칸을 돌려 쓰므로 섞이는 중인(앞) 상태의 클립은 바뀌지 않는다
// 스킬이 월드 시간을 멈춘 동안에는 Animator를 실제 시간으로 돌린다 (B만 움직이게)
// 2단 점프: Motor가 공중 점프를 낸 순간 AirJump 상태를 회전 직전(AirJumpStartTime)부터 재생한다. 끝나면 Animator 화살표가 Air(낙하)로, 땅에 닿으면 Locomotion으로 넘긴다
public class PlayerBAnimator : MonoBehaviour
{
    private const float AirJumpBlendTime = 0.08f; // 2단 점프 모션으로 섞는 시간(초)
    private const float AirJumpStartTime = 0.2f;  // 2단 점프 모션을 이 시각(초)부터 재생한다 (PlayerB_AirJump는 처음 0.21초 동안 돌지 않아서, A처럼 바로 돌게 건너뛴다)

    // Animator 파라미터·상태 이름 (문자열 대신 숫자로 한 번만 바꿔 둔다)
    private static readonly int s_speedHash = Animator.StringToHash("Speed");
    private static readonly int s_groundedHash = Animator.StringToHash("Grounded");
    private static readonly int s_verticalSpeedHash = Animator.StringToHash("VerticalSpeed");
    private static readonly int s_actionSpeedHash = Animator.StringToHash("ActionSpeed");
    private static readonly int s_locomotionHash = Animator.StringToHash("Locomotion");
    private static readonly int s_airJumpHash = Animator.StringToHash("AirJump");

    private const int ActionSlotCount = 3;             // 공용 조각 상태 수 (ActionSlot_0~2)
    private const string ActionSlotClipPrefix = "PlayerB_ActionSlot_"; // 공용 상태에 들어 있는 자리 클립 이름
    private static readonly int[] s_actionSlotHashes =
    {
        Animator.StringToHash("ActionSlot_0"), Animator.StringToHash("ActionSlot_1"), Animator.StringToHash("ActionSlot_2")
    };

    [Header("References")]
    [SerializeField] private PlayerBMove _playerMove;
    [SerializeField] private PlayerBMotor _playerMotor;
    [SerializeField] private Animator _animator; // 비어 있으면 자식(Model)에서 찾는다

    [Header("Settings")]
    [SerializeField] private float _speedDampTime = 0.1f; // Speed 값이 목표를 따라가는 시간 (달리기 모션 전환을 부드럽게)

    private AnimatorOverrideController _overrides;                       // 공용 상태의 클립을 바꿔 끼우는 덮개 (없으면 PlayClip이 상태 이름으로 재생)
    private readonly AnimationClip[] _slotClips = new AnimationClip[ActionSlotCount]; // 각 공용 상태의 자리 클립
    private int _actionSlot = -1;                                         // 마지막으로 쓴 공용 상태 번호

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_playerMove == null) _playerMove = GetComponent<PlayerBMove>();
        if (_playerMotor == null) _playerMotor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponentInChildren<Animator>();

        if (_playerMove == null || _playerMotor == null || _animator == null)
        {
            Debug.LogError("PlayerBAnimator의 PlayerBMove, PlayerBMotor, Animator를 연결해주세요.", this);
            enabled = false;
            return;
        }

        SetupActionSlots();
    }

    private void OnEnable()
    {
        if (_playerMotor != null) _playerMotor.AirJumped += HandleAirJumped;
    }

    private void OnDisable()
    {
        if (_playerMotor != null) _playerMotor.AirJumped -= HandleAirJumped;
    }

    // 시간 멈춤 중이면 실제 시간으로 재생한다
    // Animator는 Update 다음에 움직이므로 여기서 바꾸면 같은 프레임부터 적용된다
    private void Update()
    {
        AnimatorUpdateMode mode = PlayerTime.IsExempt ? AnimatorUpdateMode.UnscaledTime : AnimatorUpdateMode.Normal;

        if (_animator.updateMode != mode)
        {
            _animator.updateMode = mode;
        }
    }

    // 이동 스크립트들이 이번 프레임 일을 마친 뒤 결과를 넘긴다
    private void LateUpdate()
    {
        // Speed: 0 = 멈춤, 1 = 최대 속도
        float maxSpeed = Mathf.Max(0.01f, PlayerBStat.Locomotion.MoveSpeed);
        float speed = Mathf.Clamp01(_playerMove.HorizontalVelocity.magnitude / maxSpeed);

        _animator.SetFloat(s_speedHash, speed, _speedDampTime, PlayerTime.DeltaTime);
        _animator.SetBool(s_groundedHash, _playerMotor.IsGroundedStable);
        _animator.SetFloat(s_verticalSpeedHash, _playerMotor.VerticalVelocity);
    }

    // --------------------- 행동이 부르는 함수 --------------------------------------------

    // 행동 상태를 이름으로 바로 재생한다
    // blendTime   = 앞 모션과 섞는 시간(초)
    // startSeconds = 클립의 몇 초 지점부터 재생할지 (0 = 처음부터)
    // speed       = 재생 속도 배율. 행동 상태들은 ActionSpeed 파라미터를 Speed Multiplier로 쓴다
    public void PlayAction(string stateName, float blendTime, float startSeconds, float speed)
    {
        _animator.SetFloat(s_actionSpeedHash, speed);

        // Unity는 시작 지점에도 재생 속도를 곱하므로 미리 나눠서 넘긴다
        _animator.CrossFadeInFixedTime(stateName, blendTime, 0, startSeconds / speed);
    }

    // 조각 모션: 클립을 다음 공용 상태에 끼워 재생한다. 공용 상태가 없으면(옛 Animator) 상태 이름으로 재생한다
    public void PlayClip(AnimationClip clip, string fallbackState, float blendTime, float startSeconds, float speed)
    {
        if (_overrides == null || clip == null)
        {
            PlayAction(fallbackState, blendTime, startSeconds, speed);
            return;
        }

        _actionSlot = (_actionSlot + 1) % ActionSlotCount;
        _overrides[_slotClips[_actionSlot]] = clip;

        _animator.SetFloat(s_actionSpeedHash, speed);
        _animator.CrossFadeInFixedTime(s_actionSlotHashes[_actionSlot], blendTime, 0, startSeconds / speed);
    }

    // 기본 레이어에 이 이름의 상태가 있는가 (없는 상태를 재생하면 경고가 나므로 먼저 확인한다)
    public bool HasState(string stateName)
    {
        return !string.IsNullOrEmpty(stateName) && _animator.HasState(0, Animator.StringToHash(stateName));
    }

    // 재생 중인 행동 모션의 속도만 바꾼다 (조각 끝 자세 유지: 0 = 멈춤, 작을수록 느리게). 다음 PlayAction이 속도를 다시 정한다
    public void SetActionSpeed(float speed)
    {
        _animator.SetFloat(s_actionSpeedHash, speed);
    }

    // 행동이 끝나 이동 모션으로 돌아간다 (공중이면 Animator 화살표가 Air로 넘긴다)
    public void PlayLocomotion(float blendTime)
    {
        _animator.CrossFadeInFixedTime(s_locomotionHash, blendTime);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 공용 상태 3개의 자리 클립을 찾고 덮개를 씌운다. 하나라도 없으면 쓰지 않는다 (상태 이름 재생으로 동작)
    private void SetupActionSlots()
    {
        RuntimeAnimatorController controller = _animator.runtimeAnimatorController;

        if (controller == null) return;

        AnimationClip[] clips = controller.animationClips;

        for (int i = 0; i < ActionSlotCount; i++)
        {
            string name = ActionSlotClipPrefix + i;

            for (int k = 0; k < clips.Length; k++)
            {
                if (clips[k] != null && clips[k].name == name) _slotClips[i] = clips[k];
            }

            if (_slotClips[i] == null || !_animator.HasState(0, s_actionSlotHashes[i])) return;
        }

        _overrides = new AnimatorOverrideController(controller);
        _animator.runtimeAnimatorController = _overrides;
    }

    // 2단 점프가 나간 순간: 전용 모션 (상태가 없으면 그대로 둔다)
    private void HandleAirJumped()
    {
        if (!_animator.HasState(0, s_airJumpHash)) return;

        _animator.CrossFadeInFixedTime(s_airJumpHash, AirJumpBlendTime, 0, AirJumpStartTime);
    }
}
