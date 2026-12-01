using System.Collections.Generic;
using UnityEngine;

// 아주 빠르게 움직일 때만 캐릭터 모양의 푸른 잔상을 몇 장 뒤에 남기고(너무 빨라서 눈에 남는 잔상), 필요하면 잔상 주위에 번개가 튀게 하는 VFX 컴포넌트.
// 속도가 "최소 속도"보다 느리면 아무것도 남기지 않고, 빠를수록 잔상이 진해진다.
// FeelVfx 프리팹의 루트에 붙이고 "위치 방식 = FollowSource"로 쓴다 (캐릭터 아래에 만들어져 같이 움직인다).
// 프리팹이 지워지면 새 잔상은 멈추고, 이미 남긴 잔상과 번개는 AfterimageGhostPool이 끝까지 사라지게 한다.
// 잔상으로 뜰 메시는 같은 캐릭터(루트) 아래에서 켜져 있는 스킨드 메시들이다.
public class PlayerAAfterimage : MonoBehaviour
{
    [Header("Materials")]
    [Tooltip("잔상 머티리얼 (MagicMayhem/VFX/Afterimage 셰이더)")]
    [SerializeField] private Material _ghostMaterial;
    [Tooltip("번개 머티리얼 (MagicMayhem/VFX/ToonParticle 셰이더, 가산 블렌드)")]
    [SerializeField] private Material _boltMaterial;

    [Tooltip("켜면 플레이어의 원래 텍스처와 색으로 잔상을 만든다 (잔상 머티리얼은 MagicMayhem/VFX/AfterimageTextured 셰이더여야 한다). 끄면 머티리얼 하나로 실루엣만 그린다")]
    [SerializeField] private bool _useSourceTextures = true;

    [Header("Source")]
    [Tooltip("잔상으로 뜰 메시를 찾을 루트. 비워 두면 이 오브젝트의 최상위(캐릭터)를 쓴다")]
    [SerializeField] private Transform _sourceRoot;
    [Tooltip("무기처럼 움직이지 않는 메시(MeshRenderer)도 잔상에 넣는다. 몸에 붙은 다른 메시 이펙트까지 같이 뜰 수 있어 기본은 끈다")]
    [SerializeField] private bool _includeStaticMeshes;

    [Header("Condition")]
    [Tooltip("비어 있지 않으면 캐릭터가 이 행동 중일 때만 잔상을 남긴다 (패링 전용 잔상처럼 특정 행동 때만 나와야 할 때). 비우면 행동과 상관없이 속도만 본다. " +
             "속도 조건만 쓰면 스킬 돌진처럼 빠른 다른 행동에서도 켜져 버린다")]
    [SerializeField] private PlayerAState.ActionState[] _onlyDuringActions;

