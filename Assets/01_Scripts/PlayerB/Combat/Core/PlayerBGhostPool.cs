using System.Collections.Generic;
using UnityEngine;

// B 몸 잔상 묶음 (극한 회피 잔상이 new로 만들어 들고 있는다)
// 잔상 하나 = 스킨드 메시를 그 순간 자세로 굳힌 메시. 남길 때 정한 시간 동안 옅어지다 사라진다
// 잔상 오브젝트·메시는 처음에 MaxGhosts개를 만들어 두고 다시 쓴다 (다 쓰면 가장 오래된 것부터. 스킬 중에 만들다 멈칫하지 않게)
// 잔상들은 B를 따라 움직이지 않게 B 밖의 월드 오브젝트에 담는다
public class PlayerBGhostPool
{
    private static readonly int s_colorId = Shader.PropertyToID("_Color");
    private static readonly int s_rimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int s_alphaId = Shader.PropertyToID("_Alpha");

    // 잔상 하나 (오브젝트·메시를 들고 있다가 다시 쓴다)
    private class Ghost
    {
        public GameObject Object;
        public MeshRenderer Renderer;
        public Mesh Mesh;
        public float Age;
        public float Lifetime;
        public float StartAlpha;
        public bool Alive;
    }

    private readonly Material _material;
    private readonly int _maxGhosts;
    private readonly string _containerName;
    private readonly List<Ghost> _ghosts = new List<Ghost>();
    private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
    private Transform _container;
    private int _nextReuse; // 다 썼을 때 다시 쓸 잔상 번호

    // material = 잔상 머티리얼 (MagicMayhem/VFX/Afterimage 셰이더), containerName = 잔상을 담을 월드 오브젝트 이름
    public PlayerBGhostPool(Material material, int maxGhosts, string containerName)
    {
        _material = material;
        _maxGhosts = Mathf.Max(1, maxGhosts);
        _containerName = containerName;

        for (int i = 0; i < _maxGhosts; i++) _ghosts.Add(CreateGhost());
    }

    // --------------------- 쓰는 쪽이 부르는 함수 ------------------------------------------

    // 지금 자세 그대로 스킨드 메시마다 잔상을 하나씩 남긴다
    public void SpawnAll(List<SkinnedMeshRenderer> sources, float startAlpha, float lifetime, Color core, Color rim)
    {
        for (int i = 0; i < sources.Count; i++)
        {
            SkinnedMeshRenderer source = sources[i];

            if (source == null || !source.enabled || !source.gameObject.activeInHierarchy || source.sharedMesh == null) continue;

            Spawn(source, startAlpha, lifetime, core, rim);
        }
    }

    // 살아 있는 잔상을 옅게 하고, 다 된 것은 숨긴다. 쓰는 쪽이 매 프레임 부른다
    public void Fade(float deltaTime, Color core, Color rim)
    {
        for (int i = 0; i < _ghosts.Count; i++)
        {
            Ghost ghost = _ghosts[i];

            if (!ghost.Alive) continue;

            ghost.Age += deltaTime;

            if (ghost.Age >= ghost.Lifetime)
            {
                Hide(ghost);
                continue;
            }

            ApplyLook(ghost, ghost.StartAlpha * (1f - ghost.Age / ghost.Lifetime), core, rim);
        }
    }

    // 남은 잔상을 모두 숨긴다 (B가 꺼질 때)
    public void HideAll()
    {
        for (int i = 0; i < _ghosts.Count; i++) Hide(_ghosts[i]);
    }

    // 만든 메시와 담는 오브젝트를 지운다 (쓰는 쪽이 없어질 때)
    public void Destroy()
    {
        for (int i = 0; i < _ghosts.Count; i++)
        {
            if (_ghosts[i].Mesh != null) Object.Destroy(_ghosts[i].Mesh);
        }

        _ghosts.Clear();

        if (_container != null) Object.Destroy(_container.gameObject);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void Spawn(SkinnedMeshRenderer source, float startAlpha, float lifetime, Color core, Color rim)
    {
        Ghost ghost = GetFreeGhost();

        source.BakeMesh(ghost.Mesh, true); // 크기까지 굳힌다 → 잔상 오브젝트는 크기 1로 둔다
        ghost.Object.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);

        // 서브메시마다 같은 잔상 머티리얼
        int subMeshCount = Mathf.Max(1, ghost.Mesh.subMeshCount);
        Material[] materials = ghost.Renderer.sharedMaterials;

        if (materials.Length != subMeshCount)
        {
            materials = new Material[subMeshCount];

            for (int i = 0; i < subMeshCount; i++) materials[i] = _material;

            ghost.Renderer.sharedMaterials = materials;
        }

        ghost.Age = 0f;
        ghost.Lifetime = Mathf.Max(0.01f, lifetime);
        ghost.StartAlpha = startAlpha;
        ghost.Alive = true;
        ghost.Object.SetActive(true);
        ApplyLook(ghost, startAlpha, core, rim);
    }

    private void ApplyLook(Ghost ghost, float alpha, Color core, Color rim)
    {
        ghost.Renderer.GetPropertyBlock(_block);
        _block.SetColor(s_colorId, core);
        _block.SetColor(s_rimColorId, rim);
        _block.SetFloat(s_alphaId, alpha);
        ghost.Renderer.SetPropertyBlock(_block);
    }

    // 쉬고 있는 잔상. 다 쓰고 있으면 가장 오래 전에 쓴 것을 다시 쓴다
    private Ghost GetFreeGhost()
    {
        for (int i = 0; i < _ghosts.Count; i++)
        {
            if (!_ghosts[i].Alive) return _ghosts[i];
        }

        Ghost reused = _ghosts[_nextReuse];
        _nextReuse = (_nextReuse + 1) % _ghosts.Count;
        return reused;
    }

    private Ghost CreateGhost()
    {
        if (_container == null) _container = new GameObject(_containerName).transform;

        GameObject go = new GameObject("Ghost");
        go.transform.SetParent(_container, false);
        go.SetActive(false);

        Mesh mesh = new Mesh { name = _containerName };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = _material;

        return new Ghost { Object = go, Renderer = renderer, Mesh = mesh };
    }

    private static void Hide(Ghost ghost)
    {
        ghost.Alive = false;

        if (ghost.Object != null) ghost.Object.SetActive(false);
    }
}
