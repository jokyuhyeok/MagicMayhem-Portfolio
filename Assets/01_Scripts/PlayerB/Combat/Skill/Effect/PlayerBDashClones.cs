using System.Collections.Generic;
using UnityEngine;

// 강화 Q: B 양옆에서 함께 돌진하는 투명한 분신 2개 (보이기만 한다. 피해·충돌 없음)
// 이 컴포넌트를 붙인 프리팹을 스킬 조각의 Path.Effects에 FollowBody로 넣으면 돌진하는 동안 B에 붙어 동작한다
//   1. 붙을 때(Awake) 분신 묶음을 하나 빌린다. 묶음은 처음에만 만들고, 이펙트가 지워질 때 돌려받아 다음 돌진에 다시 쓴다 (매 돌진 새로 만들면 메모리 정리로 끊긴다)
//   2. BakeInterval 프레임마다 B의 지금 자세를 굳혀 넣는다. 두 분신은 자세가 같으므로 굳힌 메시 하나를 같이 쓴다
//      돌진하는 동안은 옆 거리 SideOffset을 그대로 유지해 양옆 바닥선을 따라가고, 돌진이 끝나면(바닥선 끝) LingerTime 동안 B 쪽으로 모여 합쳐진다
//   3. 처음 FadeInTime 동안 진해지고, 떼어진 뒤 LingerTime 동안 같은 진하기로 B 쪽으로 모인 뒤 FadeOutTime 동안 옅어지다 사라진다
//   4. 경로 이펙트의 Lifetime이 지나 지워질 때 묶음을 숨겨 돌려준다 (Lifetime은 LingerTime + FadeOutTime보다 길게)
// 생김새는 극한 회피 잔상과 같은 투명 잔상 머티리얼에 색만 다르게 준다
public class PlayerBDashClones : MonoBehaviour
{
    private static readonly int s_colorId = Shader.PropertyToID("_Color");
    private static readonly int s_rimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int s_alphaId = Shader.PropertyToID("_Alpha");

    // 분신 묶음 하나 (분신 2개). 돌진이 겹쳐도 되게 여러 묶음을 쌓아 두고 다시 쓴다
    private class CloneSet
    {
        public Transform Container;
        public readonly List<SkinnedMeshRenderer> Sources = new List<SkinnedMeshRenderer>();
        public readonly List<Mesh> Meshes = new List<Mesh>();                 // B 메시마다 하나 (두 분신이 같이 쓴다)
        public readonly List<MeshRenderer> Renderers = new List<MeshRenderer>(); // 왼쪽 분신 → 오른쪽 분신 순서, 분신마다 Sources 수만큼
    }

    private static readonly Stack<CloneSet> s_pool = new Stack<CloneSet>();

    [Header("Look")]
    [Tooltip("분신 머티리얼 (MagicMayhem/VFX/Afterimage 셰이더, M_PlayerB_PerfectAfterimage)")]
    [SerializeField] private Material _material;

    [Tooltip("분신 안쪽 색")]
    [SerializeField] private Color _coreColor = new Color(1f, 0.35f, 0.05f, 1f);

    [Tooltip("분신 윤곽 색 (밝게)")]
    [SerializeField] private Color _rimColor = new Color(1f, 0.9f, 0.5f, 1f);

    [Tooltip("분신 진하기 (0~1)")]
    [SerializeField, Range(0f, 1f)] private float _alpha = 1f;

    [Header("Placement")]
    [Tooltip("돌진하는 동안 B에서 좌우로 떨어진 거리(m). 양옆 바닥선 자리에 맞춘다")]
    [SerializeField, Min(0f)] private float _sideOffset = 1.3f;

