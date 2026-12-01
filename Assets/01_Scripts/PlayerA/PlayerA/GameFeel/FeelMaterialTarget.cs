using UnityEngine;

// 머티리얼 연출을 받는 캐릭터/적에 붙인다. 연결한 렌더러에 MaterialPropertyBlock으로 값을 덮어쓰므로 머티리얼 에셋은 바뀌지 않고,
// 연출이 끝나면 블록을 지워 원래 값으로 돌아간다.
// 렌더러는 직접 연결한다 (인스펙터 우클릭 > "자식 렌더러 모두 담기"로 한 번에 채울 수 있다).
// 주의: MaterialPropertyBlock을 쓰는 동안 그 렌더러는 SRP Batcher 대상에서 빠질 수 있다 (짧은 연출이라 보통 문제없다).
public class FeelMaterialTarget : MonoBehaviour
{
    [Tooltip("머티리얼 프로퍼티를 바꿀 렌더러들")]
    [SerializeField] private Renderer[] _renderers;

    private MaterialPropertyBlock _block;

    public void Apply(System.Collections.Generic.Dictionary<int, float> values)
    {
        if (_renderers == null)
            return;

        if (_block == null)
            _block = new MaterialPropertyBlock();

        foreach (Renderer renderer in _renderers)
        {
            if (renderer == null)
                continue;

            _block.Clear();

            foreach (System.Collections.Generic.KeyValuePair<int, float> pair in values)
                _block.SetFloat(pair.Key, pair.Value);

            renderer.SetPropertyBlock(_block);
        }
    }

    // 덮어쓴 값을 모두 지워 머티리얼 원래 값으로 돌린다
    public void Clear()
    {
        if (_renderers == null)
            return;

        foreach (Renderer renderer in _renderers)
        {
            if (renderer != null)
                renderer.SetPropertyBlock(null);
        }
    }

    private void OnDisable()
    {
        Clear();
    }

    [ContextMenu("자식 렌더러 모두 담기")]
    private void CollectChildRenderers()
    {
        _renderers = GetComponentsInChildren<Renderer>(true);
    }
}
