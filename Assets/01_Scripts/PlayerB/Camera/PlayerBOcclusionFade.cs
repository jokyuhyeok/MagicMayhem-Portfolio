using System.Collections.Generic;
using UnityEngine;

// 카메라와 B 사이를 가리는 물체를 모두 같은 농도로 반투명하게 만든다 (A의 PlayerAOcclusionFade를 B용으로 옮긴 것, 계산·규칙은 같다)
// 카메라는 벽을 피해 움직이지 않고, 가린 물체를 투명하게 한다. 콜라이더 없이 렌더러 영역(Bounds)으로 판단해 소품도 대상이 된다
//   1. 씬의 메쉬 렌더러 목록은 B 전용 PlayerBOcclusionGrid가 씬 로드 때 한 번 모아 칸으로 나눠 둔다
//   2. 매 프레임 카메라 → B 선분 근처 칸의 렌더러 중 통로(Check Radius 굵기)에 영역이 걸친 것을 찾는다
//      그중 충돌체가 있는 것은 카메라 → B 발·가슴·머리 광선이 실제로 맞아야 한다 (옆에 있는 건물이 감싼 상자만 걸쳐 투명해지지 않게)
//   3. 가린 동안: 반투명 머티리얼로 바꿔 끼우고 농도를 Alpha까지 서서히 내린다 / 안 가리면: 서서히 되돌린 뒤 원래 머티리얼로 복구
//   4. Alpha는 카메라 상황(PlayerBCameraState: 탐험·전투·보스)마다 다르다 (탐험은 풍경이 보이게 옅게, 보스는 거의 지운다)
//   5. Distance를 연결하면 투명화하지 않고, 같은 판정으로 카메라 거리를 줄인다 (PlayerBOcclusionDistance)
// 조작 중일 때만 동작한다 (교체돼 빠지면 즉시 복구해서 조작 중인 다른 캐릭터가 이어받게 둔다)
// A와 다른 점: 카메라는 칸에 직접 연결, 조작 여부는 PlayerBInputHandler, 바닥 높이는 B의 실제 발 높이
[DefaultExecutionOrder(PlayerBExecutionOrder.OcclusionFade)]
public class PlayerBOcclusionFade : MonoBehaviour
{
    private const float SightFeetHeight = 0.2f; // 실제 가림을 볼 때 발 쪽 광선 높이(발에서 위로, m)
    private const float SightHeadDrop = 0.1f;   // 머리 쪽 광선 높이(몸 꼭대기에서 아래로, m)

    private static readonly int s_baseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int s_mainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorId = Shader.PropertyToID("_Color");
    private static readonly int s_domainModeId = Shader.PropertyToID("_DomainMode");
    private static readonly int s_alphaId = Shader.PropertyToID("_Alpha");

    // 지금 반투명하게 만든 물체 하나
    private sealed class Ghost
    {
        public Renderer Renderer;
        public Material[] Originals;        // 원래 머티리얼 (복구용)
        public MaterialPropertyBlock Block; // 농도(Alpha)를 렌더러 단위로 넘긴다
        public float Weight;                // 0 = 원래, 1 = 완전히 반투명
        public bool Occluding;              // 이번 프레임에 가리고 있나
    }

