using UnityEngine;

// 마우스(스틱)로 카메라 기준점을 돌린다
// Yaw 피벗 = 좌우, Pitch 피벗 = 위아래. 카메라 자체는 Cinemachine이 Pitch 피벗을 따라간다
// 입력이 잠겨 있으면 InputHandler가 (0, 0)을 주므로 돌지 않는다
// 적 고정 중: 좌우가 고정 대상 쪽으로 부드럽게 돈다. 마우스를 움직이면 잠깐(ResumeDelay) 마우스가 우선
[DefaultExecutionOrder(PlayerBExecutionOrder.Look)]
public class PlayerBLook : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [SerializeField] private Transform _yawPivot;   // 좌우로 도는 피벗
    [SerializeField] private Transform _pitchPivot; // 위아래로 도는 피벗 (Yaw 피벗의 자식)
    [SerializeField] private PlayerBLockOn _lockOn; // 적 고정. 비어 있으면 카메라가 적을 따라가지 않는다

    private float _yaw;          // 월드 기준 좌우 각도
    private float _pitch;        // 위아래 각도 (아래 +, 위 -)
    private float _manualTimer;  // 0보다 크면 마우스가 우선 (고정 카메라가 따라가지 않는다)

    // 연출이 잠깐 덧붙이는 시점 보정(도). 시점 값(_yaw, _pitch)은 그대로 두고 피벗에만 더한다
    private float _yawOffset;
    private float _pitchOffset;

    // 지금 시점 각도 (교체 때 다음 캐릭터가 이어받는다)
    public float Yaw => _yaw;
    public float Pitch => _pitch;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_lockOn == null) _lockOn = GetComponent<PlayerBLockOn>();

        if (_inputHandler == null || _yawPivot == null || _pitchPivot == null)
        {
            Debug.LogError("PlayerBLook의 InputHandler, YawPivot, PitchPivot을 연결해주세요.", this);
            enabled = false;
            return;
        }

        // 씬에 놓인 피벗 각도에서 시작한다 (시작하자마자 카메라가 튀지 않게)
        _yaw = _yawPivot.eulerAngles.y;
        _pitch = _pitchPivot.localEulerAngles.x;

        // Unity는 각도를 0~360으로 준다. 위를 보는 -10도가 350도로 오므로 -180~180으로 바꾼다
        if (_pitch > 180f)
        {
            _pitch -= 360f;
        }
    }

    private void Update()
    {
        Vector2 lookInput = _inputHandler.LookInput;

        // 마우스 = 이번 프레임에 움직인 양 → 그대로
        // 스틱 = 기울인 정도 → 시간을 곱해 초당 회전량으로
        float inputScale = _inputHandler.IsLookFromMouse ? GameSettings.MouseSensitivity : PlayerTime.DeltaTime; // 마우스 감도는 설정 창에서

        _yaw += lookInput.x * inputScale;
        _pitch += lookInput.y * inputScale;

        FollowLockOn(lookInput);

        // 위아래는 한계까지만 (머리 위로 넘어가지 않게)
        _pitch = Mathf.Clamp(_pitch, PlayerBStat.Camera.MinPitch, PlayerBStat.Camera.MaxPitch);

        ApplyPivots();
    }

    // --------------------- 교체가 부르는 함수 -------------------------------------------

    // 시점을 바로 이 각도로 맞춘다 (A에서 B로 교체될 때 A가 보던 방향을 그대로 이어받는다)
    public void SetView(float yaw, float pitch)
    {
        _yaw = yaw;
        _pitch = Mathf.Clamp(pitch, PlayerBStat.Camera.MinPitch, PlayerBStat.Camera.MaxPitch);

        if (_yawPivot != null && _pitchPivot != null) ApplyPivots();
    }

    // 연출용 시점 보정을 정한다 (패링 카메라 등). 0, 0이면 보정 없음
    public void SetViewOffset(float yaw, float pitch)
    {
        _yawOffset = yaw;
        _pitchOffset = pitch;
    }

    private void ApplyPivots()
    {
        float pitch = Mathf.Clamp(_pitch + _pitchOffset, PlayerBStat.Camera.MinPitch, PlayerBStat.Camera.MaxPitch);
        _yawPivot.rotation = Quaternion.Euler(0f, _yaw + _yawOffset, 0f);
        _pitchPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    // --------------------- 적 고정 카메라 ----------------------------------------------

    // 고정 중이면 좌우 각도를 고정 대상 쪽으로 조금씩 옮긴다 (위아래는 플레이어에게 맡긴다)
    // 1. 마우스를 움직이면 ResumeDelay 동안 따라가지 않는다 (마우스 우선)
    // 2. 남은 각도의 일정 비율씩 줄인다 → 멀면 빠르게, 가까우면 천천히 멈춘다
    private void FollowLockOn(Vector2 lookInput)
    {
        if (lookInput.sqrMagnitude > 0.0001f) _manualTimer = PlayerBStat.Targeting.CameraResumeDelay;
        else _manualTimer -= PlayerTime.DeltaTime;

        if (_lockOn == null || !_lockOn.HasTarget) return;
        if (_manualTimer > 0f) return;

        Vector3 toTarget = _lockOn.Current.AimPosition - _yawPivot.position;
        toTarget.y = 0f;

        if (toTarget.sqrMagnitude < 0.0001f) return;

        float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;

        // 프레임 속도와 상관없이 같은 빠르기가 되도록 지수 감쇠로 비율을 정한다
        float t = 1f - Mathf.Exp(-PlayerBStat.Targeting.CameraFollowSpeed * PlayerTime.DeltaTime);
        _yaw = Mathf.LerpAngle(_yaw, targetYaw, t);
    }
}
