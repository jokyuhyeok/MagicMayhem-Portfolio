using Unity.Cinemachine;
using UnityEngine;

// B 평소 카메라가 벽·물체 속으로 파고들지 않게만 막는다 (충돌 = 시야 확보가 아니라 관통 방지)
// 카메라와 B 사이를 가리는 얇은 물체 때문에는 카메라를 움직이지 않는다 (PlayerBOcclusionFade가 투명하게 한다). 시선을 크게 차지하는 두꺼운 물체만 당긴다 (3)
// 물체 종류(벽·나무·실외기)는 구분하지 않는다 (레이어로 나누지 않는 맵이라 분류가 불가능하다. 시니어 조언)
//   1. 주 판정 - 겹침: 카메라 자리의 구(Radius)가 충돌체와 겹치면, B 쪽으로 Step씩 당겨 겹치지 않는 첫 자리까지 옮긴다
//   2. 보조 판정 - 뒷면: 겹침이 없을 때만. 카메라에서 B 쪽·위·아래로 광선을 쏴서,
//      B 쪽 광선이 처음 맞은 면이 뒷면이고 위나 아래 광선도 뒷면이면 속이 빈 건물 안에 들어간 것으로 보고 B 쪽 벽 바깥까지 당긴다
//      (얇은 벽을 한 프레임에 통째로 지나간 경우. 광선 하나만 뒷면이면 법선이 뒤집힌 에셋일 수 있어 무시한다)
//   3. 시선 점유율: B~카메라 시선 중 한 물체가 차지하는 길이의 비율이 ThickEnterRatio 이상이면(건물·큰 덩어리)
//      투명화 대신 그 물체 앞(B 쪽)으로 당긴다. 얇은 물체(깃대·나무 줄기·담벼락)는 투명화에 맡긴다 (종류가 아니라 시야를 얼마나 가리나로 판단)
//   4. 당길 때는 IntoTime, 풀릴 때는 ReleaseTime 동안 거리를 바꾼다
[DisallowMultipleComponent]
public class PlayerBCameraPenetrationGuard : CinemachineExtension
{
    private const int MaxHits = 16;

    [Tooltip("관통을 막을 충돌 레이어")]
    [SerializeField] private LayerMask _mask = 1;

    [Tooltip("카메라 구의 반지름(m). 벽이 화면에 파고들면 0.3~0.5로 올린다")]
    [SerializeField, Min(0.01f)] private float _radius = 0.2f;

    [Tooltip("겹치지 않는 자리를 찾을 때 B 쪽으로 한 번에 당기는 거리(m)")]
    [SerializeField, Min(0.02f)] private float _step = 0.1f;

    [Tooltip("벽 바깥으로 당길 때 벽에서 띄울 여유 거리(m)")]
    [SerializeField, Min(0f)] private float _padding = 0.1f;

    [Tooltip("이보다 가까이는 당기지 않는다(m) (캐릭터 몸에 파묻히지 않게)")]
    [SerializeField, Min(0f)] private float _minDistance = 1f;

    [Tooltip("파고들 때 앞으로 당기는 시간(초). 0이면 즉시")]
    [SerializeField, Min(0f)] private float _intoTime = 0.05f;

    [Tooltip("벗어난 뒤 원래 거리로 돌아가는 시간(초)")]
    [SerializeField, Min(0f)] private float _releaseTime = 0.5f;

    [Tooltip("건물 안인지 볼 때 위·아래로 쏘는 광선 길이(m)")]
    [SerializeField, Min(0.1f)] private float _insideProbeLength = 30f;

    [Header("Thick Occluder (시선 점유율)")]
    [Tooltip("B~카메라 시선 중 한 물체가 차지하는 길이의 비율이 이 값 이상이면 두꺼운 물체(건물 등)로 보고 그 앞(B 쪽)으로 당긴다. 얇은 물체는 투명화에 맡긴다")]
    [SerializeField, Range(0f, 1f)] private float _thickEnterRatio = 0.12f;