    [Header("References")]
    [Tooltip("시점 카메라 (PlayerBMainCamera). 이 카메라 위치에서 B로 가려짐을 검사한다")]
    [SerializeField] private Camera _viewCamera;
    [Tooltip("조작 중일 때만 동작한다. 비어 있으면 같은 오브젝트에서 찾는다")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [Tooltip("B 몸. 가림 검사의 기준(몸 중심)과 바닥 높이(발)를 구한다. 비어 있으면 같은 오브젝트에서 찾는다")]
    [SerializeField] private CharacterController _body;
    [Tooltip("MagicMayhem/OcclusionGhost 셰이더 머티리얼 (A와 같은 M_MapOcculusion). 가린 물체에 이 머티리얼을 잠깐 끼운다")]
    [SerializeField] private Material _ghostMaterial;

    [Header("Occluder")]
    [Tooltip("투명하게 만들 렌더러의 레이어 (건물, 소품 등 맵 레이어). 플레이어와 적의 몸은 자동으로 제외된다")]
    [SerializeField] private LayerMask _occluderMask;
    [Tooltip("카메라에서 B까지 통로의 굵기(반지름, m). 이 통로 안에 영역이 걸친 물체가 모두 투명해진다")]
    [SerializeField] private float _checkRadius = 2f;
    [Tooltip("B보다 이만큼 앞(카메라 쪽)까지만 검사한다(m). 바로 뒤의 벽이 투명해지지 않게 한다")]
    [SerializeField] private float _playerMargin = 0.8f;
    [Tooltip("윗면이 B 발 높이 + 이 값(m)보다 낮은 물체는 바닥으로 보고 제외한다")]
    [SerializeField] private float _groundTolerance = 0.15f;
    [Tooltip("가장 긴 변이 이보다 큰 렌더러는 제외한다(m). 통째로 합쳐진 큰 맵 메쉬가 다 투명해지는 것을 막는다")]
    [SerializeField] private float _maxRendererSize = 40f;
    [Tooltip("렌더러 목록을 다시 모으는 간격(초). 0이면 씬이 로드될 때만 모은다 (실맵에서 한 번 모으는 데 30ms 넘게 걸려 0 권장)")]
    [SerializeField] private float _refreshInterval = 0f;

    [Header("Fade")]
    [Tooltip("카메라 상황(탐험·전투·보스). 상황마다 가린 물체의 농도를 다르게 한다. 비어 있으면 탐험 농도를 쓴다")]
    [SerializeField] private PlayerBCameraState _cameraState;
    [Tooltip("연결하고 켜 두면 투명화하지 않고, 같은 판정으로 카메라 거리를 줄인다 (카메라 기준점의 PlayerBOcclusionDistance)")]
    [SerializeField] private PlayerBOcclusionDistance _distance;
    [Tooltip("탐험 중 가린 물체의 농도 (0 = 완전 투명, 1 = 불투명). 풍경이 반쯤 보이게")]
    [Range(0f, 1f)]
    [SerializeField] private float _explorationAlpha = 0.4f;
    [Tooltip("전투 중 가린 물체의 농도. 캐릭터·적이 잘 보이게")]
    [Range(0f, 1f)]
    [SerializeField] private float _combatAlpha = 0.15f;
    [Tooltip("보스전 중 가린 물체의 농도. 거의 지운다")]
    [Range(0f, 1f)]
    [SerializeField] private float _bossAlpha = 0.05f;
    [Tooltip("상황이 바뀔 때 농도가 옮겨 가는 시간(초)")]
    [SerializeField] private float _alphaBlendTime = 1f;
    [Tooltip("투명해지고 되돌아오는 속도(초당 변화량). 클수록 빠르다")]
    [SerializeField] private float _fadeSpeed = 8f;

    [Header("Debug")]
    [Tooltip("켜면 렌더러를 모은 결과와, 투명하게 만든 물체를 Console에 남긴다")]
    [SerializeField] private bool _debugLog;

    private readonly Dictionary<Renderer, Ghost> _ghosts = new Dictionary<Renderer, Ghost>();
    private readonly List<Renderer> _finished = new List<Renderer>();                                       // 이번 프레임에 복구가 끝난 것 (반복 뒤에 지운다)
    private readonly List<Collider> _sightHits = new List<Collider>();                                      // 이번 프레임에 카메라 → B 몸(머리·가슴·발) 광선이 맞은 충돌체
    private readonly List<float> _sightHitDistances = new List<float>();                                    // 위 충돌체까지 거리 (거리 압축: 카메라 쪽 면)
    private readonly RaycastHit[] _rayHits = new RaycastHit[32];
    private readonly Ray[] _sightRays = new Ray[3];        // 이번 프레임 카메라 → B 발·가슴·머리 광선 (충돌체 없는 장식 판정에 다시 쓴다)
    private readonly float[] _sightLengths = new float[3]; // 각 광선 길이 (B 몸 바로 앞 PlayerMargin은 뺀 값, 0이면 없음)
    private readonly List<int> _nearby = new List<int>();                                                   // 이번 프레임에 검사할 렌더러 번호 (PlayerBOcclusionGrid)
    private readonly Dictionary<Material, Material> _ghostInstances = new Dictionary<Material, Material>(); // 원본 머티리얼 → 그걸 본뜬 반투명 복제본

    private float _alpha = -1f;       // 지금 쓰는 농도 (상황 농도로 서서히 옮겨 간다. -1 = 아직 없음)
    private float _alphaVelocity;     // 농도를 부드럽게 옮길 때 쓰는 속도
    private float _occluderEnter;     // 거리 압축: B에 가장 가까운 가린 물체의 카메라 쪽 면까지 거리 (-1 = 없음)

    // B 몸 중심 (가림 검사의 끝점)
    private Vector3 BodyCenter => _body.transform.position + _body.center;

    // B 발 높이 (바닥 제외 기준)
    private float FeetY => BodyCenter.y - _body.height * 0.5f;

    // 투명화 대신 카메라 거리를 줄이는가
    private bool DistanceMode => _distance != null && _distance.enabled;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_body == null) _body = GetComponent<CharacterController>();

