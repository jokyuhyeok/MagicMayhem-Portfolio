using System.Collections.Generic;
using UnityEngine;

// 카메라와 플레이어 사이를 가리는 물체를 모두 같은 농도로 반투명하게 만든다.
// 콜라이더 없이 렌더러의 영역(Bounds)으로 가림을 판단하므로 콜라이더가 없는 소품(의자, 탁자 등)도 대상이 된다.
//   1. 씬의 메쉬 렌더러(Occluder Mask 레이어)와 영역은 OcclusionRendererCache가 한 번만 모아 모든 캐릭터가 같이 쓴다
//   2. 매 프레임 카메라에서 플레이어까지의 통로(Check Radius 굵기)에 영역이 걸친 렌더러를 찾는다
//   3. 가린 동안: 머티리얼을 반투명 머티리얼로 바꿔 끼우고 농도를 서서히 Alpha까지 내린다
//      가리지 않게 되면: 농도를 서서히 되돌린 뒤 원래 머티리얼로 복구한다
// 원래 머티리얼의 텍스처와 색은 슬롯마다 복제한 반투명 머티리얼에 옮겨 모양을 유지하고, 농도(Alpha)만 렌더러 단위로 넘긴다.
// 카메라는 충돌하지 않는다. 가린 것을 피해 카메라를 움직이지 않고 가린 것을 투명하게 한다.
// 조작 중인 본체만 동작한다 (교체돼 빠진 캐릭터는 바꿔 끼운 것을 즉시 복구한다).
[DefaultExecutionOrder(PlayerAExecutionOrder.Skill + 10)]
public class PlayerAOcclusionFade : MonoBehaviour
{
    private static readonly int s_baseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int s_mainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorId = Shader.PropertyToID("_Color");
    private static readonly int s_domainModeId = Shader.PropertyToID("_DomainMode");
    private static readonly int s_alphaId = Shader.PropertyToID("_Alpha");

    private sealed class Ghost
    {
        public Renderer Renderer;
        public Material[] Originals;
        public MaterialPropertyBlock Block;
        public float Weight;
        public bool Occluding;
    }

    [Header("References")]
    [Tooltip("시점 카메라를 가진 곳. 이 카메라 위치에서 플레이어로 가려짐을 검사한다")]
    [SerializeField] private PlayerATarget _target;
    [Tooltip("조작 중인 본체일 때만 동작하고, 가림 검사의 기준 위치(FeelAnchor)로 쓴다")]
    [SerializeField] private PlayerAState _playerState;
    [Tooltip("MapOcclusionGhost 셰이더로 만든 머티리얼. 가린 물체에 이 머티리얼을 잠깐 끼운다")]
    [SerializeField] private Material _ghostMaterial;

    [Header("Occluder")]
    [Tooltip("투명하게 만들 렌더러의 레이어 (건물, 소품 등 맵 레이어). 플레이어와 타겟(적)의 몸은 자동으로 제외된다")]
    [SerializeField] private LayerMask _occluderMask;
    [Tooltip("카메라에서 플레이어까지 통로의 굵기(반지름, m). 이 통로 안에 영역이 걸친 물체가 모두 투명해진다")]
    [SerializeField] private float _checkRadius = 1f;
    [Tooltip("플레이어보다 이만큼 앞(카메라 쪽)까지만 검사한다(m). 바로 뒤의 벽이 투명해지지 않게 한다")]
    [SerializeField] private float _playerMargin = 0.8f;
    [Tooltip("윗면이 플레이어 발 높이 + 이 값(m)보다 낮은 물체는 바닥으로 보고 제외한다")]
    [SerializeField] private float _groundTolerance = 0.15f;
    [Tooltip("가장 긴 변이 이보다 큰 렌더러는 제외한다(m). 도시 전체가 하나로 합쳐진 메쉬 등이 통째로 투명해지는 것을 막는다")]
    [SerializeField] private float _maxRendererSize = 40f;
    [Tooltip("렌더러 목록을 다시 모으는 간격(초). 맵이 나중에 생성될 때를 위한 것이다. 0이면 씬이 로드될 때만 모은다. 목록은 모든 캐릭터가 같이 쓴다")]
    [SerializeField] private float _refreshInterval = 3f;

    [Header("Fade")]
    [Tooltip("가린 물체의 농도 (0 = 완전 투명, 1 = 불투명). 가린 물체는 모두 이 값으로 같게 보인다")]
    [Range(0f, 1f)]
    [SerializeField] private float _alpha = 0.25f;
    [Tooltip("투명해지고 되돌아오는 속도(초당 변화량). 클수록 빠르다")]
    [SerializeField] private float _fadeSpeed = 8f;

