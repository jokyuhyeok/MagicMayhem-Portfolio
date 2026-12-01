using UnityEngine;

[DefaultExecutionOrder(PlayerAExecutionOrder.Look)]
public class PlayerALook : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerInputHandler _inputHandler;
    [SerializeField] private Transform _yawPivot;
    [SerializeField] private Transform _pitchPivot;
    [Tooltip("휠클릭으로 잡은 락온 타겟을 카메라가 따라가게 할 때 읽는다. 비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerATarget _target;

    [Header("Smoothing")]
    [SerializeField, Tooltip("시점이 입력을 따라가는 시간(초). 0이면 입력이 바로 반영되고, 클수록 부드럽고 묵직하다")] private float _smoothTime = 0.04f;

    public Vector3 LookDirection { get; private set; }

    // 카메라가 바라보는 방향의 각도(도). Yaw는 월드 기준 좌우, Pitch는 아래를 볼 때 +, 위를 볼 때 -
    public float Yaw => _yaw;
    public float Pitch => _pitch;

    private float _yaw;
    private float _pitch;
    private float _viewYaw; // 실제 카메라 피벗에 적용 중인 각도 (입력 각도를 부드럽게 따라간다)
    private float _viewPitch;

    // 연출이 잠깐 덧붙이는 시점 보정(도). 시점 값(_yaw, _pitch)은 그대로 두고 피벗에만 더하므로, 0으로 돌리면 원래 시점이 그대로 남는다
    private float _yawOffset;
    private float _pitchOffset;

    private void Awake()
    {
        if (_inputHandler == null || _yawPivot == null || _pitchPivot == null)
        {
            Debug.LogError(
                "PlayerALook의 InputHandler, YawPivot, PitchPivot을 연결해주세요.",
                this);

            enabled = false;
            return;
        }

        _yaw = _yawPivot.eulerAngles.y;
        _pitch = _pitchPivot.localEulerAngles.x;

        if (_pitch > 180f)
            _pitch -= 360f;

        _viewYaw = _yaw;
        _viewPitch = _pitch;

        if (_target == null)
            _target = transform.root.GetComponentInChildren<PlayerATarget>(true);
    }

    // 다른 캐릭터에게서 시점을 이어받는다 (캐릭터 교체용). 입력 없이 바로 피벗에 반영한다
    public void SetView(float yaw, float pitch)
    {
        _yaw = yaw;
        _pitch = Mathf.Clamp(pitch, PlayerAStat.Locomotion.MinPitch, PlayerAStat.Locomotion.MaxPitch);
        _viewYaw = _yaw;
        _viewPitch = _pitch;

        if (_yawPivot == null || _pitchPivot == null)
            return;

        ApplyPivots();
    }

    // 연출용 시점 보정을 정한다 (패링 카메라 등). 0, 0이면 보정 없음
    public void SetViewOffset(float yaw, float pitch)
    {
        _yawOffset = yaw;
        _pitchOffset = pitch;
    }

    private void ApplyPivots()
    {
        float pitch = Mathf.Clamp(_viewPitch + _pitchOffset, PlayerAStat.Locomotion.MinPitch, PlayerAStat.Locomotion.MaxPitch);
        _yawPivot.rotation = Quaternion.Euler(0f, _viewYaw + _yawOffset, 0f);
        _pitchPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    // 휠클릭으로 잡은 락온 타겟 쪽으로 시점을 돌린다. 따라갔으면 true (이 프레임에는 시점 입력을 쓰지 않는다).
    // 공격이나 스킬이 자동으로 잡은 락온에서는 따라가지 않는다
    private bool FollowLockTarget()
    {
        if (_target == null || !_target.IsManualLock || !_target.HasTarget)
            return false;

        Vector3 toTarget = _target.CurrentAimPosition - _pitchPivot.position;

        // 타겟이 피벗과 거의 겹치면 방향을 정할 수 없으므로 지금 시점을 유지한다
        if (toTarget.sqrMagnitude < 0.01f)
            return true;

        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
        float targetPitch = -Mathf.Asin(Mathf.Clamp(toTarget.normalized.y, -1f, 1f)) * Mathf.Rad2Deg
            + PlayerAStat.Targeting.LockCameraPitchOffset;

        // 높은 타겟(큰 보스의 가슴 등)을 정면으로 올려다보면 3인칭 카메라가 캐릭터 뒤 아래로 내려가므로, 위를 보는 각도를 제한한다
        targetPitch = Mathf.Max(targetPitch, PlayerAStat.Targeting.LockCameraMinPitch);

        // 따라잡는 시간이 0이면 바로 붙고, 크면 서서히 따라간다 (시간이 멈춘 프레임에는 움직이지 않는다)
        float followTime = PlayerAStat.Targeting.LockCameraFollowTime;
        float blend = followTime <= 0f ? 1f : 1f - Mathf.Exp(-PlayerTime.DeltaTime / followTime);

        _yaw = Mathf.LerpAngle(_yaw, targetYaw, blend);
        _pitch = Mathf.LerpAngle(_pitch, targetPitch, blend);

        return true;
    }

    private void Update()
    {
        // 수동 락온 중에는 카메라가 타겟을 보고, 그동안 시점 입력은 받지 않는다
        Vector2 lookInput = FollowLockTarget() ? Vector2.zero : _inputHandler.LookInput;

        // 마우스 델타는 프레임 이동량, 스틱 입력은 초당 회전량으로 처리
        // 마우스 감도는 설정 창(GameSettings)에서 바꾼다
        float inputDeltaTime = _inputHandler.LookInputFromMouse
            ? GameSettings.MouseSensitivity
            : PlayerTime.DeltaTime;

        _yaw += lookInput.x * inputDeltaTime;
        _pitch += lookInput.y * inputDeltaTime;
        _pitch = Mathf.Clamp(_pitch, PlayerAStat.Locomotion.MinPitch, PlayerAStat.Locomotion.MaxPitch);

        // 입력 각도를 짧게 따라가게 해서 시점 회전이 뚝뚝 끊기지 않게 한다. 히트스톱 중에도 반응하도록 실제 시간을 쓴다
        float smoothBlend = _smoothTime <= 0f ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime / _smoothTime);
        _viewYaw = Mathf.LerpAngle(_viewYaw, _yaw, smoothBlend);
        _viewPitch = Mathf.Lerp(_viewPitch, _pitch, smoothBlend);

        ApplyPivots();

        LookDirection =
            Vector3.ProjectOnPlane(_yawPivot.forward, Vector3.up).normalized;
    }
}
