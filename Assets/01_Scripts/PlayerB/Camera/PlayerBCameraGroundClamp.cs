using Unity.Cinemachine;
using UnityEngine;

// B 카메라가 지면 아래로 들어가지 않게 진짜 바닥 위로만 올린다 (A의 CameraGroundClamp를 B용으로 고친 것)
// 소품 윗면(벤치·석등 받침·문 윗면·지붕 끝)을 바닥으로 보고 카메라가 툭 뜨던 문제를 막는다
// 바닥으로 인정하는 조건 (레이어로 나누지 않으므로 면 모양과 높이 변화로 판단한다)
//   1. 기울기: 면이 수평에서 MaxSlope 이내 (기운 지붕 끝·장식은 제외)
//   2. 이어지는 높이: 직전에 인정한 바닥에서, 카메라가 움직인 거리만큼의 경사 + StepHeight 이내로만 높아진다
//      (언덕은 조금씩 높아지니 통과, 벤치처럼 갑자기 솟은 윗면은 제외)
//   3. 예외: 2에 걸려도 B 발 높이 + FeetMargin 이하면 인정 (B가 올라선 단상·계단)
// 카메라가 바닥 + Clearance보다 낮으면 높이를 올리지 않고 B → 카메라 시선을 따라 B 쪽으로 당겨, 그 높이가 되는 지점에 둔다
//   (마우스로 끝까지 내리면 땅을 미끄러지듯 B에게 다가가 올려다보는 구도. MinDistance보다 가까워지면 그때만 높이를 올린다)
//   당길 때 RiseTime, 풀릴 때 FallTime 동안 부드럽게
// B와 카메라 사이를 바닥이 가리면 그 앞으로 당긴다 (이때도 기울기 조건을 쓴다)
[DisallowMultipleComponent]
public class PlayerBCameraGroundClamp : CinemachineExtension
{
    private const int MaxHits = 16;
    private const float ProbeBelow = 6f; // 카메라 아래로 이만큼까지 바닥을 찾는다(m) (내리막에서도 바닥 높이를 계속 기억하게)

    [Tooltip("B 몸 (발 높이를 구한다). B가 올라선 단상·계단 높이를 바닥으로 인정하는 기준")]
    [SerializeField] private CharacterController _body;

    [Tooltip("바닥을 찾을 충돌 레이어 (플레이어 레이어는 빼기)")]
    [SerializeField] private LayerMask _groundMask = 1;

    [Tooltip("바닥으로 볼 최대 기울기(도). 이보다 기운 면(지붕 끝·장식)은 무시한다. 가파른 언덕에서 카메라가 땅에 묻히면 올린다")]
    [SerializeField, Range(0f, 89f)] private float _maxSlope = 30f;

    [Tooltip("카메라가 거의 안 움직였을 때도 허용하는 바닥 높이 변화(m). 이보다 갑자기 높아진 면(벤치 등)은 무시한다")]
    [SerializeField, Min(0f)] private float _stepHeight = 0.3f;

    [Tooltip("B 발 높이보다 이만큼 높은 곳까지는 늘 바닥으로 인정한다(m) (B가 올라선 단상·계단. B가 올라서면 발 높이가 곧 그 면이라 작게 둔다. 벤치 높이(약 0.45)보다 작아야 한다)")]
    [SerializeField, Min(0f)] private float _feetMargin = 0.15f;

    [Tooltip("바닥과 카메라 사이에 남길 높이(m)")]
    [SerializeField, Min(0f)] private float _clearance = 0.4f;

    [Tooltip("따라가는 기준점보다 이만큼 위에서부터 바닥을 찾는다(m)")]
    [SerializeField, Min(0f)] private float _probeAbove = 2f;

    [Tooltip("바닥 때문에 카메라를 B 쪽으로 당길 때 걸리는 시간(초). 길면 잠깐 땅에 묻힌다")]
    [SerializeField, Min(0f)] private float _riseTime = 0.1f;

    [Tooltip("당겼던 카메라가 원래 거리로 돌아갈 때 걸리는 시간(초)")]
    [SerializeField, Min(0f)] private float _fallTime = 0.3f;

    [Tooltip("바닥 때문에 당길 때 B에게서 이보다 가까이는 오지 않는다(m). 더 내려가면 그때는 높이를 올린다 (다리가 잘려 보이면 올린다)")]
    [SerializeField, Min(0.1f)] private float _minDistance = 1f;

    private static readonly RaycastHit[] s_hits = new RaycastHit[MaxHits];

    private bool _hasGround;       // 바닥 높이를 기억하고 있나 (처음엔 B 발 높이로 시작)
    private float _groundY;        // 직전에 인정한 카메라 아래 바닥 높이
    private Vector3 _lastCamera;   // 직전 프레임 카메라 위치 (움직인 거리로 허용 경사를 정한다)
    private float _ratio = 1f;     // 지금 적용 중인 거리 비율 (1 = 원래 거리, 작을수록 B 쪽으로 당김)

    // --------------------- Cinemachine이 부르는 함수 ---------------------------------------