        if (_viewCamera == null || _inputHandler == null || _body == null || _ghostMaterial == null)
        {
            Debug.LogError("PlayerBOcclusionFade에 View Camera, InputHandler, Body, Ghost Material을 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (_occluderMask.value == 0)
        {
            Debug.LogWarning("PlayerBOcclusionFade의 Occluder Mask가 비어 있어 가려져도 투명하게 만들지 않습니다.", this);
        }
    }

    private void OnValidate()
    {
        _checkRadius = Mathf.Max(0.01f, _checkRadius);
        _playerMargin = Mathf.Max(0f, _playerMargin);
        _groundTolerance = Mathf.Max(0f, _groundTolerance);
        _maxRendererSize = Mathf.Max(1f, _maxRendererSize);
        _refreshInterval = Mathf.Max(0f, _refreshInterval);
        _fadeSpeed = Mathf.Max(0.1f, _fadeSpeed);
        _alphaBlendTime = Mathf.Max(0f, _alphaBlendTime);
    }

    // 렌더러 칸 목록을 미리 만들어 둔다 (실맵 약 46ms. B로 처음 교체하는 순간에 만들면 그 프레임이 멈춘다)
    private void Start()
    {
        Vector3 center = BodyCenter;
        PlayerBOcclusionGrid.Query(center, center, 0f, _occluderMask, _maxRendererSize, _refreshInterval, _nearby);
    }

    private void OnDisable()
    {
        RestoreAll();
    }

    // 만든 반투명 복제본을 지운다 (메모리에 남지 않게)
    private void OnDestroy()
    {
        foreach (Material instance in _ghostInstances.Values)
        {
            if (instance != null) Destroy(instance);
        }

        _ghostInstances.Clear();
    }

    private void LateUpdate()
    {
        // 조작 중이 아니면 바꿔 끼운 것을 바로 복구한다 (조작 중인 다른 캐릭터가 이어받게 둔다)
        if (!_inputHandler.IsControlled)
        {
            RestoreAll();

            if (_distance != null) _distance.ResetDistance();

            return;
        }

        // 거리 압축: 투명화는 하지 않고, 같은 판정으로 카메라 거리를 줄인다
        if (DistanceMode)
        {
            RestoreAll();
            UpdateDistance();
            return;
        }

        foreach (Ghost ghost in _ghosts.Values)
        {
            ghost.Occluding = false;
        }

        MarkOccluders(_viewCamera.transform.position, BodyCenter);
        UpdateAlpha();

        // 슬로우나 히트스톱 중에도 같은 속도로 변하게 실제 시간을 쓴다
        float step = _fadeSpeed * Time.unscaledDeltaTime;
        _finished.Clear();

        foreach (KeyValuePair<Renderer, Ghost> pair in _ghosts)
        {
            Ghost ghost = pair.Value;

            // 그새 사라진 물체
            if (ghost.Renderer == null)
            {
                _finished.Add(pair.Key);
                continue;
            }

            ghost.Weight = Mathf.MoveTowards(ghost.Weight, ghost.Occluding ? 1f : 0f, step);

            // 다 되돌아왔으면 원래 머티리얼로 복구
            if (ghost.Weight <= 0f && !ghost.Occluding)
            {
                Restore(ghost);
                _finished.Add(pair.Key);
                continue;
            }

            ApplyAlpha(ghost);
        }

        for (int i = 0; i < _finished.Count; i++)
        {
            _ghosts.Remove(_finished[i]);
        }
    }

    // --------------------- 가림 찾기 ---------------------------------------------------

    // 카메라와 B 사이(B 앞 여유 거리까지)의 통로에 영역이 걸친 렌더러에 표시를 한다
    private void MarkOccluders(Vector3 cameraPosition, Vector3 focus)
    {
        Vector3 delta = focus - cameraPosition;
        float length = delta.magnitude;
        float distance = length - _playerMargin;

        if (distance <= 0f) return;

        Vector3 end = cameraPosition + delta / length * distance;
        float groundY = FeetY + _groundTolerance;

        // 맵 전체가 아니라 카메라 → B 선분 근처 칸의 렌더러만 본다 (실맵 2만여 개 → 수십~수백 개)
        PlayerBOcclusionGrid.Query(cameraPosition, end, _checkRadius * 2f, _occluderMask, _maxRendererSize, _refreshInterval, _nearby);
        IReadOnlyList<OcclusionRendererCache.Entry> entries = PlayerBOcclusionGrid.Entries;
        CollectSightHits(cameraPosition);

        for (int i = 0; i < _nearby.Count; i++)
        {
            OcclusionRendererCache.Entry entry = entries[_nearby[i]];

            // 씬에서 사라진 렌더러는 건너뛴다 (다음에 다시 모을 때 목록에서 빠진다)
            if (entry.Renderer == null) continue;

            // 바닥(윗면이 발 높이 근처)과, B가 안에 들어가 있는 영역은 가림으로 보지 않는다
            if (entry.Bounds.max.y <= groundY || entry.Bounds.Contains(focus)) continue;

            if (!entry.Renderer.gameObject.activeInHierarchy) continue;

            Bounds expanded = entry.Bounds;
            expanded.Expand(_checkRadius * 2f);

            if (!SegmentIntersects(expanded, cameraPosition, end)) continue;

            // 감싼 상자만 걸친 것(옆에 있는 건물 등)은 빼고, 실제로 가리는 것만 (충돌체가 없으면 광선이 원래 크기 상자를 지나가는지로)
            if (!IsReallyOccluding(entry.Renderer, entry.Bounds)) continue;

            if (DistanceMode)
            {
                RecordOccluder(entry.Renderer, entry.Bounds);
            }
            else
            {
                MarkRenderer(entry.Renderer);
            }
        }
    }

    // 선분(from → to)이 상자와 겹치는지 (축마다 들어가고 나가는 구간을 좁혀 가는 방식)
    private static bool SegmentIntersects(Bounds bounds, Vector3 from, Vector3 to)
    {
        Vector3 direction = to - from;
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        float tMin = 0f;
        float tMax = 1f;

        for (int axis = 0; axis < 3; axis++)
        {
            float origin = from[axis];
            float step = direction[axis];

            // 이 축으로는 안 움직인다: 시작점이 상자 범위 밖이면 절대 안 겹친다
            if (Mathf.Abs(step) < 1e-6f)
            {
                if (origin < min[axis] || origin > max[axis]) return false;

                continue;
            }

            float inverse = 1f / step;
            float t1 = (min[axis] - origin) * inverse;
            float t2 = (max[axis] - origin) * inverse;

            if (t1 > t2)
            {
                float swap = t1;
                t1 = t2;
                t2 = swap;
            }

            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);

            if (tMin > tMax) return false;
        }

        return true;
    }

