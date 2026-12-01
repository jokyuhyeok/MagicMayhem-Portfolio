using UnityEngine;

// 패링에 성공하면 숄더뷰 카메라를 플레이어가 바라보는 방향으로 돌리며 앞으로 당겨 확대했다가, 거리만 원래대로 되돌린다.
//   각도: 확대하는 동안은 PlayerALook에 덧붙는 시점 보정으로 돌리고, 확대가 끝나는 순간 그 각도를 시점 값으로 넘긴다.
//         그래서 돌아올 때는 맞춘 각도를 그대로 유지하고, 그 뒤로는 사용자가 자유롭게 시점을 돌릴 수 있다.
//   확대: 카메라를 시선 방향으로 당기는 거리(Dolly)로 준다. GameFeelCameraExtension이 카메라 계산 마지막 단계에서 더하므로
//         숄더뷰 구도(어깨 오프셋, 벽 회피, 속도에 따른 거리)는 그대로 유지된다.
//   진행: 들어갈 때 OutCubic, 유지, 돌아올 때 InOutCubic. 슬로·히트스톱 중에도 일정하게 흐르도록 실제 시간으로 진행한다.
// PlayerAParry와 같은 캐릭터에 붙인다. 시점 보정이 같은 프레임에 피벗에 반영되도록 PlayerALook보다 먼저 실행한다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Look - 5)]
public class PlayerAParryCameraFocus : MonoBehaviour
{
    [Header("References")]
    [Tooltip("비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerAParry _parry;
    [Tooltip("비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerALook _look;

    [Header("Timing (실제 시간, 초)")]
    [Tooltip("확대하며 시선을 맞추는 시간. OutCubic으로 빠르게 들어가 부드럽게 멈춘다")]
    [SerializeField, Min(0f)] private float _zoomInTime = 0.3f;
    [Tooltip("확대한 채 머무는 시간")]
    [SerializeField, Min(0f)] private float _holdTime = 0.3f;
    [Tooltip("원래 거리로 돌아오는 시간. 각도는 맞춘 그대로 둔다. InOutCubic으로 천천히 출발해 천천히 멈춘다")]
    [SerializeField, Min(0f)] private float _zoomOutTime = 0.5f;

    [Header("Framing")]
    [Tooltip("카메라를 시선 방향으로 당기는 거리(m). 숄더뷰 거리(7m)보다 충분히 작게 둔다")]
    [SerializeField, Min(0f)] private float _dollyDistance = 4.5f;
    [Tooltip("확대했을 때의 카메라 위아래 각도(도, + 아래). 플레이어 시선과 거의 같은 높이에서 살짝 내려다본다")]
    [SerializeField] private float _targetPitch = 8f;
    [Tooltip("플레이어 시선 방향에서 카메라가 옆으로 도는 각도(도, 음수 = 카메라가 플레이어 오른쪽에서 왼쪽 앞을 본다). 플레이어와 적이 함께 보이게 한다")]
    [SerializeField] private float _yawOffset = -35f;
    [Tooltip("플레이어가 바라보는 방향으로 시선을 맞추는 정도. 1이면 완전히 맞춘다")]
    [SerializeField, Range(0f, 1f)] private float _alignWeight = 1f;

    [Header("교체 패링 구도")]
    [Tooltip("교체 패링으로 등장해 막는 순간 카메라를 당기는 거리(m). 0이면 확대하지 않는다")]
    [SerializeField, Min(0f)] private float _assistDollyDistance = 5.5f;
    [Tooltip("교체 패링: 확대하며 들어가는 시간. 막는 순간에 맞춰 빠르게 붙는다")]
    [SerializeField, Min(0.01f)] private float _assistZoomInTime = 0.12f;
    [Tooltip("교체 패링: 플레이어 시선에서 카메라가 옆으로 도는 각도(도). 평소 구도에서 크게 벗어나지 않게 작게 둔다")]
    [SerializeField] private float _assistYawOffset = -15f;
    [Tooltip("교체 패링: 확대했을 때의 카메라 위아래 각도(도, + 아래). 음수면 올려다본다")]
    [SerializeField] private float _assistPitch = -4f;
    [Tooltip("교체 패링: 확대한 채 머무는 시간")]
    [SerializeField, Min(0f)] private float _assistHoldTime = 0.5f;

    // 지금 카메라를 시선 방향으로 당기는 거리(m). GameFeelCameraExtension이 읽는다
    public static float Dolly { get; private set; }

    private bool _playing;
    private float _elapsed;
    private float _targetYaw;
    private bool _angleCommitted;   // 맞춘 각도를 시점 값으로 넘겼는지 (확대가 끝난 뒤)

    // 이번 패링에 쓰는 구도 (직접 패링 / 교체 패링에 따라 정해진다)
    private float _activeDolly;
    private float _activeYawOffset;
    private float _activePitch;
    private float _activeHold;
    private float _activeZoomIn;

    private float TotalTime => _activeZoomIn + _activeHold + _zoomOutTime;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 비운다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Dolly = 0f;

    private void Awake()
    {
        if (_parry == null)
            _parry = transform.root.GetComponentInChildren<PlayerAParry>(true);

        if (_look == null)
            _look = transform.root.GetComponentInChildren<PlayerALook>(true);

        if (_parry == null || _look == null)
        {
            Debug.LogError("PlayerAParryCameraFocus에 PlayerAParry, PlayerALook을 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_parry != null)
            _parry.ParryStarted += OnParryStarted;
    }

    private void OnDisable()
    {
        if (_parry != null)
            _parry.ParryStarted -= OnParryStarted;

        Stop();
    }

    // 패링 순간 플레이어가 바라보던 수평 방향을 목표로 고정한다 (패링 모션 중 몸이 돌아도 카메라가 흔들리지 않게)
    private void OnParryStarted(ParrySignal signal, ParryInput input)
    {
        // 교체 지원 패링은 평소 구도에서 크게 벗어나지 않게 따로 잡는다 (살짝 올려다보며 가까이 당긴다)
        bool assist = _parry.IsAssistParry;

        if (assist && _assistDollyDistance <= 0f)
            return;

        _activeDolly = assist ? _assistDollyDistance : _dollyDistance;
        _activeYawOffset = assist ? _assistYawOffset : _yawOffset;
        _activePitch = assist ? _assistPitch : _targetPitch;
        _activeHold = assist ? _assistHoldTime : _holdTime;
        _activeZoomIn = assist ? _assistZoomInTime : _zoomInTime;

        Vector3 forward = _parry.transform.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
            forward = _look.LookDirection;

        _targetYaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg + _activeYawOffset;
        _elapsed = 0f;
        _angleCommitted = false;
        _playing = true;
    }

    private void Update()
    {
        if (!_playing)
            return;

        _elapsed += Time.unscaledDeltaTime;

        if (_elapsed >= TotalTime)
        {
            Stop();
            return;
        }

        float weight = EvaluateWeight(_elapsed);

        if (!_angleCommitted)
        {
            // 확대하는 동안: 지금 시점과 목표의 차이를 확대 정도만큼 덧붙인다 (사용자가 시점을 돌려도 목표로 모인다)
            float align = (_elapsed >= _activeZoomIn ? 1f : weight) * _alignWeight;
            float yawOffset = Mathf.DeltaAngle(_look.Yaw, _targetYaw) * align;
            float pitchOffset = (_activePitch - _look.Pitch) * align;

            if (_elapsed >= _activeZoomIn)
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

        Dolly = _activeDolly * weight;
    }

    // 0 → 1(유지) → 0. 들어갈 때 OutCubic, 돌아올 때 InOutCubic
    private float EvaluateWeight(float time)
    {
        if (time < _activeZoomIn)
            return OutCubic(time / _activeZoomIn);

        time -= _activeZoomIn;

        if (time < _activeHold)
            return 1f;

        time -= _activeHold;
        return _zoomOutTime <= 0f ? 0f : 1f - InOutCubic(Mathf.Clamp01(time / _zoomOutTime));
    }

    private void Stop()
    {
        if (!_playing)
            return;

        _playing = false;
        Dolly = 0f;

        // 확대 도중에 끊기면 덧붙이던 보정만 거둔다 (아직 넘기지 않은 각도는 원래 시점으로 돌아간다)
        if (_look != null)
            _look.SetViewOffset(0f, 0f);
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