    [Tooltip("두꺼운 물체로 당기는 중에는 비율이 이 값 밑으로 내려가야 풀린다 (건물 모서리에서 당김·투명화가 오가지 않게)")]
    [SerializeField, Range(0f, 1f)] private float _thickExitRatio = 0.08f;

    private static readonly RaycastHit[] s_hits = new RaycastHit[MaxHits];
    private static readonly RaycastHit[] s_backHits = new RaycastHit[MaxHits];
    private static readonly Collider[] s_overlaps = new Collider[MaxHits];

    private float _ratio = 1f;       // 지금 적용 중인 거리 비율 (1 = 원래 거리, 작을수록 B 쪽으로 당김)
    private bool _thickBlocking;     // 지난 프레임에 두꺼운 물체 때문에 당기고 있었나

    // --------------------- Cinemachine이 부르는 함수 ---------------------------------------

    // 카메라 위치가 다 정해진 마지막 단계에서: 파고들었으면 B 쪽으로 당긴다
    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || !Application.isPlaying || vcam.Follow == null) return;

        Vector3 pivot = vcam.Follow.position;
        Vector3 desired = state.GetCorrectedPosition();
        Vector3 offset = desired - pivot;
        float distance = offset.magnitude;

        if (distance < 0.01f) return;

        Vector3 direction = offset / distance;
        float target = GetTargetRatio(pivot, direction, distance);

        UpdateRatio(target, deltaTime);

        if (_ratio >= 0.999f) return;

        Vector3 clamped = pivot + direction * (distance * _ratio);
        state.PositionCorrection += clamped - desired;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 원래 자리에서 파고들지 않는 거리 비율 (파고들지 않았으면 1)
    private float GetTargetRatio(Vector3 pivot, Vector3 direction, float distance)
    {
        float minDistance = Mathf.Min(_minDistance, distance);
        Vector3 desired = pivot + direction * distance;

        // 1. 겹침: B 쪽으로 Step씩 당기며 겹치지 않는 첫 자리를 찾는다
        if (HasOverlap(desired))
        {
            float pulled = distance - _step;

            while (pulled > minDistance && HasOverlap(pivot + direction * pulled))
            {
                pulled -= _step;
            }

            return Mathf.Max(pulled, minDistance) / distance;
        }

        // 2. 뒷면: 속이 빈 건물 안에 들어갔으면 B 쪽 벽 바깥까지
        if (IsInside(desired, -direction, distance, out float wallDistance))
        {
            float pulled = distance - wallDistance - _radius - _padding;
            return Mathf.Max(pulled, minDistance) / distance;
        }

        // 3. 시선 점유율: 두꺼운 물체가 가리면 그 물체 앞(B 쪽)까지
        float threshold = _thickBlocking ? _thickExitRatio : _thickEnterRatio;
        _thickBlocking = FindThickOccluder(pivot, direction, distance, threshold, out float entryDistance);

        if (_thickBlocking)
        {
            float pulled = entryDistance - _radius - _padding;
            return Mathf.Max(pulled, minDistance) / distance;
        }

        return 1f;
    }

    // B → 카메라 시선에서, 한 물체가 차지하는 길이 ÷ 시선 길이가 threshold 이상인 물체 중 B에 가장 가까운 것
    // 두께 = B 쪽에서 들어간 지점 ~ 카메라 쪽에서 들어간 지점 사이 (속이 빈 건물은 B 쪽 벽 ~ 카메라 쪽 벽)
    // entryDistance = B에서 그 물체 표면까지 거리
    private bool FindThickOccluder(Vector3 pivot, Vector3 direction, float distance, float threshold, out float entryDistance)
    {
        entryDistance = 0f;

        int forwardCount = Physics.RaycastNonAlloc(pivot, direction, s_hits, distance, _mask, QueryTriggerInteraction.Ignore);

        if (forwardCount == 0) return false;

        Vector3 camera = pivot + direction * distance;
        int backCount = Physics.RaycastNonAlloc(camera, -direction, s_backHits, distance, _mask, QueryTriggerInteraction.Ignore);
        bool found = false;

        for (int i = 0; i < forwardCount; i++)
        {
            RaycastHit entry = s_hits[i];

            if (entry.distance <= 0f || !IsBlocker(entry.collider)) continue;

            if (found && entry.distance >= entryDistance) continue;

            // 카메라 쪽에서 같은 물체에 처음 닿은 거리 (없으면 카메라가 그 물체 안 → 카메라까지를 두께로)
            float exitFromCamera = GetNearestDistance(s_backHits, backCount, entry.collider);
            float thickness = distance - entry.distance - exitFromCamera;

            if (thickness / distance < threshold) continue;

            entryDistance = entry.distance;
            found = true;
        }

        return found;
    }

    // hits 중 target 물체에 맞은 가장 가까운 거리 (없으면 0)
    private static float GetNearestDistance(RaycastHit[] hits, int count, Collider target)
    {
        float nearest = -1f;

        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider != target) continue;

            if (nearest < 0f || hits[i].distance < nearest) nearest = hits[i].distance;
        }

        return Mathf.Max(nearest, 0f);
    }

    // 이 자리의 카메라 구가 막는 물체와 겹치는가
    private bool HasOverlap(Vector3 position)
    {
        int count = Physics.OverlapSphereNonAlloc(position, _radius, s_overlaps, _mask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (IsBlocker(s_overlaps[i])) return true;
        }

        return false;
    }

    // 카메라가 속이 빈 메쉬 안에 있는가 (B 쪽 광선이 뒷면 + 위나 아래 광선도 뒷면). wallDistance = B 쪽 벽까지 거리
    private bool IsInside(Vector3 camera, Vector3 toPivot, float distance, out float wallDistance)
    {
        wallDistance = 0f;

        // 뒷면을 맞히는 설정은 전체 물리 설정이라 검사하는 동안만 켰다가 되돌린다
        bool previous = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;

        bool towardBack = FindFirstHit(camera, toPivot, distance, out RaycastHit wall) && IsBackface(wall, toPivot);
        bool inside = false;

        if (towardBack)
        {
            bool upBack = FindFirstHit(camera, Vector3.up, _insideProbeLength, out RaycastHit up) && IsBackface(up, Vector3.up);
            bool downBack = FindFirstHit(camera, Vector3.down, _insideProbeLength, out RaycastHit down) && IsBackface(down, Vector3.down);

            inside = upBack || downBack;
            wallDistance = wall.distance;
        }

        Physics.queriesHitBackfaces = previous;
        return inside;
    }

    // 광선이 처음 맞은 막는 물체
    private bool FindFirstHit(Vector3 from, Vector3 direction, float length, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        int count = Physics.RaycastNonAlloc(from, direction, s_hits, length, _mask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_hits[i];

            if (!IsBlocker(hit.collider)) continue;

            if (found && hit.distance >= nearest.distance) continue;

            nearest = hit;
            found = true;
        }

        return found;
    }

    // 광선이 면의 뒤쪽에서 맞았는가 (면 방향과 광선 방향이 같은 쪽)
    private static bool IsBackface(RaycastHit hit, Vector3 rayDirection)
    {
        return Vector3.Dot(hit.normal, rayDirection) > 0f;
    }

    // 카메라를 막는 고정 물체인가 (트리거·캐릭터·움직이는 물체·적은 아니다)
    // 적은 보통 일반 콜라이더만 있어 빼지 않으면 벽으로 보고 당긴다 (B와 카메라 사이에 적이 들어오면 B가 확대됨)
    private static bool IsBlocker(Collider target)
    {
        if (target == null || target.isTrigger) return false;

        if (target.GetComponentInParent<IDamageable>() != null) return false;

        return target.GetComponentInParent<CharacterController>() == null && target.attachedRigidbody == null;
    }

    // 거리 비율을 목표로 옮긴다. 당길 때는 IntoTime, 풀릴 때는 ReleaseTime 동안 (카메라 컷이면 바로)
    private void UpdateRatio(float target, float deltaTime)
    {
        float time = target < _ratio ? _intoTime : _releaseTime;

        if (deltaTime < 0f || time <= 0f)
        {
            _ratio = target;
            return;
        }

        _ratio = Mathf.Lerp(_ratio, target, 1f - Mathf.Exp(-deltaTime / time));
    }
}
