using System.Collections.Generic;
using UnityEngine;

// 대시 잔상(PlayerAAfterimage)이 남긴 잔상 메시와 번개를 대신 들고 있다가 시간이 지나면 지워 주는 오브젝트.
// 잔상 VFX 프리팹이 먼저 지워져도 이미 남긴 잔상과 번개가 끝까지 자연스럽게 사라지도록 따로 둔다.
// 필요할 때 자동으로 하나 만들어지므로 씬에 따로 둘 필요가 없다. 잔상 오브젝트와 번개 선은 쓰고 나면 다시 쓴다.
public class AfterimageGhostPool : MonoBehaviour
{
    private static readonly int s_alphaId = Shader.PropertyToID("_Alpha");
    private static readonly int s_colorId = Shader.PropertyToID("_Color");
    private static readonly int s_rimColorId = Shader.PropertyToID("_RimColor");

    private static AfterimageGhostPool s_instance;

    public static AfterimageGhostPool Instance
    {
        get
        {
            if (s_instance == null)
            {
                var go = new GameObject("[Afterimages]");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<AfterimageGhostPool>();
            }

            return s_instance;
        }
    }

    private sealed class Ghost
    {
        public GameObject Object;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public Mesh OwnedMesh;   // 스킨드 메시를 구워 담는 메시 (이 잔상이 계속 들고 있다가 다시 쓴다)
        public float ExpireAt;   // 이 실제 시간(Time.unscaledTime)이 되면 사라진다
        public float Life;
        public float StartAlpha;
        public Color Core;
        public Color Rim;
    }

    private sealed class Bolt
    {
        public LineRenderer Line;
        public float ExpireAt;
        public float Life;
        public float Width;
        public Color Color;
    }

    private readonly List<Ghost> _activeGhosts = new List<Ghost>();
    private readonly Stack<Ghost> _freeGhosts = new Stack<Ghost>();
    private readonly List<Bolt> _activeBolts = new List<Bolt>();
    private readonly Stack<Bolt> _freeBolts = new Stack<Bolt>();
    private MaterialPropertyBlock _block;

    // 지금 포즈의 스킨드 메시를 구워 그 자리에 잔상으로 남긴다
    public void SpawnSkinned(SkinnedMeshRenderer source, Material[] materials, float life, float alpha, Color core, Color rim)
    {
        Ghost ghost = Rent();

        if (ghost.OwnedMesh == null)
        {
            ghost.OwnedMesh = new Mesh { name = "AfterimageMesh" };
            ghost.OwnedMesh.MarkDynamic();
        }

        // 이 캐릭터는 렌더러 배율이 1.5라 구운 메시가 본체의 1/1.5 크기로 나오므로, 잔상에 렌더러의 월드 배율을 다시 준다
        source.BakeMesh(ghost.OwnedMesh, true);
        ghost.Filter.sharedMesh = ghost.OwnedMesh;

        Place(ghost, source.transform.position, source.transform.rotation, source.transform.lossyScale, materials, life, alpha, core, rim);
    }

    // 움직이지 않는 메시(무기 등)를 그 자리에 잔상으로 남긴다
    public void SpawnStatic(MeshFilter source, Material[] materials, float life, float alpha, Color core, Color rim)
    {
        Ghost ghost = Rent();

        ghost.Filter.sharedMesh = source.sharedMesh;

        Transform t = source.transform;
        Place(ghost, t.position, t.rotation, t.lossyScale, materials, life, alpha, core, rim);
    }

    // 점들을 이은 번개 선 하나를 잠깐 보여 준다 (점은 월드 좌표)
    public void SpawnBolt(Vector3[] points, Material material, float width, float life, Color color)
    {
        if (points == null || points.Length < 2 || material == null)
            return;

        Bolt bolt = _freeBolts.Count > 0 ? _freeBolts.Pop() : CreateBolt();

        LineRenderer line = bolt.Line;
        line.sharedMaterial = material;
        line.positionCount = points.Length;
        line.SetPositions(points);
        line.startWidth = width;
        line.endWidth = width;
        line.startColor = color;
        line.endColor = color;
        line.enabled = true;

        bolt.Life = Mathf.Max(0.005f, life);
        bolt.ExpireAt = Time.unscaledTime + bolt.Life;
        bolt.Width = width;
        bolt.Color = color;

        _activeBolts.Add(bolt);
    }

