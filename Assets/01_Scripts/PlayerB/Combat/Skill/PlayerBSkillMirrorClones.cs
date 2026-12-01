using System.Collections.Generic;
using UnityEngine;

// 스킬 분신 (강화 E): 스킬 중심을 기준으로 B를 돌려 놓은 자리에 B와 똑같은 모습의 분신을 보여 준다 (PlayerBSkill이 new로 만들어 들고 있는다)
// 보이기만 한다 (피해·충돌 없음). 분신의 검기는 검기 데이터의 MirrorCount가 같은 각도로 따로 날린다
//   1. MirrorStartPiece 조각이 시작되면 B 모델(Animator가 붙은 Model)을 통째로 복사해 분신을 만든다
//      복사본에서는 보이는 것(메시·스킨드 메시)만 남기고 나머지 컴포넌트(Animator, 스크립트, 충돌, 파티클)는 지운다
//   2. 매 프레임 B 모델의 모든 뼈·오브젝트 자세(로컬 위치·회전·크기, 켜짐)를 복사본에 그대로 옮긴다
//      → 머리·칼·칼집처럼 크기가 다른 부위도 B와 똑같은 모양으로 붙어 움직인다 (부위마다 크기를 따로 맞추지 않는다)
//   3. 분신 전체를 한 덩어리로 중심 둘레로 360 / (MirrorCount + 1)도씩 돌린 자리에 둔다
//   4. MirrorMergePiece 조각이 시작되면 MirrorMergeTime 동안 B 쪽으로 곧게 날아 들어가 합쳐지고 사라진다
//   5. 스킬이 끝나거나 끊기면 바로 숨긴다
public class PlayerBSkillMirrorClones
{
    // 분신 하나 = B 모델 복사본. Bones[i]는 B 모델의 Sources[i]를 따라 한다 (같은 순서)
    private class Clone
    {
        public Transform Root;
        public Transform[] Bones;
        public Renderer[] Renderers;
    }

    private readonly Transform _body;
    private readonly List<Clone> _clones = new List<Clone>();
    private Transform _model;             // B 모델 (Animator가 붙은 오브젝트)
    private Transform[] _sources;         // B 모델의 모든 오브젝트 (복사본과 같은 순서)
    private Renderer[] _sourceRenderers;  // B 모델의 모든 렌더러 (복사본과 같은 순서)
    private Transform _container;
    private PlayerBSkillData _skill;
    private bool _showing;
    private float _mergeTimer = -1f; // 합쳐지기 시작한 뒤 흐른 시간 (-1 = 아직)

    public PlayerBSkillMirrorClones(Transform body)
    {
        _body = body;
    }

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // 시전을 시작할 때. skill = 이번 시전의 데이터 (강화 데이터일 수 있다)
    public void Reset(PlayerBSkillData skill)
    {
        Hide();
        _skill = skill;
    }

    // 조각 진행 중 매 프레임 (애니메이션이 자세를 정한 뒤가 아니어도 한 프레임 차이라 눈에 띄지 않는다)
    public void Update(int pieceIndex, Vector3 center, float deltaTime)
    {
        if (_skill == null || !_skill.UseMirrorClones) return;

        if (!_showing && pieceIndex >= _skill.MirrorStartPiece && pieceIndex < _skill.MirrorMergePiece) Show();

        if (!_showing) return;

        float ratio = 1f;

        if (pieceIndex >= _skill.MirrorMergePiece)
        {
            if (_mergeTimer < 0f) _mergeTimer = 0f;

            _mergeTimer += deltaTime;
            ratio = 1f - Mathf.Clamp01(_mergeTimer / _skill.MirrorMergeTime);

            if (ratio <= 0f)
            {
                Hide();
                return;
            }
        }

        UpdatePose(center, ratio);
    }

    // 스킬이 끝나거나 끊길 때
    public void Hide()
    {
        _showing = false;
        _mergeTimer = -1f;

        if (_container != null) _container.gameObject.SetActive(false);
    }

