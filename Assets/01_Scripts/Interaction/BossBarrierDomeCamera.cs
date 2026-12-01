using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

// 결계 돔이 열릴 때 카메라를 멀리 빼서 돔 전체가 사라지는 모습을 보여 준 뒤 플레이어 카메라로 돌아온다.
// 플레이어 입력은 막지 않는다. 빠질 때는 지금 화면(플레이어 카메라)에서, 돌아올 때는 그 순간의 플레이어 카메라 자리로 부드럽게 옮겨
// 같은 자리·각도에서 넘기므로 화면이 튀지 않는다
public class BossBarrierDomeCamera : MonoBehaviour
{
    [SerializeField] private BossBarrierDome _dome;
    // 돔을 비추는 카메라 (Position/Rotation Control 없음, 이 스크립트가 직접 옮긴다)
    [SerializeField] private CinemachineCamera _camera;
    [SerializeField] private int _priority = 90;
    // 돌아올 자리를 읽을 파티. 비워 두면 씬에서 찾는다
    [SerializeField] private PartyManager _party;

    [Header("Wide Shot")]
    // 돔 중심에서 플레이어 쪽으로, 돔 표면 바깥으로 더 물러날 거리(m)와 높이(m), 바라보는 높이(m), 화각
    [SerializeField, Min(0f)] private float _backDistance = 70f;
    [SerializeField] private float _height = 45f;
    [SerializeField] private float _lookHeight = 20f;
    [SerializeField, Range(10f, 90f)] private float _fov = 60f;
    // 돔 반지름(m). 0이면 돔 크기의 절반을 쓴다
    [SerializeField, Min(0f)] private float _domeRadius = 96f;

    [Header("Timing")]
    // 빠지는 시간, 돔이 다 사라진 뒤 머무는 시간, 돌아오는 시간(초)
    [SerializeField, Min(0.05f)] private float _zoomOut = 1.4f;
    [SerializeField, Min(0f)] private float _hold = 0.4f;
    [SerializeField, Min(0.05f)] private float _zoomIn = 1.4f;

    private PrioritySettings _restPriority;
    private CinemachineCamera _playerCamera;
    private CinemachineVirtualCameraBase.StandbyUpdateMode _playerStandby;
    private Coroutine _routine;

    // 돔 전체가 보이는 자리까지 다 빠진 순간 (돔이 사라지는 모습을 보여 주기 시작할 때)
    public event System.Action WideShotReached;

    private void Awake()
    {
        if (_dome == null)
            _dome = FindFirstObjectByType<BossBarrierDome>();

        if (_party == null)
            _party = FindFirstObjectByType<PartyManager>();
    }

    private void OnEnable()
    {
        if (_dome != null)
            _dome.OpenStarted += OnOpenStarted;
    }

    private void OnDisable()
    {
        if (_dome != null)
            _dome.OpenStarted -= OnOpenStarted;

        if (_routine != null)
            Release();
    }

    private void OnOpenStarted()
    {
        if (_camera == null || _routine != null)
            return;

        _playerCamera = FindPlayerCamera();

        if (_playerCamera == null)
            return;

        _routine = StartCoroutine(Routine());
    }

    private IEnumerator Routine()
    {
        // 화면에 나오지 않는 동안에도 플레이어 카메라가 자리를 계속 계산하게 해, 돌아올 자리로 쓴다
        _playerStandby = _playerCamera.StandbyUpdate;
        _playerCamera.StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;

        Transform cam = _camera.transform;
        CameraState start = _playerCamera.State;
        cam.SetPositionAndRotation(start.GetFinalPosition(), start.GetFinalOrientation());
        SetFov(start.Lens.FieldOfView);

        _restPriority = _camera.Priority;
        PrioritySettings priority = _camera.Priority;
        priority.Value = _priority;
        _camera.Priority = priority;

        WideShot(out Vector3 widePosition, out Quaternion wideRotation);

        // 1) 플레이어 화면에서 돔 전체가 보이는 자리로 빠진다
        yield return Move(start.GetFinalPosition(), start.GetFinalOrientation(), start.Lens.FieldOfView,
            () => (widePosition, wideRotation, _fov), _zoomOut);

        WideShotReached?.Invoke();

        // 2) 돔이 다 사라질 때까지 지켜본다
        while (!_dome.IsOpen)
            yield return null;

        if (_hold > 0f)
            yield return new WaitForSeconds(_hold);

        // 3) 그 순간의 플레이어 카메라 자리로 돌아온다 (플레이어가 움직여도 매 프레임 따라간다)
        yield return Move(widePosition, wideRotation, _fov, () =>
        {
            CameraState state = _playerCamera.State;
            return (state.GetFinalPosition(), state.GetFinalOrientation(), state.Lens.FieldOfView);
        }, _zoomIn);

        Release();
    }

    private IEnumerator Move(Vector3 fromPosition, Quaternion fromRotation, float fromFov,
        System.Func<(Vector3 position, Quaternion rotation, float fov)> target, float duration)
    {
        Transform cam = _camera.transform;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            var to = target();
            cam.SetPositionAndRotation(Vector3.Lerp(fromPosition, to.position, k), Quaternion.Slerp(fromRotation, to.rotation, k));
            SetFov(Mathf.Lerp(fromFov, to.fov, k));
            yield return null;
        }

        var end = target();
        cam.SetPositionAndRotation(end.position, end.rotation);
        SetFov(end.fov);
    }

    // 돔 중심에서 플레이어 쪽으로 돔 바깥 멀리, 높이 올라가 돔 전체를 내려다보는 자리
    private void WideShot(out Vector3 position, out Quaternion rotation)
    {
        Vector3 center = _dome.transform.position;
        Vector3 player = _party != null && _party.Current != null ? _party.Current.Transform.position : _camera.transform.position;
        Vector3 outward = player - center;
        outward.y = 0f;
        outward = outward.sqrMagnitude > 0.01f ? outward.normalized : Vector3.back;

        float radius = _domeRadius > 0f ? _domeRadius : _dome.transform.lossyScale.x * 0.5f;
        position = center + outward * (radius + _backDistance) + Vector3.up * _height;
        Vector3 look = center + Vector3.up * _lookHeight;
        rotation = Quaternion.LookRotation(look - position, Vector3.up);
    }

    private void SetFov(float fov)
    {
        LensSettings lens = _camera.Lens;
        lens.FieldOfView = fov;
        _camera.Lens = lens;
    }

    private void Release()
    {
        _camera.Priority = _restPriority;

        if (_playerCamera != null)
            _playerCamera.StandbyUpdate = _playerStandby;

        _routine = null;
    }

    // 조작 중인 캐릭터를 따라가는 카메라. 캐릭터와 카메라 받침이 같은 패키지 아래 형제로 있으므로 패키지 아래에서 찾는다
    private CinemachineCamera FindPlayerCamera()
    {
        IPartyMember member = _party != null ? _party.Current : null;

        if (member == null)
            return null;

        Transform package = member.Transform.parent != null ? member.Transform.parent : member.Transform;

        foreach (CinemachineCamera camera in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            if (camera.Follow != null && camera.Follow.IsChildOf(package))
                return camera;
        }

        return null;
    }
}