    private Ghost Rent()
    {
        if (_freeGhosts.Count > 0)
            return _freeGhosts.Pop();

        var go = new GameObject("AfterimageGhost");
        go.transform.SetParent(transform, false);

        var ghost = new Ghost
        {
            Object = go,
            Filter = go.AddComponent<MeshFilter>(),
            Renderer = go.AddComponent<MeshRenderer>()
        };

        ghost.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ghost.Renderer.receiveShadows = false;
        ghost.Renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        ghost.Renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        return ghost;
    }

    private Bolt CreateBolt()
    {
        var go = new GameObject("AfterimageBolt");
        go.transform.SetParent(transform, false);

        var line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.alignment = LineAlignment.View;
        line.numCapVertices = 0;
        line.numCornerVertices = 0;
        line.textureMode = LineTextureMode.Stretch;

        return new Bolt { Line = line };
    }

    private void Place(Ghost ghost, Vector3 position, Quaternion rotation, Vector3 scale, Material[] materials, float life, float alpha, Color core, Color rim)
    {
        Transform t = ghost.Object.transform;
        t.SetPositionAndRotation(position, rotation);
        t.localScale = scale;

        ghost.Renderer.sharedMaterials = materials;
        ghost.Object.SetActive(true);

        ghost.Life = Mathf.Max(0.005f, life);
        ghost.ExpireAt = Time.unscaledTime + ghost.Life;
        ghost.StartAlpha = alpha;
        ghost.Core = core;
        ghost.Rim = rim;

        Apply(ghost, alpha);
        _activeGhosts.Add(ghost);
    }

    private void Apply(Ghost ghost, float alpha)
    {
        if (_block == null) _block = new MaterialPropertyBlock();
        _block.Clear();
        _block.SetFloat(s_alphaId, alpha);
        _block.SetColor(s_colorId, ghost.Core);
        _block.SetColor(s_rimColorId, ghost.Rim);
        ghost.Renderer.SetPropertyBlock(_block);
    }

    // 남은 시간은 "사라질 실제 시간"과 지금을 비교해서 구한다 (프레임마다 더하지 않으므로 업데이트가 건너뛰어도 늦게 사라지지 않는다)
    private void Update()
    {
        float now = Time.unscaledTime;

        for (int i = _activeGhosts.Count - 1; i >= 0; i--)
        {
            Ghost ghost = _activeGhosts[i];

            // 어떤 이유로 지워진 오브젝트는 목록에서 빼기만 한다
            if (ghost.Object == null)
            {
                _activeGhosts.RemoveAt(i);
                continue;
            }

            float remaining = ghost.ExpireAt - now;

            if (remaining <= 0f)
            {
                ghost.Object.SetActive(false);
                ghost.Filter.sharedMesh = null;
                _activeGhosts.RemoveAt(i);
                _freeGhosts.Push(ghost);
                continue;
            }

            Apply(ghost, ghost.StartAlpha * Mathf.Pow(Mathf.Clamp01(remaining / ghost.Life), 1.6f));
        }

        for (int i = _activeBolts.Count - 1; i >= 0; i--)
        {
            Bolt bolt = _activeBolts[i];

            if (bolt.Line == null)
            {
                _activeBolts.RemoveAt(i);
                continue;
            }

            float remaining = bolt.ExpireAt - now;

            if (remaining <= 0f)
            {
                bolt.Line.enabled = false;
                _activeBolts.RemoveAt(i);
                _freeBolts.Push(bolt);
                continue;
            }

            float fade = Mathf.Clamp01(remaining / bolt.Life);
            Color c = bolt.Color;
            c.a *= fade;

            bolt.Line.startColor = c;
            bolt.Line.endColor = c;

            float width = bolt.Width * fade;
            bolt.Line.startWidth = width;
            bolt.Line.endWidth = width;
        }
    }

    private void OnDestroy()
    {
        if (s_instance == this)
            s_instance = null;

        foreach (Ghost ghost in _activeGhosts)
        {
            if (ghost.OwnedMesh != null)
                Destroy(ghost.OwnedMesh);
        }

        foreach (Ghost ghost in _freeGhosts)
        {
            if (ghost.OwnedMesh != null)
                Destroy(ghost.OwnedMesh);
        }
    }
}