    // 카메라에서 B 몸 세 곳(발·가슴·머리)으로 광선을 쏴, 실제로 시선을 막는 충돌체를 모은다
    private void CollectSightHits(Vector3 cameraPosition)
    {
        _sightHits.Clear();
        _sightHitDistances.Clear();

        float feetY = FeetY;
        Vector3 center = BodyCenter;

        CollectRay(0, cameraPosition, new Vector3(center.x, feetY + SightFeetHeight, center.z));
        CollectRay(1, cameraPosition, center);
        CollectRay(2, cameraPosition, new Vector3(center.x, feetY + _body.height - SightHeadDrop, center.z));
    }

    // 카메라 → target 광선이 맞은 충돌체를 모은다 (B 몸 바로 앞 PlayerMargin은 빼고). 광선은 index 칸에 기억한다
    private void CollectRay(int index, Vector3 from, Vector3 target)
    {
        Vector3 delta = target - from;
        float length = delta.magnitude - _playerMargin;

        _sightRays[index] = new Ray(from, delta.normalized);
        _sightLengths[index] = Mathf.Max(length, 0f);

        if (length <= 0f) return;

        int count = Physics.RaycastNonAlloc(from, delta.normalized, _rayHits, length, _occluderMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            _sightHits.Add(_rayHits[i].collider);
            _sightHitDistances.Add(_rayHits[i].distance);
        }
    }