    [Header("Debug")]
    [Tooltip("켜면 렌더러를 모은 결과와, 투명하게 만든 물체를 Console에 남긴다")]
    [SerializeField] private bool _debugLog;

    private readonly Dictionary<Renderer, Ghost> _ghosts = new Dictionary<Renderer, Ghost>();
    private readonly List<Renderer> _finished = new List<Renderer>();
    private readonly Dictionary<Material, Material> _ghostInstances = new Dictionary<Material, Material>();

    private void Awake()
    {
        if (_target == null || _playerState == null || _ghostMaterial == null)
        {
            Debug.LogError("PlayerAOcclusionFade에 PlayerATarget, PlayerAState, Ghost Material을 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (_occluderMask.value == 0)
            Debug.LogWarning("PlayerAOcclusionFade의 Occluder Mask가 비어 있어 가려져도 투명하게 만들지 않습니다.", this);
    }

    private void OnValidate()
    {
        _checkRadius = Mathf.Max(0.01f, _checkRadius);
        _playerMargin = Mathf.Max(0f, _playerMargin);
        _groundTolerance = Mathf.Max(0f, _groundTolerance);
        _maxRendererSize = Mathf.Max(1f, _maxRendererSize);
        _refreshInterval = Mathf.Max(0f, _refreshInterval);
        _fadeSpeed = Mathf.Max(0.1f, _fadeSpeed);
    }

    private void OnDisable()
    {
        RestoreAll();
    }

    private void OnDestroy()
    {
        foreach (Material instance in _ghostInstances.Values)
        {
            if (instance != null)
                Destroy(instance);
        }

        _ghostInstances.Clear();
    }

    private void LateUpdate()
    {
        Camera viewCamera = _target.ViewCamera;

        // 본체가 아니거나 카메라가 없으면 바꿔 끼운 것을 바로 복구한다 (조작 중인 다른 캐릭터가 이어받게 둔다)
        if (!_playerState.IsControlled || viewCamera == null)
        {
            RestoreAll();
            return;
        }

        foreach (Ghost ghost in _ghosts.Values)
            ghost.Occluding = false;

        MarkOccluders(viewCamera.transform.position, _playerState.FeelAnchor.position);

        // 슬로우나 히트스톱 중에도 같은 속도로 변하게 실제 시간을 쓴다
        float step = _fadeSpeed * Time.unscaledDeltaTime;
        _finished.Clear();

        foreach (KeyValuePair<Renderer, Ghost> pair in _ghosts)
        {
            Ghost ghost = pair.Value;

            if (ghost.Renderer == null)
            {
                _finished.Add(pair.Key);
                continue;
            }

            ghost.Weight = Mathf.MoveTowards(ghost.Weight, ghost.Occluding ? 1f : 0f, step);

            if (ghost.Weight <= 0f && !ghost.Occluding)
            {
                Restore(ghost);
                _finished.Add(pair.Key);
                continue;
            }

            ApplyAlpha(ghost);
        }

        for (int i = 0; i < _finished.Count; i++)
            _ghosts.Remove(_finished[i]);
    }

    // 카메라와 플레이어 사이(플레이어 앞 여유 거리까지)의 통로에 영역이 걸친 렌더러에 표시를 한다
    private void MarkOccluders(Vector3 cameraPosition, Vector3 focus)
    {
        Vector3 delta = focus - cameraPosition;
        float length = delta.magnitude;
        float distance = length - _playerMargin;

        if (distance <= 0f)
            return;

        Vector3 end = cameraPosition + delta / length * distance;
        float groundY = transform.root.position.y + _groundTolerance;

        IReadOnlyList<OcclusionRendererCache.Entry> entries = OcclusionRendererCache.Get(_occluderMask, _maxRendererSize, _refreshInterval, _debugLog);

        for (int i = 0; i < entries.Count; i++)
        {
            OcclusionRendererCache.Entry entry = entries[i];

            // 씬에서 사라진 렌더러는 건너뛴다 (다음에 다시 모을 때 목록에서 빠진다)
            if (entry.Renderer == null)
                continue;

            // 바닥(윗면이 발 높이 근처)과, 플레이어가 안에 들어가 있는 영역은 가림으로 보지 않는다
            if (entry.Bounds.max.y <= groundY || entry.Bounds.Contains(focus))
                continue;

            if (!entry.Renderer.gameObject.activeInHierarchy)
                continue;

            Bounds expanded = entry.Bounds;
            expanded.Expand(_checkRadius * 2f);

            if (SegmentIntersects(expanded, cameraPosition, end))
                MarkRenderer(entry.Renderer);
        }
    }

    // 선분(from -> to)이 박스와 겹치는지 (슬랩 방식)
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

            if (Mathf.Abs(step) < 1e-6f)
            {
                if (origin < min[axis] || origin > max[axis])
                    return false;

                continue;
            }

            float inverse = 1f / step;
            float t1 = (min[axis] - origin) * inverse;
            float t2 = (max[axis] - origin) * inverse;

            if (t1 > t2)
                (t1, t2) = (t2, t1);

            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);

            if (tMin > tMax)
                return false;
        }

