using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

// 카메라 기준점(PlayerCameraRoot)이 B의 위치만 따라간다 (회전은 따라가지 않는다). A의 FollowPositionOnly와 같은 동작
// 회전은 PlayerBLook이 마우스로 따로 돌린다
//
// 1. 수평(x, z)과 수직(y)을 따로 부드럽게 따라간다 (수직을 느리게 두면 점프할 때 덜 출렁인다)
// 2. 너무 멀리 뒤처지면 최대 거리(MaxLag)까지 끌어당긴다
// 3. 룩어헤드: 움직이는 방향으로 카메라 중심이 살짝 앞서 간다
// 4. 빨리 움직일수록 카메라가 뒤로 벌어졌다가, 멈추면 돌아온다
// 5. 마우스 휠 줌: 위로 굴리면 가까이, 아래로 굴리면 멀리 (거리에 상황 배율 PlayerBCameraState를 곱한다)
// 6. 시간이 멈춘 프레임(히트스톱)에는 카메라도 가만히 둔다
// 7. 전투·보스 구도: PlayerBCameraFraming이 정한 만큼 기준점을 대상 쪽으로 옮기고, 그동안 룩어헤드를 줄인다
// 8. 가린 물체: PlayerBOcclusionDistance가 줄인 만큼 거리를 뺀다 (각도는 그대로)
// 수치는 PlayerBStat의 카메라 항목 (A와 같은 값)
[DefaultExecutionOrder(PlayerBExecutionOrder.CameraFollow)]
public class PlayerBFollowPositionOnly : MonoBehaviour
{
    private const float VelocitySmoothTime = 0.12f; // 속도 추정을 매끄럽게 하는 시간
    private const float MaxPlausibleSpeed = 60f;    // 이보다 빠르면 순간이동으로 보고 속도로 치지 않는다

    [Header("Target")]
    [SerializeField] private Transform _target;                                  // 따라갈 대상 (PlayerB)
    [SerializeField] private Vector3 _offset = new Vector3(0f, 1.5f, 0f);       // 대상 위치에서 얼마나 떨어진 곳을 따라갈지
    [SerializeField, Tooltip("상황(탐험·전투·보스)별 거리 배율. 비어 있으면 같은 오브젝트에서 찾고, 없으면 배율 1")]
    private PlayerBCameraState _cameraState;
    [SerializeField, Tooltip("전투·보스 구도(기준점을 대상 쪽으로 옮김). 비어 있으면 같은 오브젝트에서 찾고, 없으면 옮기지 않는다")]
    private PlayerBCameraFraming _framing;
    [SerializeField, Tooltip("가린 물체 때문에 줄인 거리. 비어 있으면 같은 오브젝트에서 찾고, 없으면 줄이지 않는다")]
    private PlayerBOcclusionDistance _occlusionDistance;

    [Header("Mouse Wheel Zoom")]
    [SerializeField, Tooltip("마우스 휠로 카메라 거리를 조절한다")] private bool _wheelZoom = true;
    [SerializeField, Tooltip("휠 한 칸에 변하는 거리(m)")] private float _zoomStep = 0.8f;
    [SerializeField, Tooltip("기본 거리에서 가까워질 수 있는 최대량(m)")] private float _zoomInMax = 4f;
    [SerializeField, Tooltip("기본 거리에서 멀어질 수 있는 최대량(m)")] private float _zoomOutMax = 5f;
    [SerializeField, Tooltip("줌이 따라가는 시간(초). 클수록 부드럽다")] private float _zoomSmoothTime = 0.12f;

    private Vector3 _followPosition;   // 룩어헤드를 빼고 따라가는 위치
    private Vector3 _lookAhead;
    private Vector3 _lastTargetPosition;
    private Vector3 _velocity;         // 수평 속도 (추정)
    private CinemachineThirdPersonFollow _thirdPerson;
    private float _baseDistance;
    private float _extraDistance;
    private float _zoomTarget;         // 휠로 정한 거리 변화량 (기본 거리 기준, +멀리 / -가까이)
    private float _zoom;               // 실제 적용 중인 값 (부드럽게 따라간다)