    // 이 렌더러가 실제로 시선을 막는가: 광선이 맞은 충돌체가 이 렌더러의 것(같은 오브젝트·부모·자식)이면 막는다
    // 충돌체가 아예 없는 것(맵 렌더러의 약 37%: 창문·담장 구간·나뭇잎 등)은 광선이 감싼 상자(키우지 않은 원래 크기)를 지나가면 막는다
    //   (예전처럼 상자를 2m 키워 보면 B 옆·너머의 담장·가게까지 투명해졌다 풀리길 반복해 깜빡였다)
    private bool IsReallyOccluding(Renderer renderer, Bounds bounds)
    {
        Transform rendererTransform = renderer.transform;

        for (int i = 0; i < _sightHits.Count; i++)
        {
            Collider hit = _sightHits[i];

            if (hit == null) continue;

            Transform hitTransform = hit.transform;

            if (hitTransform == rendererTransform || rendererTransform.IsChildOf(hitTransform) || hitTransform.IsChildOf(rendererTransform)) return true;
        }

        if (renderer.GetComponentInParent<Collider>() != null || renderer.GetComponentInChildren<Collider>() != null) return false;

        return SightRayHitsBounds(bounds);
    }

    // 이번 프레임 광선 3개 중 하나라도 상자를 지나가는가 (광선 길이 안에서)
    private bool SightRayHitsBounds(Bounds bounds)
    {
        for (int i = 0; i < _sightRays.Length; i++)
        {
            if (_sightLengths[i] <= 0f) continue;

            if (bounds.IntersectRay(_sightRays[i], out float distance) && distance <= _sightLengths[i]) return true;
        }

        return false;
    }

    // --------------------- 거리 압축 --------------------------------------------------

    // 당기기 전 카메라 자리에서 가린 물체를 찾아, B에 가장 가까운 것까지의 거리를 거리 압축에 넘긴다
    // (당긴 뒤 자리에서 찾으면 물체가 카메라 뒤로 빠져 "안 가림"이 되어 당겼다 풀었다를 반복한다)
    private void UpdateDistance()
    {
        Transform cameraTransform = _viewCamera.transform;
        if (!_distance.TryGetOriginalCameraPosition(cameraTransform.forward, out Vector3 cameraPosition)) cameraPosition = cameraTransform.position;
        Vector3 focus = BodyCenter;

        _occluderEnter = -1f;
        MarkOccluders(cameraPosition, focus);
        _distance.Tick(_occluderEnter >= 0f, _occluderEnter, Vector3.Distance(cameraPosition, focus));
    }

    // 가린 물체 하나의 카메라 쪽 면까지 거리를 구해, B에 가장 가까운(가장 먼) 것을 남긴다
    // 충돌체가 있으면 광선이 맞은 거리, 없으면 광선이 감싼 상자에 들어가는 거리
    private void RecordOccluder(Renderer renderer, Bounds bounds)
    {
        float enter = float.MaxValue;
        Transform rendererTransform = renderer.transform;

        for (int i = 0; i < _sightHits.Count; i++)
        {
            Collider hit = _sightHits[i];

            if (hit == null) continue;

            Transform hitTransform = hit.transform;

            if (hitTransform == rendererTransform || rendererTransform.IsChildOf(hitTransform) || hitTransform.IsChildOf(rendererTransform))
            {
                enter = Mathf.Min(enter, _sightHitDistances[i]);
            }
        }

        if (enter == float.MaxValue)
        {
            for (int i = 0; i < _sightRays.Length; i++)
            {
                if (_sightLengths[i] <= 0f) continue;

                if (bounds.IntersectRay(_sightRays[i], out float distance) && distance <= _sightLengths[i]) enter = Mathf.Min(enter, distance);
            }
        }

        if (enter == float.MaxValue || enter <= _occluderEnter) return;

        _occluderEnter = enter;
    }

    private void MarkRenderer(Renderer renderer)
    {
        if (!_ghosts.TryGetValue(renderer, out Ghost ghost))
        {
            ghost = CreateGhost(renderer);
            _ghosts.Add(renderer, ghost);

            if (_debugLog)
            {
                Debug.Log($"[PlayerBOcclusionFade] 투명 적용: {renderer.name} (머티리얼 {ghost.Originals.Length}개, 레이어 {LayerMask.LayerToName(renderer.gameObject.layer)})", renderer);
            }
        }

        ghost.Occluding = true;
    }