    [Header("Afterimage")]
    [Tooltip("이 속도(m/초)보다 느리면 잔상을 남기지 않는다. 평소 달리기가 5라면 8 정도로 두면 대시처럼 빠를 때만 나온다. 0이면 속도와 상관없이 남긴다")]
    [SerializeField, Min(0f)] private float _minSpeed = 8f;
    [Tooltip("이 속도(m/초) 이상이면 잔상이 가장 진하다. 최소 속도와 이 속도 사이에서는 속도에 비례해 진해진다")]
    [SerializeField, Min(0f)] private float _fullSpeed = 16f;
    [Tooltip("잔상을 남기는 최소 간격(초)")]
    [SerializeField, Min(0.001f)] private float _interval = 0.03f;
    [Tooltip("이만큼(m) 이상 움직였을 때만 새 잔상을 남긴다 (몸 바로 뒤에 겹쳐 쌓이는 것을 막고 간격을 벌린다)")]
    [SerializeField, Min(0f)] private float _minMoveDistance = 0.35f;
    [Tooltip("잔상이 사라지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.005f)] private float _ghostLifetime = 0.12f;
    [Tooltip("잔상이 가장 진할 때의 세기 (속도가 최대일 때)")]
    [SerializeField, Range(0f, 1f)] private float _startAlpha = 0.4f;
    [Tooltip("잔상 안쪽 색 (어둡게)")]
    [SerializeField] private Color _coreColor = new Color(0.1f, 0.25f, 0.8f, 1f);
    [Tooltip("잔상 윤곽 색 (밝게)")]
    [SerializeField] private Color _rimColor = new Color(0.55f, 0.95f, 1f, 1f);

    [Header("Lightning")]
    [Tooltip("잔상 하나가 생길 때 튀는 번개 줄기 수")]
    [SerializeField, Min(0)] private int _boltsPerGhost = 0;
    [Tooltip("번개 한 줄기가 보이는 시간(초)")]
    [SerializeField, Min(0.005f)] private float _boltLifetime = 0.14f;
    [Tooltip("번개 굵기(m)")]
    [SerializeField, Min(0.001f)] private float _boltWidth = 0.04f;
    [Tooltip("번개 한 줄기의 길이(m)")]
    [SerializeField, Min(0.1f)] private float _boltLength = 1.1f;
    [Tooltip("번개가 꺾이는 마디 수 (많을수록 뾰족하게 꺾인다)")]
    [SerializeField, Range(3, 12)] private int _boltSegments = 6;
    [Tooltip("번개 마디가 흔들리는 폭(m)")]
    [SerializeField, Min(0f)] private float _boltJitter = 0.2f;
    [Tooltip("번개 색")]
    [SerializeField] private Color _boltColor = new Color(0.75f, 1f, 1f, 1f);

    [Header("Sparks")]
    [Tooltip("잔상 하나가 생길 때 몸 주위에서 튀는 번개 불꽃 파티클 (월드 좌표로 움직이는 파티클 시스템). 비워 두면 없다")]
    [SerializeField] private ParticleSystem _sparks;
    [Tooltip("잔상 하나가 생길 때 튀는 불꽃 수")]
    [SerializeField, Min(0)] private int _sparksPerGhost = 18;
    [Tooltip("불꽃이 튀어 나가는 속도(m/초) 최소, 최대")]
    [SerializeField] private Vector2 _sparkSpeed = new Vector2(2f, 7f);

    private readonly List<SkinnedMeshRenderer> _skinned = new List<SkinnedMeshRenderer>();
    private readonly List<MeshFilter> _static = new List<MeshFilter>();
    private readonly Dictionary<Material, Material> _ghostMaterials = new Dictionary<Material, Material>();

    private sealed class MaterialCache
    {
        public readonly List<Material> Sources = new List<Material>();
        public Material[] Materials;
    }

    private readonly Dictionary<Renderer, MaterialCache> _materialArrays = new Dictionary<Renderer, MaterialCache>();
    private readonly Dictionary<MeshFilter, MeshRenderer> _staticRenderers = new Dictionary<MeshFilter, MeshRenderer>();
    private Material[] _silhouetteMaterials;

    private PlayerAState _state;         // 행동 조건용 (조건을 쓰지 않으면 찾지 않는다)
    private Vector3[] _boltPoints;
    private Vector3 _lastPosition;       // 마지막 잔상을 남긴 자리
    private Vector3 _prevFramePosition;  // 지난 프레임 자리 (속도 계산용)
    private float _timer;
    private bool _collected;

    // 속도에 따라 이 오브젝트가 자주 꺼졌다 켜져도 괜찮게 만들었다:
    // 잔상으로 뜰 메시 목록은 한 번만 모으고(꺼졌다 켜질 때마다 다시 찾지 않는다), 켜질 때 잔상을 억지로 하나 만들지 않는다.
    // 켜질 때는 자리와 타이머만 새로 잡는다 (꺼져 있던 동안 움직인 거리가 속도로 튀지 않게)
    private void OnEnable()
    {
        if (!_collected || HasMissingSource())
        {
            CollectSources();
            _collected = true;
        }

        _lastPosition = transform.position;
        _prevFramePosition = transform.position;
        _timer = 0f;
    }

    private bool HasMissingSource()
    {
        for (int i = 0; i < _skinned.Count; i++)
        {
            if (_skinned[i] == null)
                return true;
        }

        for (int i = 0; i < _static.Count; i++)
        {
            if (_static[i] == null)
                return true;
        }

        return false;
    }

    private void CollectSources()
    {
        _skinned.Clear();
        _static.Clear();
        _staticRenderers.Clear();
        _materialArrays.Clear();

        Transform root = _sourceRoot != null ? _sourceRoot : transform.root;

        root.GetComponentsInChildren(false, _skinned);

        if (_includeStaticMeshes)
        {
            var filters = new List<MeshFilter>();
            root.GetComponentsInChildren(false, filters);

            foreach (MeshFilter filter in filters)
            {
                if (filter.sharedMesh != null && filter.TryGetComponent(out MeshRenderer renderer))
                {
                    _static.Add(filter);
                    _staticRenderers.Add(filter, renderer);
                }
            }
        }
    }

    private void Update()
    {
        // 플레이어 시간으로 센다. 월드 슬로우 중에도 플레이어는 정상 속도로 움직이는데 Time.deltaTime은 슬로우 배율만큼 줄어,
        // 같은 움직임이 몇 배 빠른 것으로 계산되어 속도 조건(예: 20m/초)이 잘못 켜졌다
        float dt = PlayerTime.DeltaTime;

        if (dt <= 0f)
            return;

        Vector3 position = transform.position;
        float speed = (position - _prevFramePosition).magnitude / dt;
        _prevFramePosition = position;

        _timer += dt;

        if (_ghostMaterial == null || speed < _minSpeed || _timer < _interval || !IsActionAllowed())
            return;

        float moved = (position - _lastPosition).magnitude;

        if (moved < _minMoveDistance)
            return;

        _timer = 0f;
        _lastPosition = position;

        // 최소 속도에서는 옅게, 최대 속도에서는 가장 진하게
        float strength = Mathf.Lerp(0.4f, 1f, Mathf.InverseLerp(_minSpeed, Mathf.Max(_minSpeed + 0.01f, _fullSpeed), speed));

        SpawnGhost(_startAlpha * strength);
    }

    // 행동 조건이 없으면 항상 true. 있으면 지금 캐릭터의 행동이 목록에 있을 때만 true (캐릭터 상태를 못 찾으면 막는다)
    private bool IsActionAllowed()
    {
        if (_onlyDuringActions == null || _onlyDuringActions.Length == 0)
            return true;

        if (_state == null)
            _state = transform.root.GetComponentInChildren<PlayerAState>(true);

        if (_state == null)
            return false;

        for (int i = 0; i < _onlyDuringActions.Length; i++)
        {
            if (_onlyDuringActions[i] == _state.CurrentAction)
                return true;
        }

        return false;
    }

    private void SpawnGhost(float alpha)
    {
        AfterimageGhostPool pool = AfterimageGhostPool.Instance;

        Bounds bounds = default;
        bool hasBounds = false;

        foreach (SkinnedMeshRenderer smr in _skinned)
        {
            if (smr == null || !smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null)
                continue;

            pool.SpawnSkinned(smr, GetGhostMaterials(smr, smr.sharedMesh.subMeshCount), _ghostLifetime, alpha, _coreColor, _rimColor);
            Encapsulate(ref bounds, ref hasBounds, smr.bounds);
        }

        foreach (MeshFilter filter in _static)
        {
            if (filter == null || !filter.gameObject.activeInHierarchy || filter.sharedMesh == null)
                continue;

            pool.SpawnStatic(filter, GetGhostMaterials(_staticRenderers[filter], filter.sharedMesh.subMeshCount), _ghostLifetime, alpha, _coreColor, _rimColor);
        }

        if (hasBounds && _boltMaterial != null)
            SpawnBolts(pool, bounds);

        if (hasBounds)
            EmitSparks(bounds);
    }

    // 원본 머티리얼마다 같은 텍스처와 색을 쓰는 잔상 머티리얼을 하나씩 만들어 두고 다시 쓴다.
    // 서브메시 수까지만 쓴다 (효과용으로 덧붙은 머티리얼은 버린다).
    private Material[] GetGhostMaterials(Renderer renderer, int subMeshCount)
    {
        if (!_useSourceTextures)
        {
            if (_silhouetteMaterials == null)
                _silhouetteMaterials = new Material[1];
            _silhouetteMaterials[0] = _ghostMaterial;
            return _silhouetteMaterials;
        }

        if (!_materialArrays.TryGetValue(renderer, out MaterialCache cache))
        {
            cache = new MaterialCache();
            _materialArrays.Add(renderer, cache);
        }

        // Reuse the renderer material list and output array to avoid per-spawn allocations.
        renderer.GetSharedMaterials(cache.Sources);
        int count = Mathf.Max(1, Mathf.Min(cache.Sources.Count, subMeshCount));
        if (cache.Materials == null || cache.Materials.Length != count)
            cache.Materials = new Material[count];

        for (int i = 0; i < count; i++)
            cache.Materials[i] = i < cache.Sources.Count ? GetGhostMaterial(cache.Sources[i]) : _ghostMaterial;

        return cache.Materials;
    }

    private Material GetGhostMaterial(Material source)
    {
        if (source == null)
            return _ghostMaterial;

        if (_ghostMaterials.TryGetValue(source, out Material cached) && cached != null)
            return cached;

        var ghost = new Material(_ghostMaterial) { name = "Ghost_" + source.name };

        Texture map = ReadTexture(source, "_BaseMap") ?? ReadTexture(source, "_MainTex");

        if (map != null)
        {
            ghost.SetTexture("_BaseMap", map);
            ghost.SetTextureScale("_BaseMap", source.GetTextureScale(source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex"));
            ghost.SetTextureOffset("_BaseMap", source.GetTextureOffset(source.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex"));
        }

        if (source.HasProperty("_BaseColor"))
            ghost.SetColor("_BaseColor", source.GetColor("_BaseColor"));
        else if (source.HasProperty("_Color"))
            ghost.SetColor("_BaseColor", source.GetColor("_Color"));

        bool clip = source.HasProperty("_AlphaClip") && source.GetFloat("_AlphaClip") > 0.5f;
        ghost.SetFloat("_Cutoff", clip && source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0f);

        _ghostMaterials[source] = ghost;
        return ghost;
    }

    private static Texture ReadTexture(Material material, string property)
    {
        return material.HasProperty(property) ? material.GetTexture(property) : null;
    }

    private void OnDestroy()
    {
        // 이 컴포넌트가 지워져도 이미 남긴 잔상은 AfterimageGhostPool에서 수명이 다할 때까지 이 머티리얼로 그려진다.
        // 바로 지우면 머티리얼이 없는 렌더러가 되어 Unity가 알파와 상관없이 꽉 찬 분홍색으로 그린다 (강화 공격 직후 분홍 실루엣의 원인).
        // 잔상 수명보다 길게 기다렸다가 지운다 (지연은 게임 시간 기준이라 슬로우 중에도 더 늦어질 뿐 일찍 지워지지 않는다)
        float delay = _ghostLifetime + 0.25f;

        foreach (Material material in _ghostMaterials.Values)
        {
            if (material != null)
                Destroy(material, delay);
        }
    }

    private static void Encapsulate(ref Bounds bounds, ref bool hasBounds, Bounds other)
    {
        if (!hasBounds)
        {
            bounds = other;
            hasBounds = true;
            return;
        }

        bounds.Encapsulate(other);
    }

    // 몸 크기 상자 안의 무작위 지점에서 사방으로 튀는 불꽃을 낸다
    private void EmitSparks(Bounds bounds)
    {
        if (_sparks == null || _sparksPerGhost <= 0)
            return;

        var emit = new ParticleSystem.EmitParams();
        Vector3 extents = bounds.extents * 0.8f;

        for (int i = 0; i < _sparksPerGhost; i++)
        {
            emit.position = bounds.center + new Vector3(
                Random.Range(-extents.x, extents.x),
                Random.Range(-extents.y, extents.y),
                Random.Range(-extents.z, extents.z));

            emit.velocity = Random.onUnitSphere * Random.Range(_sparkSpeed.x, _sparkSpeed.y);
            _sparks.Emit(emit, 1);
        }
    }

    // 몸 크기 상자 안의 무작위 지점에서 무작위 방향으로 뻗는, 꺾이는 번개를 만든다
    private void SpawnBolts(AfterimageGhostPool pool, Bounds bounds)
    {
        if (_boltsPerGhost <= 0)
            return;

        int count = Mathf.Max(3, _boltSegments);

        if (_boltPoints == null || _boltPoints.Length != count)
            _boltPoints = new Vector3[count];

        Vector3 extents = bounds.extents * 0.8f;

        for (int b = 0; b < _boltsPerGhost; b++)
        {
            Vector3 start = bounds.center + new Vector3(
                Random.Range(-extents.x, extents.x),
                Random.Range(-extents.y, extents.y),
                Random.Range(-extents.z, extents.z));

            Vector3 end = start + Random.onUnitSphere * _boltLength;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                Vector3 point = Vector3.Lerp(start, end, t);

                // 양 끝은 고정하고 가운데 마디만 흔들어 번개처럼 꺾이게 한다
                if (i > 0 && i < count - 1)
                    point += Random.insideUnitSphere * _boltJitter;

                _boltPoints[i] = point;
            }

            pool.SpawnBolt(_boltPoints, _boltMaterial, _boltWidth, _boltLifetime, _boltColor);
        }
    }
}
