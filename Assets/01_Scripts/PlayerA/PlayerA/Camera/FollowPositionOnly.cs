using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

// 대상의 위치만 따라가고 회전은 따라가지 않는다.
// 카메라 리그(PlayerCameraRoot)에 붙여서 사용한다.
// 위치는 수평/수직을 따로 부드럽게 따라간다 (지연 시간은 PlayerAStat의 카메라 항목).
// 움직이는 방향으로 카메라 중심이 살짝 앞서 가고(룩어헤드), 빨리 움직이면 카메라가 뒤로 벌어진다.
// CharacterController 이동(Update) 이후, Cinemachine Brain 이전에 실행되도록 순서를 앞당긴다.
[DefaultExecutionOrder(-500)]
public class FollowPositionOnly : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform _target;
    [SerializeField] private Vector3 _offset = new Vector3(0f, 1.5f, 0f);

    public Transform Target
    {
        get => _target;
        set => _target = value;
    }

    // 다른 컴포넌트(PlayerACameraPolish 등)가 전투/락온 상태에 따라 얹는 거리 변화량(m). 기본 거리와 줌에 더해진다
    public float ExternalDistance { get; set; }

    [Header("Mouse Wheel Zoom")]
    [SerializeField, Tooltip("마우스 휠로 카메라 거리를 조절한다 (롤처럼)")] private bool _wheelZoom = true;
    [SerializeField, Tooltip("휠 한 칸에 변하는 거리(m)")] private float _zoomStep = 0.8f;
    [SerializeField, Tooltip("기본 거리에서 가까워질 수 있는 최대량(m)")] private float _zoomInMax = 4f;
    [SerializeField, Tooltip("기본 거리에서 멀어질 수 있는 최대량(m)")] private float _zoomOutMax = 5f;
    [SerializeField, Tooltip("줌이 따라가는 시간(초). 클수록 부드럽다")] private float _zoomSmoothTime = 0.12f;

    private const float VelocitySmoothTime = 0.12f;  // 속도 추정을 매끄럽게 하는 시간
    private const float MaxPlausibleSpeed = 60f;     // 이보다 빠르면 순간이동으로 보고 속도로 치지 않는다

    private Vector3 _followPosition;   // 룩어헤드를 빼고 따라가는 위치
    private Vector3 _lookAhead;
    private Vector3 _lastTargetPosition;
    private Vector3 _velocity;         // 수평 속도 (추정)
    private CinemachineThirdPersonFollow _thirdPerson;
    private float _baseDistance;
    private float _extraDistance;
    private float _zoomTarget;   // 휠로 정한 거리 변화량 (기본 거리 기준, +멀리 / -가까이)
    private float _zoom;         // 실제 적용 중인 값 (부드럽게 따라간다)

    private void Awake()
    {
        if (_target == null)
        {
            Debug.LogError("FollowPositionOnly에 Target이 연결되지 않았습니다.", this);
            enabled = false;
            return;
        }

        _thirdPerson = FindOwnThirdPerson();

        if (_thirdPerson != null)
            _baseDistance = _thirdPerson.CameraDistance;
    }

    // 이 카메라 리그를 따라가는 카메라의 ThirdPersonFollow를 찾는다. 씬에 다른 캐릭터의 카메라가 있어도 엉뚱한 것을 잡지 않는다
    private CinemachineThirdPersonFollow FindOwnThirdPerson()
    {
        CinemachineThirdPersonFollow fallback = null;

        foreach (CinemachineThirdPersonFollow candidate in FindObjectsByType<CinemachineThirdPersonFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            CinemachineCamera vcam = candidate.GetComponent<CinemachineCamera>();

            if (vcam != null && vcam.Follow != null && (vcam.Follow == transform || vcam.Follow.IsChildOf(transform)))
                return candidate;

            if (fallback == null)
                fallback = candidate;
        }

        return fallback;
    }

    private void OnEnable()
    {
        // 시작 프레임에 카메라가 튀지 않도록 즉시 위치를 맞춘다.
        if (_target == null)
            return;

        _followPosition = _target.position + _offset;
        _lastTargetPosition = _target.position;
        _lookAhead = Vector3.zero;
        _velocity = Vector3.zero;
        transform.position = _followPosition;
    }

    private void OnDisable()
    {
        // 거리를 원래대로 돌려 놓는다
        if (_thirdPerson != null)
            _thirdPerson.CameraDistance = _baseDistance;

        _extraDistance = 0f;
        _zoom = 0f;
        ExternalDistance = 0f;
    }

    private void LateUpdate()
    {
        float deltaTime = PlayerTime.DeltaTime;

        // 시간이 멈춘 프레임(히트스톱 등)에는 카메라도 가만히 둔다
        if (deltaTime <= 0f)
            return;

        UpdateVelocity(deltaTime);

        Vector3 desired = _target.position + _offset;
        Vector3 current = _followPosition;

        float horizontalTime = PlayerAStat.Camera.FollowHorizontalTime;
        current.x = Smooth(current.x, desired.x, horizontalTime, deltaTime);
        current.z = Smooth(current.z, desired.z, horizontalTime, deltaTime);
        current.y = Smooth(current.y, desired.y, PlayerAStat.Camera.FollowVerticalTime, deltaTime);

        // 너무 멀리 뒤처지지 않게 제한한다 (대시처럼 순간적으로 빠른 이동 대비)
        float maxLag = PlayerAStat.Camera.MaxLag;
        Vector3 lag = desired - current;

        if (maxLag > 0f && lag.sqrMagnitude > maxLag * maxLag)
            current = desired - lag.normalized * maxLag;

        _followPosition = current;

        UpdateLookAhead(deltaTime);
        UpdateZoom();
        UpdateDistance(deltaTime);

        transform.position = _followPosition + _lookAhead;
    }

    // 대상의 수평 속도를 위치 변화로 추정한다 (누가 움직이든 - 걷기, 대시, 루트모션 - 같은 방식으로 얻는다)
    private void UpdateVelocity(float deltaTime)
    {
        Vector3 delta = _target.position - _lastTargetPosition;
        _lastTargetPosition = _target.position;
        delta.y = 0f;

        Vector3 instant = delta / deltaTime;

        if (instant.sqrMagnitude > MaxPlausibleSpeed * MaxPlausibleSpeed)
            instant = Vector3.zero;

        _velocity = Vector3.Lerp(_velocity, instant, 1f - Mathf.Exp(-deltaTime / VelocitySmoothTime));
    }

    // 가는 방향으로 카메라 중심을 앞세운다. 서 있으면 천천히 제자리로 돌아온다
    private void UpdateLookAhead(float deltaTime)
    {
        PlayerACameraStatData stat = PlayerAStat.Camera;
        float speed = _velocity.magnitude;

        Vector3 target = speed > 0.05f && stat.LookAheadDistance > 0f
            ? _velocity / speed * (stat.LookAheadDistance * Mathf.Clamp01(speed / stat.LookAheadSpeed))
            : Vector3.zero;

        _lookAhead.x = Smooth(_lookAhead.x, target.x, stat.LookAheadSmoothTime, deltaTime);
        _lookAhead.z = Smooth(_lookAhead.z, target.z, stat.LookAheadSmoothTime, deltaTime);
    }

    // 빨리 움직일수록 카메라가 뒤로 벌어졌다가, 멈추면 부드럽게 돌아온다
    private void UpdateDistance(float deltaTime)
    {
        if (_thirdPerson == null)
            return;

        PlayerACameraStatData stat = PlayerAStat.Camera;
        float ratio = stat.LookAheadSpeed > 0f ? Mathf.Clamp01(_velocity.magnitude / stat.LookAheadSpeed) : 0f;

        _extraDistance = Smooth(_extraDistance, stat.DistanceExtra * ratio, stat.DistanceSmoothTime, deltaTime);
        _thirdPerson.CameraDistance = _baseDistance + _extraDistance + _zoom + ExternalDistance;
    }

    // 마우스 휠: 위로 굴리면 가까이, 아래로 굴리면 멀리. 줌 보간은 실제 시간 기준이라 히트스톱 중에도 반응한다
    private void UpdateZoom()
    {
        if (!_wheelZoom)
            return;

        Mouse mouse = Mouse.current;

        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;

            if (Mathf.Abs(scroll) > 0.01f)
                _zoomTarget = Mathf.Clamp(_zoomTarget - Mathf.Sign(scroll) * _zoomStep, -_zoomInMax, _zoomOutMax);
        }

        _zoom = Smooth(_zoom, _zoomTarget, _zoomSmoothTime, Time.unscaledDeltaTime);
    }

    // 프레임 속도와 상관없이 같은 시간에 같은 만큼 따라잡는 지수 보간. time이 0이면 바로 붙는다
    private static float Smooth(float current, float target, float time, float deltaTime)
    {
        if (time <= 0f)
            return target;

        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-deltaTime / time));
    }
}
