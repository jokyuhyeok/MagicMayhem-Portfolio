using UnityEngine;

// 일반 공격 패링에 성공하면 숄더뷰 카메라를 B가 바라보는 방향으로 돌리며 앞으로 당겨 확대했다가, 거리만 원래대로 되돌린다.
// A의 PlayerAParryCameraFocus와 같은 규칙·같은 값이다 (A와 B의 패링 연출을 맞춘다)
//   각도: 확대하는 동안은 PlayerBLook에 덧붙는 시점 보정으로 돌리고, 확대가 끝나는 순간 그 각도를 시점 값으로 넘긴다
//   확대: 카메라를 시선 방향으로 당기는 거리(Dolly). GameFeelCameraExtension이 카메라 계산 마지막 단계에서 더한다
//   진행: 들어갈 때 OutCubic, 유지, 돌아올 때 InOutCubic. 슬로·히트스톱 중에도 일정하게 흐르도록 실제 시간으로 진행한다
// PlayerBParry와 같은 캐릭터에 붙인다. 시점 보정이 같은 프레임에 피벗에 반영되도록 PlayerBLook보다 먼저 실행한다
[DefaultExecutionOrder(PlayerBExecutionOrder.Look - 5)]
public class PlayerBParryCameraFocus : MonoBehaviour
{
    [Header("References")]
    [Tooltip("비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerBParry _parry;
    [Tooltip("비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerBLook _look;

    [Header("Timing (실제 시간, 초)")]
    [SerializeField, Min(0.01f)] private float _zoomInTime = 0.3f;
    [SerializeField, Min(0f)] private float _holdTime = 0.5f;
    [SerializeField, Min(0f)] private float _zoomOutTime = 0.5f;

    [Header("Framing (A와 같은 값)")]
    [Tooltip("카메라를 시선 방향으로 당기는 거리(m)")]
    [SerializeField, Min(0f)] private float _dollyDistance = 3.5f;
    [Tooltip("벽에 막혀 카메라가 이미 가까울 때도 B에서 이 거리보다 가까워지지 않게 한다(m)")]
    [SerializeField, Min(0f)] private float _minDistance = 3.5f;
    [Tooltip("확대했을 때의 카메라 위아래 각도(도, + 아래, 음수면 올려다본다)")]
    [SerializeField] private float _targetPitch = -10f;
    [Tooltip("플레이어 시선에서 카메라가 옆으로 도는 각도(도). 플레이어와 적이 함께 보이게 한다")]
    [SerializeField] private float _yawOffset = -35f;
    [SerializeField, Range(0f, 1f)] private float _alignWeight = 1f;

    // 지금 B 패링 카메라가 시선 방향으로 당기는 거리(m). GameFeelCameraExtension이 읽는다
    public static float Dolly { get; private set; }

    // 지금 B 패링 카메라가 지키는 최소 거리(m). GameFeelCameraExtension이 읽는다
    public static float MinDistance { get; private set; }

    private bool _playing;
    private float _elapsed;
    private float _targetYaw;
    private bool _angleCommitted;

    private float TotalTime => _zoomInTime + _holdTime + _zoomOutTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Dolly = 0f;
        MinDistance = 0f;
    }

    private void Awake()
    {
        if (_parry == null) _parry = transform.root.GetComponentInChildren<PlayerBParry>(true);
        if (_look == null) _look = transform.root.GetComponentInChildren<PlayerBLook>(true);

        if (_parry == null || _look == null)
        {
            Debug.LogError("PlayerBParryCameraFocus에 PlayerBParry, PlayerBLook을 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_parry != null) _parry.Parried += OnParried;
    }

    private void OnDisable()
    {
        if (_parry != null) _parry.Parried -= OnParried;

        Stop();
    }

    // 패링 순간 B가 바라보던 수평 방향을 목표로 고정한다 (패링 모션 중 몸이 돌아도 카메라가 흔들리지 않게)
    private void OnParried(ParrySignal signal)
    {
        Vector3 forward = _parry.transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
            forward = Quaternion.Euler(0f, _look.Yaw, 0f) * Vector3.forward;

        _targetYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg + _yawOffset;
        _elapsed = 0f;
        _angleCommitted = false;
        _playing = true;
    }

    private void Update()
    {
        if (!_playing) return;

        _elapsed += Time.unscaledDeltaTime;

        if (_elapsed >= TotalTime)
        {
            Stop();
            return;
        }

        float weight = EvaluateWeight(_elapsed);

        if (!_angleCommitted)
        {
            float align = (_elapsed >= _zoomInTime ? 1f : weight) * _alignWeight;
            float yawOffset = Mathf.DeltaAngle(_look.Yaw, _targetYaw) * align;
            float pitchOffset = (_targetPitch - _look.Pitch) * align;

            if (_elapsed >= _zoomInTime)
            {
                // 확대가 끝나는 순간 맞춘 각도를 시점 값으로 넘긴다. 이후 돌아올 때는 거리만 원래대로 돌아오고 각도는 유지된다
                _look.SetView(_look.Yaw + yawOffset, _look.Pitch + pitchOffset);
                _look.SetViewOffset(0f, 0f);
                _angleCommitted = true;
            }
            else
            {
                _look.SetViewOffset(yawOffset, pitchOffset);
            }
        }

        Dolly = _dollyDistance * weight;
        MinDistance = _minDistance;
    }

    // 0 → 1(유지) → 0. 들어갈 때 OutCubic, 돌아올 때 InOutCubic
    private float EvaluateWeight(float time)
    {
        if (time < _zoomInTime) return OutCubic(time / _zoomInTime);

        time -= _zoomInTime;

        if (time < _holdTime) return 1f;

        time -= _holdTime;
        return _zoomOutTime <= 0f ? 0f : 1f - InOutCubic(Mathf.Clamp01(time / _zoomOutTime));
    }

    private void Stop()
    {
        if (!_playing) return;

        _playing = false;
        Dolly = 0f;
        MinDistance = 0f;

        if (_look != null) _look.SetViewOffset(0f, 0f);
    }

    private static float OutCubic(float x)
    {
        float inverse = 1f - x;
        return 1f - inverse * inverse * inverse;
    }

    private static float InOutCubic(float x)
    {
        return x < 0.5f ? 4f * x * x * x : 1f - Mathf.Pow(-2f * x + 2f, 3f) / 2f;
    }
}
