using UnityEngine;

// B의 이동 "방향"을 만든다 (실제로 움직이지는 않는다)
// WASD 입력을 카메라 기준 월드 방향으로 바꾼다
//
// 이 값을 읽는 곳: PlayerBMotor(이동), PlayerBRotation(몸 회전), PlayerBAnimator(달리기 모션), 공격·스킬(시작 방향)
// 입력이 잠겨 있으면 InputHandler가 (0, 0)을 주므로 방향도 0이 된다
// 잠겨 있어도 방향이 필요한 행동(회피)은 ActionInputDirection을 읽는다
[DefaultExecutionOrder(PlayerBExecutionOrder.Move)]
public class PlayerBMove : MonoBehaviour
{
    private const float MoveInputThreshold = 0.1f; // 이보다 작은 입력은 무시 (스틱 떨림)

    [Header("References")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [SerializeField] private Transform _cameraTransform; // 비어 있으면 Main Camera를 쓴다

    // 카메라 기준 이동 방향 (높이 0, 크기 0~1)
    public Vector3 InputDirection { get; private set; }

    // 이동 입력이 있는가
    public bool HasMoveInput => InputDirection.sqrMagnitude > MoveInputThreshold * MoveInputThreshold;

    // 잠깐 붙는 이동 속도 배율 (극한 회피 유효 시간 등. 1 = 그대로). 증강 배율과 따로 곱한다
    public float SpeedMultiplier { get; set; } = 1f;

    // 이번 프레임 수평 속도 (방향 x 이동 속도)
    public Vector3 HorizontalVelocity => InputDirection * CommonStatManager.Apply(CommonStat.MoveSpeed, PlayerBStat.Locomotion.MoveSpeed) * SpeedMultiplier;

    // 행동 잠금(공격 중 등)과 상관없이 누르고 있는 방향 (회피 방향을 정할 때)
    public Vector3 ActionInputDirection => ToWorldDirection(_inputHandler.ActionMoveInput);

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_cameraTransform == null && Camera.main != null) _cameraTransform = Camera.main.transform;

        if (_inputHandler == null)
        {
            Debug.LogError("PlayerBMove에 PlayerBInputHandler가 연결되지 않았습니다.", this);
            enabled = false;
        }
    }

    // 꺼질 때 마지막 방향이 남아 계속 가지 않게 지운다
    private void OnDisable()
    {
        InputDirection = Vector3.zero;
    }

    private void Update()
    {
        InputDirection = ToWorldDirection(_inputHandler.MoveInput);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // WASD 입력을 카메라 기준 월드 방향으로 바꾼다 (높이 0, 크기 0~1)
    private Vector3 ToWorldDirection(Vector2 rawInput)
    {
        // 1. 입력 (대각선이 더 빠르지 않게 길이 1로 자른다)
        Vector2 input = Vector2.ClampMagnitude(rawInput, 1f);

        // 2. 기준 방향: 카메라가 있으면 카메라, 없으면 B 자신
        Transform reference = _cameraTransform != null ? _cameraTransform : transform;

        // 3. 카메라의 위아래 기울기를 뺀다 (내려다보는 카메라라도 땅과 평행하게 움직이게)
        Vector3 forward = Vector3.ProjectOnPlane(reference.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(reference.right, Vector3.up).normalized;

        // 4. W/S = 앞뒤, A/D = 좌우
        return forward * input.y + right * input.x;
    }
}