        return true;
    }

    private void MarkRenderer(Renderer renderer)
    {
        if (!_ghosts.TryGetValue(renderer, out Ghost ghost))
        {
            ghost = CreateGhost(renderer);
            _ghosts.Add(renderer, ghost);

            if (_debugLog)
                Debug.Log($"[OcclusionFade] 투명 적용: {renderer.name} (머티리얼 {ghost.Originals.Length}개, 레이어 {LayerMask.LayerToName(renderer.gameObject.layer)})", renderer);
        }

        ghost.Occluding = true;
    }

    // 원래 머티리얼을 기억해 두고, 슬롯마다 그 머티리얼을 본뜬 반투명 머티리얼로 바꿔 끼운다
    private Ghost CreateGhost(Renderer renderer)
    {
        Material[] originals = renderer.sharedMaterials;
        Material[] ghostMaterials = new Material[originals.Length];

        for (int i = 0; i < originals.Length; i++)
            ghostMaterials[i] = GetGhostMaterial(originals[i]);

        renderer.sharedMaterials = ghostMaterials;

        return new Ghost
        {
            Renderer = renderer,
            Originals = originals,
            Block = new MaterialPropertyBlock(),
        };
    }

    // 원래 머티리얼의 텍스처, 타일링, 색을 옮긴 반투명 머티리얼을 만든다. 같은 원본은 한 번만 만들어 같이 쓴다
    private Material GetGhostMaterial(Material source)
    {
        if (source == null)
            return _ghostMaterial;

        if (_ghostInstances.TryGetValue(source, out Material instance) && instance != null)
            return instance;

        instance = new Material(_ghostMaterial);
        instance.name = $"{_ghostMaterial.name} ({source.name})";

        CopyBaseProperties(source, instance);

        _ghostInstances[source] = instance;
        return instance;
    }

    // 원본의 기본 텍스처, 타일링, 색을 복제본에 옮긴다. 속성 이름은 URP(_BaseMap, _BaseColor)와 빌트인(_MainTex, _Color)을 모두 본다.
    // 어느 쪽 이름도 없는 셰이더는 복제본의 기본값(흰색)으로 보인다
    private static void CopyBaseProperties(Material source, Material target)
    {
        int textureId = source.HasProperty(s_baseMapId) ? s_baseMapId : s_mainTexId;

        if (source.HasProperty(textureId))
        {
            Texture texture = source.GetTexture(textureId);

            if (texture != null)
                target.SetTexture(s_baseMapId, texture);

            target.SetTextureScale(s_baseMapId, source.GetTextureScale(textureId));
            target.SetTextureOffset(s_baseMapId, source.GetTextureOffset(textureId));
        }

        int colorId = source.HasProperty(s_baseColorId) ? s_baseColorId : s_colorId;

        if (source.HasProperty(colorId))
            target.SetColor(s_baseColorId, source.GetColor(colorId));

        // 영역전개로 사라지는 물체(_DomainMode = 1)는 고스트로 바뀌어도 계속 사라진 채로 둔다
        if (source.HasProperty(s_domainModeId))
            target.SetFloat(s_domainModeId, source.GetFloat(s_domainModeId));
    }

    // 가중치(0~1)에 맞춰 농도를 1에서 Alpha까지 내린다. 가린 물체는 모두 같은 값이 된다
    private void ApplyAlpha(Ghost ghost)
    {
        ghost.Block.SetFloat(s_alphaId, Mathf.Lerp(1f, _alpha, ghost.Weight));
        ghost.Renderer.SetPropertyBlock(ghost.Block);
    }

    private static void Restore(Ghost ghost)
    {
        if (ghost.Renderer == null)
            return;

        ghost.Renderer.sharedMaterials = ghost.Originals;
        ghost.Renderer.SetPropertyBlock(null);
    }

    private void RestoreAll()
    {
        foreach (Ghost ghost in _ghosts.Values)
            Restore(ghost);

        _ghosts.Clear();
    }
}