    [Header("Timing")]
    [Tooltip("나타날 때 진해지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _fadeInTime = 0.06f;

    [Tooltip("돌진이 끝나 떼어진 뒤 이 시간(초) 동안 같은 진하기로 B 쪽으로 모여 합쳐진다")]
    [SerializeField, Min(0f)] private float _lingerTime = 0.2f;

    [Tooltip("따라가기가 끝난 뒤 사라지는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _fadeOutTime = 0.3f;

    [Tooltip("이 프레임 수마다 한 번 자세를 굳힌다 (1 = 매 프레임). 자리는 매 프레임 옮긴다")]
    [SerializeField, Min(1)] private int _bakeInterval = 2;

    private CloneSet _set;
    private MaterialPropertyBlock _block;
    private Transform _body;        // 붙어 있는 B 몸
    private Vector3 _right;         // 돌진 방향의 오른쪽 (수평)
    private float _age;             // 붙은 뒤 흐른 시간(초)
    private float _detachedTime;    // 떼어진 뒤 흐른 시간(초)
    private bool _detached;
    private int _bakeFrame;         // 굳히기 프레임 세기

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        _body = transform.parent;

        if (_material == null || _body == null)
        {
            enabled = false;
            return;
        }

        _block = new MaterialPropertyBlock();
        _right = Vector3.Cross(Vector3.up, Flat(_body.forward));
        _set = RentSet();
        _set.Container.gameObject.SetActive(true);
    }

    // 묶음을 숨겨 돌려준다 (메시·오브젝트는 지우지 않고 다음 돌진에 다시 쓴다)
    private void OnDestroy()
    {
        if (_set == null || _set.Container == null) return;

        _set.Container.gameObject.SetActive(false);
        s_pool.Push(_set);
        _set = null;
    }

    // 애니메이션이 자세를 정한 뒤에 굳힌다
    private void LateUpdate()
    {
        if (!_detached && transform.parent != _body) _detached = true;

        float alpha = GetAlpha();

        if (alpha <= 0f)
        {
            _set.Container.gameObject.SetActive(false);
            return;
        }

        // 따라가는 동안은 자세·자리를 갱신하고, 그 뒤에는 마지막 자세·자리 그대로 옅어지기만 한다
        if (!_detached || _detachedTime < _lingerTime) UpdatePose();

        ApplyAlpha(alpha);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 쌓아 둔 묶음을 꺼낸다. 없거나(처음, 씬이 바뀌어 지워짐) B 메시 구성이 다르면 새로 만든다
    private CloneSet RentSet()
    {
        while (s_pool.Count > 0)
        {
            CloneSet pooled = s_pool.Pop();

            if (pooled.Container != null && IsSameBody(pooled)) return pooled;
        }

        return BuildSet();
    }

    private bool IsSameBody(CloneSet set)
    {
        for (int i = 0; i < set.Sources.Count; i++)
        {
            if (set.Sources[i] == null || !set.Sources[i].transform.IsChildOf(_body)) return false;
        }

        return set.Sources.Count > 0;
    }

    // 묶음 하나: B의 스킨드 메시마다 메시 하나와, 그 메시를 같이 쓰는 분신 오브젝트 2개
    private CloneSet BuildSet()
    {
        CloneSet set = new CloneSet { Container = new GameObject("PlayerB_DashClones").transform };
        _body.GetComponentsInChildren(false, set.Sources);

        for (int i = 0; i < set.Sources.Count; i++)
        {
            Mesh mesh = new Mesh { name = "PlayerB_DashClone" };
            mesh.MarkDynamic();
            set.Meshes.Add(mesh);
        }

        for (int c = 0; c < 2; c++)
        {
            for (int i = 0; i < set.Sources.Count; i++)
            {
                GameObject go = new GameObject("Clone");
                go.transform.SetParent(set.Container, false);
                go.AddComponent<MeshFilter>().sharedMesh = set.Meshes[i];

                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sharedMaterials = CreateMaterials(set.Sources[i]); // 처음 한 번만 (비어 있으면 분홍색으로 보인다)

                set.Renderers.Add(renderer);
            }
        }

        return set;
    }

    // 서브메시마다 같은 분신 머티리얼
    private Material[] CreateMaterials(SkinnedMeshRenderer source)
    {
        int subMeshCount = source.sharedMesh != null ? Mathf.Max(1, source.sharedMesh.subMeshCount) : 1;
        Material[] materials = new Material[subMeshCount];

        for (int i = 0; i < subMeshCount; i++) materials[i] = _material;

        return materials;
    }

    // B의 지금 자세를 굳혀(BakeInterval마다) 좌우 분신에 넣고, 자리를 옮긴다
    private void UpdatePose()
    {
        // 돌진 중에는 바닥선 자리, 끝난 뒤에는 B 쪽으로 모인다
        float side = _sideOffset;

        if (_detached) side = _sideOffset * (1f - Mathf.Clamp01(_detachedTime / Mathf.Max(0.01f, _lingerTime)));

        bool bake = _bakeFrame % _bakeInterval == 0;
        _bakeFrame++;

        List<SkinnedMeshRenderer> sources = _set.Sources;
        int count = sources.Count;

        for (int i = 0; i < count; i++)
        {
            SkinnedMeshRenderer source = sources[i];
            bool visible = source != null && source.enabled && source.gameObject.activeInHierarchy && source.sharedMesh != null;

            if (visible && bake) source.BakeMesh(_set.Meshes[i], true); // 크기까지 굳힌다 → 분신 오브젝트는 크기 1

            for (int c = 0; c < 2; c++)
            {
                MeshRenderer renderer = _set.Renderers[c * count + i];
                renderer.enabled = visible;

                if (!visible) continue;

                float sign = c == 0 ? -1f : 1f;
                renderer.transform.SetPositionAndRotation(source.transform.position + _right * (sign * side), source.transform.rotation);
            }
        }
    }

    // 지금 진하기: 처음엔 진해지고, 떼어진 뒤엔 옅어진다
    private float GetAlpha()
    {
        float deltaTime = Time.unscaledDeltaTime;

        if (!_detached)
        {
            _age += deltaTime;
            return _alpha * Mathf.Clamp01(_age / _fadeInTime);
        }

        _detachedTime += deltaTime;

        if (_detachedTime < _lingerTime) return _alpha;

        return _alpha * (1f - Mathf.Clamp01((_detachedTime - _lingerTime) / _fadeOutTime));
    }

    private void ApplyAlpha(float alpha)
    {
        for (int i = 0; i < _set.Renderers.Count; i++)
        {
            MeshRenderer renderer = _set.Renderers[i];

            if (!renderer.enabled) continue;

            renderer.GetPropertyBlock(_block);
            _block.SetColor(s_colorId, _coreColor);
            _block.SetColor(s_rimColorId, _rimColor);
            _block.SetFloat(s_alphaId, alpha);
            renderer.SetPropertyBlock(_block);
        }
    }

    private static Vector3 Flat(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
    }
}