    // B가 없어질 때: 만든 오브젝트를 지운다
    public void Destroy()
    {
        _clones.Clear();

        if (_container != null) Object.Destroy(_container.gameObject);

        _container = null;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 분신을 만든다 (처음 한 번은 복사본을 만들고, 다음부터는 다시 쓴다)
    private void Show()
    {
        if (_clones.Count != _skill.MirrorCount) Build();

        if (_container == null) return;

        _container.gameObject.SetActive(true);
        _showing = true;
        _mergeTimer = -1f;
    }

    // B 모델을 분신 수만큼 복사한다. 꺼 둔 그릇 안에 복사해서 복사본의 스크립트가 깨어나기 전에 보이는 것만 남긴다
    private void Build()
    {
        Destroy();

        Animator animator = _body.GetComponentInChildren<Animator>(true);

        if (animator == null) return;

        _model = animator.transform;
        _sources = _model.GetComponentsInChildren<Transform>(true);
        _sourceRenderers = _model.GetComponentsInChildren<Renderer>(true);

        _container = new GameObject("PlayerB_MirrorClones").transform;
        _container.gameObject.SetActive(false);

        for (int c = 0; c < _skill.MirrorCount; c++)
        {
            Transform root = Object.Instantiate(_model, _container);
            root.name = "Clone";
            StripToVisuals(root);

            _clones.Add(new Clone
            {
                Root = root,
                Bones = root.GetComponentsInChildren<Transform>(true),
                Renderers = root.GetComponentsInChildren<Renderer>(true)
            });
        }
    }

    // 복사본에서 Transform, 메시(일반·스킨드)만 남긴다. 파티클·선 같은 이펙트 렌더러도 뺀다 (B의 이펙트가 복사본에서 다시 터지지 않게)
    private static void StripToVisuals(Transform root)
    {
        Component[] components = root.GetComponentsInChildren<Component>(true);

        // 다른 컴포넌트가 기대는 컴포넌트가 있어 스크립트·이펙트부터 지운다
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component component = components[i];

                if (component == null || component is Transform || component is MeshFilter
                    || component is MeshRenderer || component is SkinnedMeshRenderer) continue;

                if (pass == 0 && !(component is MonoBehaviour)) continue;

                Object.DestroyImmediate(component);
            }
        }

        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    // B 모델의 지금 자세를 복사본에 옮기고, 분신 전체를 중심 둘레로 돌린 자리에 둔다
    // ratio = 분신 자리에 있는 정도 (합쳐질 때 1 → 0: 분신 자리에서 B 자리로 곧게 옮겨 간다)
    private void UpdatePose(Vector3 center, float ratio)
    {
        if (_model == null) return;

        float step = 360f / (_clones.Count + 1);
        Vector3 pivot = _model.position;

        for (int c = 0; c < _clones.Count; c++)
        {
            Clone clone = _clones[c];

            // 뼈·오브젝트 자세와 켜짐 (0번은 모델 자신: 아래에서 따로 둔다)
            int count = Mathf.Min(clone.Bones.Length, _sources.Length);

            for (int i = 1; i < count; i++)
            {
                Transform source = _sources[i];
                Transform bone = clone.Bones[i];

                if (bone.gameObject.activeSelf != source.gameObject.activeSelf) bone.gameObject.SetActive(source.gameObject.activeSelf);

                bone.localPosition = source.localPosition;
                bone.localRotation = source.localRotation;
                bone.localScale = source.localScale;
            }

            int renderers = Mathf.Min(clone.Renderers.Length, _sourceRenderers.Length);

            for (int i = 0; i < renderers; i++)
            {
                if (clone.Renderers[i] != null && _sourceRenderers[i] != null) clone.Renderers[i].enabled = _sourceRenderers[i].enabled;
            }

            // 분신 전체를 한 덩어리로: 모델 기준점이 분신 자리까지 곧게 가고, 몸 전체가 같은 회전을 받는다
            Quaternion turn = Quaternion.AngleAxis(step * (c + 1), Vector3.up);
            Vector3 rootNow = Vector3.Lerp(pivot, center + turn * (pivot - center), ratio);
            Quaternion turnNow = Quaternion.Slerp(Quaternion.identity, turn, ratio);

            clone.Root.SetPositionAndRotation(rootNow, turnNow * _model.rotation);
            clone.Root.localScale = _model.lossyScale;
        }
    }
}