    // 이 기준점을 따라가는 카메라의 ThirdPersonFollow (가림 거리 압축이 원래 카메라 자리를 구할 때 쓴다)
    public CinemachineThirdPersonFollow ThirdPerson => _thirdPerson;

    // 가림 때문에 줄이기 전 카메라 거리(m)
    public float FullDistance { get; private set; }

    public Transform Target
    {
        get => _target;
        set => _target = value;
    }

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_target == null)
        {
            Debug.LogError("PlayerBFollowPositionOnly에 Target이 연결되지 않았습니다.", this);
            enabled = false;
            return;
        }

        _thirdPerson = FindOwnThirdPerson();

        if (_cameraState == null) _cameraState = GetComponent<PlayerBCameraState>();
        if (_framing == null) _framing = GetComponent<PlayerBCameraFraming>();
        if (_occlusionDistance == null) _occlusionDistance = GetComponent<PlayerBOcclusionDistance>();

        if (_thirdPerson != null) _baseDistance = _thirdPerson.CameraDistance;
    }

    // 켜지자마자 위치를 맞춘다 (카메라가 날아오지 않게)
    private void OnEnable()
    {
        if (_target == null) return;

        _followPosition = _target.position + _offset;
        _lastTargetPosition = _target.position;
        _lookAhead = Vector3.zero;
        _velocity = Vector3.zero;
        transform.position = _followPosition;
    }

    // 거리를 원래대로 돌려 놓는다
    private void OnDisable()
    {
        if (_thirdPerson != null) _thirdPerson.CameraDistance = _baseDistance;

        _extraDistance = 0f;
        _zoom = 0f;
    }

    private void LateUpdate()
    {
        float deltaTime = PlayerTime.DeltaTime;

        // 시간이 멈춘 프레임(히트스톱 등)에는 카메라도 가만히 둔다
        if (deltaTime <= 0f) return;

        UpdateVelocity(deltaTime);

        Vector3 framing = _framing != null && _framing.enabled ? _framing.Tick(_target.position, deltaTime) : Vector3.zero;

        Vector3 desired = _target.position + _offset;
        Vector3 current = _followPosition;

        float horizontalTime = PlayerBStat.Camera.FollowHorizontalTime;
        current.x = Smooth(current.x, desired.x, horizontalTime, deltaTime);
        current.z = Smooth(current.z, desired.z, horizontalTime, deltaTime);
        current.y = Smooth(current.y, desired.y, PlayerBStat.Camera.FollowVerticalTime, deltaTime);

        // 너무 멀리 뒤처지지 않게 최대 거리로 끌어당긴다
        float maxLag = PlayerBStat.Camera.MaxLag;
        Vector3 lag = desired - current;

        if (maxLag > 0f && lag.sqrMagnitude > maxLag * maxLag)
        {
            current = desired - lag.normalized * maxLag;
        }

        _followPosition = current;

        UpdateLookAhead(deltaTime);
        UpdateZoom();
        UpdateDistance(deltaTime);

        transform.position = _followPosition + _lookAhead + framing;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 이 카메라 기준점을 따라가는 카메라의 ThirdPersonFollow (씬에 다른 캐릭터의 카메라가 있어도 엉뚱한 것을 잡지 않는다)
    private CinemachineThirdPersonFollow FindOwnThirdPerson()
    {
        CinemachineThirdPersonFollow fallback = null;

        foreach (CinemachineThirdPersonFollow candidate in FindObjectsByType<CinemachineThirdPersonFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            CinemachineCamera vcam = candidate.GetComponent<CinemachineCamera>();

            if (vcam != null && vcam.Follow != null && (vcam.Follow == transform || vcam.Follow.IsChildOf(transform))) return candidate;

            if (fallback == null) fallback = candidate;
        }

        return fallback;
    }

    // 대상의 수평 속도를 위치 변화로 추정한다 (걷기, 돌진, 루트모션 모두 같은 방식으로 얻는다)
    private void UpdateVelocity(float deltaTime)
    {
        Vector3 delta = _target.position - _lastTargetPosition;
        _lastTargetPosition = _target.position;
        delta.y = 0f;

        Vector3 instant = delta / deltaTime;

        if (instant.sqrMagnitude > MaxPlausibleSpeed * MaxPlausibleSpeed) instant = Vector3.zero;

        _velocity = Vector3.Lerp(_velocity, instant, 1f - Mathf.Exp(-deltaTime / VelocitySmoothTime));
    }

    // 가는 방향으로 카메라 중심을 앞세운다. 서 있으면 천천히 제자리로 돌아온다
    private void UpdateLookAhead(float deltaTime)
    {
        PlayerBCameraStatData stat = PlayerBStat.Camera;
        float speed = _velocity.magnitude;
        float scale = _framing != null && _framing.enabled ? _framing.LookAheadScale : 1f; // 구도를 옮기는 중이면 줄인다

        Vector3 target = speed > 0.05f && stat.LookAheadDistance > 0f
            ? _velocity / speed * (stat.LookAheadDistance * scale * Mathf.Clamp01(speed / stat.LookAheadSpeed))
            : Vector3.zero;

        _lookAhead.x = Smooth(_lookAhead.x, target.x, stat.LookAheadSmoothTime, deltaTime);
        _lookAhead.z = Smooth(_lookAhead.z, target.z, stat.LookAheadSmoothTime, deltaTime);
    }

    // 빨리 움직일수록 카메라가 뒤로 벌어졌다가, 멈추면 부드럽게 돌아온다
    private void UpdateDistance(float deltaTime)
    {
        if (_thirdPerson == null) return;

        PlayerBCameraStatData stat = PlayerBStat.Camera;
        float ratio = stat.LookAheadSpeed > 0f ? Mathf.Clamp01(_velocity.magnitude / stat.LookAheadSpeed) : 0f;

        _extraDistance = Smooth(_extraDistance, stat.DistanceExtra * ratio, stat.DistanceSmoothTime, deltaTime);

        // 유저가 정한 거리(기본 + 휠 줌)에 상황(탐험·전투·보스) 배율을 곱하고, 가린 물체 때문에 줄인 만큼 뺀다
        float stateScale = _cameraState != null ? _cameraState.DistanceScale : 1f;
        float occlusion = _occlusionDistance != null && _occlusionDistance.enabled ? _occlusionDistance.Amount : 0f;
        FullDistance = (_baseDistance + _zoom) * stateScale + _extraDistance;
        _thirdPerson.CameraDistance = FullDistance - occlusion;
    }

    // 마우스 휠: 위로 굴리면 가까이, 아래로 굴리면 멀리. 줌 보간은 실제 시간 기준이라 히트스톱 중에도 반응한다
    private void UpdateZoom()
    {
        if (!_wheelZoom) return;

        Mouse mouse = Mouse.current;

        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;

            if (Mathf.Abs(scroll) > 0.01f)
            {
                _zoomTarget = Mathf.Clamp(_zoomTarget - Mathf.Sign(scroll) * _zoomStep, -_zoomInMax, _zoomOutMax);
            }
        }

        _zoom = Smooth(_zoom, _zoomTarget, _zoomSmoothTime, Time.unscaledDeltaTime);
    }

    // 프레임 수와 상관없이 같은 시간에 같은 만큼 따라잡는다 (time이 0이면 바로 붙는다)
    private static float Smooth(float current, float target, float time, float deltaTime)
    {
        if (time <= 0f) return target;

        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-deltaTime / time));
    }
}
