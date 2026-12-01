using UnityEngine;

[DefaultExecutionOrder(PlayerAExecutionOrder.Rotation)]
public class PlayerARotation : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerAMove _playerMove;
    [SerializeField] private PlayerALook _playerLook;
    [SerializeField] private PlayerInputHandler _inputHandler;

    private bool _skillRotationRequested;

    private void Awake()
    {
        if (_playerMove == null || _playerLook == null || _inputHandler == null)
        {
            Debug.LogError(
                "PlayerARotation에 PlayerAMove, PlayerALook, PlayerInputHandler를 연결해주세요.",
                this);

            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_inputHandler != null)
            _inputHandler.SkillPressed += RequestSkillRotation;
    }

    private void OnDisable()
    {
        if (_inputHandler != null)
            _inputHandler.SkillPressed -= RequestSkillRotation;
    }

    private void Update()
    {
        // 행동(대시, 공격)이 이동을 넘겨받았으면 일반 회전 규칙은 쓰지 않는다
        if (_playerMove.Control.IsActive)
        {
            ApplyControlFacing();
            return;
        }

        if (!TryGetTargetDirection(out Vector3 targetDirection))
            return;

        Quaternion targetRotation =
            Quaternion.LookRotation(targetDirection, Vector3.up);

        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            targetRotation,
            PlayerAStat.Locomotion.RotationSpeed * PlayerTime.DeltaTime);

        if (_skillRotationRequested &&
            Quaternion.Angle(transform.rotation, targetRotation) < 1f)
        {
            _skillRotationRequested = false;
        }
    }

    // 행동이 정한 방향으로 회전한다. TurnSpeed가 0이면 즉시, 아니면 그 속도(도/초)로. 몸을 돌리지 않는 행동(전투 대시)은 그대로 둔다
    private void ApplyControlFacing()
    {
        _skillRotationRequested = false;

        PlayerAMoveControl control = _playerMove.Control;

        if (!control.RotateBody || control.Facing.sqrMagnitude < 0.001f)
            return;

        Quaternion wanted = Quaternion.LookRotation(control.Facing, Vector3.up);

        transform.rotation = control.TurnSpeed > 0f
            ? Quaternion.RotateTowards(transform.rotation, wanted, control.TurnSpeed * PlayerTime.DeltaTime)
            : wanted;
    }

    // 이동 입력이 있으면 그 방향, 없으면 스킬 회전 요청이 있을 때만 바라보는 방향
    private bool TryGetTargetDirection(out Vector3 direction)
    {
        Vector3 input = Vector3.ProjectOnPlane(_playerMove.InputDirection, Vector3.up);

        if (input.sqrMagnitude > 0.001f)
        {
            _skillRotationRequested = false; // 이동 입력이 스킬 회전보다 우선한다
            direction = input.normalized;
            return true;
        }

        if (_skillRotationRequested)
        {
            direction = Vector3.ProjectOnPlane(_playerLook.LookDirection, Vector3.up);

            if (direction.sqrMagnitude >= 0.001f)
            {
                direction.Normalize();
                return true;
            }
        }

        direction = Vector3.zero;
        return false;
    }

    private void RequestSkillRotation()
    {
        _skillRotationRequested = true;
    }
}