    // 카메라 자리가 정해진 단계에서: 진짜 바닥보다 낮으면 위로, B와 사이를 바닥이 가리면 앞으로
    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Body) return;

        Vector3 camera = state.GetCorrectedPosition();
        bool hasOrigin = vcam.Follow != null;
        Vector3 origin = hasOrigin ? vcam.Follow.position : camera;
        float feetY = GetFeetY(origin);

        // 카메라 컷(처음 켜짐·순간이동)이면 기억을 새로 시작한다
        if (deltaTime < 0f || !_hasGround)
        {
            _groundY = feetY;
            _lastCamera = camera;
            _hasGround = true;
        }

        // 1. 카메라 아래 진짜 바닥 높이를 찾아 기억하고, 그보다 낮으면 B 쪽으로 얼마나 당길지 정한다
        float ratio = 1f;
        float minY = float.MinValue;

        if (FindFloor(camera, origin.y, feetY, out float floorY))
        {
            _groundY = floorY;
            minY = floorY + _clearance;
            ratio = GetPullRatio(origin, camera, minY);
        }

        _lastCamera = camera;
        UpdateRatio(ratio, deltaTime);

        Vector3 moved = origin + (camera - origin) * _ratio;

        // 최소 거리까지 당겨도 바닥보다 낮으면 그때만 높이를 올린다
        if (moved.y < minY && _ratio <= ratio + 0.001f) moved.y = minY;

        // 2. 그 자리가 B에서 바닥 면에 가려 보이지 않으면 가린 지점 앞으로
        if (hasOrigin && FindBlockingFloor(origin, moved, out RaycastHit block))
        {
            moved = block.point + block.normal * _clearance;
        }

        state.PositionCorrection += moved - camera;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // B 발 높이 (몸이 없으면 기준점 높이)
    private float GetFeetY(Vector3 origin)
    {
        if (_body == null) return origin.y;

        return _body.transform.position.y + _body.center.y - _body.height * 0.5f;
    }

    // 카메라 아래로 훑어 위에서부터 처음 만나는 진짜 바닥 (기울기 + 이어지는 높이 또는 발 높이 조건)
    private bool FindFloor(Vector3 camera, float originY, float feetY, out float floorY)
    {
        floorY = 0f;

        float top = Mathf.Max(originY, camera.y) + _probeAbove;
        Vector3 start = new Vector3(camera.x, top, camera.z);
        float length = top - camera.y + ProbeBelow;
        int count = Physics.RaycastNonAlloc(start, Vector3.down, s_hits, length, _groundMask, QueryTriggerInteraction.Ignore);

        // 카메라가 움직인 수평 거리만큼은 경사로 높아질 수 있다
        Vector3 step = camera - _lastCamera;
        step.y = 0f;
        float allowedY = _groundY + _stepHeight + step.magnitude * Mathf.Tan(_maxSlope * Mathf.Deg2Rad);
        float feetLimit = feetY + _feetMargin;

        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_hits[i];

            if (!IsFlat(hit)) continue;

            float y = hit.point.y;

            if (y > allowedY && y > feetLimit) continue;

            // 위에서부터 처음 만나는 것 = 가장 높은 것
            if (found && y <= floorY) continue;

            floorY = y;
            found = true;
        }

        return found;
    }

    // B → 카메라 사이를 가리는 가장 가까운 바닥 면 (기울기 조건만)
    private bool FindBlockingFloor(Vector3 from, Vector3 to, out RaycastHit nearest)
    {
        nearest = default;

        Vector3 direction = to - from;
        float distance = direction.magnitude;

        if (distance < 0.01f) return false;

        bool found = false;
        int count = Physics.RaycastNonAlloc(from, direction / distance, s_hits, distance, _groundMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_hits[i];

            if (!IsFlat(hit)) continue;

            if (found && hit.distance >= nearest.distance) continue;

            nearest = hit;
            found = true;
        }

        return found;
    }

    // 수평에서 MaxSlope 이내로 기운 면인가 (B 자신의 몸은 제외)
    private bool IsFlat(RaycastHit hit)
    {
        if (hit.collider == null || hit.collider == _body) return false;

        return hit.normal.y >= Mathf.Cos(_maxSlope * Mathf.Deg2Rad);
    }

    // B → 카메라 시선에서 높이가 minY가 되는 지점까지의 거리 비율 (카메라가 이미 minY 이상이면 1, 최소 거리 밑으로는 안 당긴다)
    private float GetPullRatio(Vector3 origin, Vector3 camera, float minY)
    {
        if (camera.y >= minY) return 1f;

        float distance = Vector3.Distance(origin, camera);

        if (distance < 0.01f) return 1f;

        float minRatio = Mathf.Min(1f, _minDistance / distance);

        // 기준점도 minY보다 낮으면 시선을 따라 당겨서는 못 올라온다 → 최소 거리까지
        if (origin.y <= minY) return minRatio;

        float ratio = (origin.y - minY) / (origin.y - camera.y);
        return Mathf.Clamp(ratio, minRatio, 1f);
    }

    // 거리 비율을 목표로 옮긴다. 당길 때는 RiseTime, 풀릴 때는 FallTime 동안 (카메라 컷이면 바로)
    private void UpdateRatio(float target, float deltaTime)
    {
        float time = target < _ratio ? _riseTime : _fallTime;

        if (deltaTime < 0f || time <= 0f)
        {
            _ratio = target;
            return;
        }

        _ratio = Mathf.Lerp(_ratio, target, 1f - Mathf.Exp(-deltaTime / time));
    }
}