    // --------------------- 머티리얼 바꿔 끼우기 ----------------------------------------

    // 원래 머티리얼을 기억해 두고, 슬롯마다 그 머티리얼을 본뜬 반투명 머티리얼로 바꿔 끼운다
    private Ghost CreateGhost(Renderer renderer)
    {
        Material[] originals = renderer.sharedMaterials;
        Material[] ghostMaterials = new Material[originals.Length];

        for (int i = 0; i < originals.Length; i++)
        {
            ghostMaterials[i] = GetGhostMaterial(originals[i]);
        }

        renderer.sharedMaterials = ghostMaterials;

        return new Ghost
        {
            Renderer = renderer,
            Originals = originals,
            Block = new MaterialPropertyBlock(),
        };
    }

    // 원래 머티리얼의 텍스처, 타일링, 색을 옮긴 반투명 머티리얼. 같은 원본은 한 번만 만들어 같이 쓴다
    private Material GetGhostMaterial(Material source)
    {
        if (source == null) return _ghostMaterial;

        if (_ghostInstances.TryGetValue(source, out Material instance) && instance != null) return instance;

        instance = new Material(_ghostMaterial);
        instance.name = $"{_ghostMaterial.name} ({source.name})";

        CopyBaseProperties(source, instance);

        _ghostInstances[source] = instance;
        return instance;
    }

    // 원본의 기본 텍스처, 타일링, 색을 복제본에 옮긴다. URP(_BaseMap, _BaseColor)와 빌트인(_MainTex, _Color) 이름을 모두 본다
    private static void CopyBaseProperties(Material source, Material target)
    {
        int textureId = source.HasProperty(s_baseMapId) ? s_baseMapId : s_mainTexId;

        if (source.HasProperty(textureId))
        {
            Texture texture = source.GetTexture(textureId);

            if (texture != null) target.SetTexture(s_baseMapId, texture);

            target.SetTextureScale(s_baseMapId, source.GetTextureScale(textureId));
            target.SetTextureOffset(s_baseMapId, source.GetTextureOffset(textureId));
        }

        int colorId = source.HasProperty(s_baseColorId) ? s_baseColorId : s_colorId;

        if (source.HasProperty(colorId)) target.SetColor(s_baseColorId, source.GetColor(colorId));

        // A의 영역전개로 사라지는 물체(_DomainMode = 1)는 반투명으로 바뀌어도 계속 사라진 채로 둔다
        if (source.HasProperty(s_domainModeId)) target.SetFloat(s_domainModeId, source.GetFloat(s_domainModeId));
    }

    // 지금 상황(탐험·전투·보스)의 농도로 AlphaBlendTime에 걸쳐 옮겨 간다 (처음엔 바로)
    private void UpdateAlpha()
    {
        float target = GetModeAlpha();

        if (_alpha < 0f)
        {
            _alpha = target;
            _alphaVelocity = 0f;
            return;
        }

        _alpha = Mathf.SmoothDamp(_alpha, target, ref _alphaVelocity, _alphaBlendTime * 0.35f, Mathf.Infinity, Time.unscaledDeltaTime);
    }

    // 상황에 맞는 농도 (상황을 모르면 탐험)
    private float GetModeAlpha()
    {
        if (_cameraState == null) return _explorationAlpha;

        if (_cameraState.Mode == PlayerBCameraState.CameraMode.Boss) return _bossAlpha;
        if (_cameraState.Mode == PlayerBCameraState.CameraMode.Combat) return _combatAlpha;

        return _explorationAlpha;
    }

    // 가중치(0~1)에 맞춰 농도를 1에서 Alpha까지 내린다. 가린 물체는 모두 같은 값이 된다
    private void ApplyAlpha(Ghost ghost)
    {
        ghost.Block.SetFloat(s_alphaId, Mathf.Lerp(1f, _alpha, ghost.Weight));
        ghost.Renderer.SetPropertyBlock(ghost.Block);
    }

    private static void Restore(Ghost ghost)
    {
        if (ghost.Renderer == null) return;

        ghost.Renderer.sharedMaterials = ghost.Originals;
        ghost.Renderer.SetPropertyBlock(null);
    }

    private void RestoreAll()
    {
        foreach (Ghost ghost in _ghosts.Values)
        {
            Restore(ghost);
        }

        _ghosts.Clear();
    }
}
