using UnityEngine;
using UnityEngine.Rendering;

// 맵의 작은 정적 렌더러(표지판, 소품, 건물의 작은 장식 등)를 시작할 때 한 번 손본다.
//   1. 화면에서 일정 크기보다 작아지면 그리지 않는다 (렌더러마다 LOD 하나짜리 LODGroup, 컬링만 씀)
//   2. 그림자를 끈다 (작은 물체의 그림자는 거의 안 보이는데 그림자 패스에서 그리기 호출이 늘어남)
// 레이어를 옮기지 않으므로 콜라이더·레이캐스트 판정은 그대로다. 씬 파일에는 아무것도 저장하지 않는다.
// 정적 배칭된 렌더러만 다루므로 캐릭터, 몬스터, 이펙트, 나중에 생기는 물체는 건드리지 않는다
public class SmallPropCulling : MonoBehaviour
{
    [Tooltip("가장 긴 변이 이 길이(m)보다 짧은 렌더러를 대상으로 한다")]
    [SerializeField][Min(0.1f)] private float _maxSize = 3f;

    [Tooltip("화면 높이 대비 이 비율보다 작게 보이면 그리지 않는다. 0.025면 FOV 45·LOD Bias 2 기준 1m 물체가 약 100m에서 사라짐")]
    [SerializeField][Range(0.001f, 0.2f)] private float _cullScreenHeight = 0.025f;

    [SerializeField] private bool _cull = true;
    [SerializeField] private bool _disableShadows = true;

    // 정적 배칭은 씬의 Awake가 끝난 뒤에 이루어지므로 Start에서 처리한다 (Awake에서는 isPartOfStaticBatch가 아직 false)
    private void Start()
    {
        int culled = 0;
        int shadowsOff = 0;

        foreach (MeshRenderer renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!renderer.enabled || !renderer.isPartOfStaticBatch) continue;

            Vector3 size = renderer.bounds.size;
            if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) >= _maxSize) continue;

            if (_disableShadows && renderer.shadowCastingMode != ShadowCastingMode.Off)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                shadowsOff++;
            }

            // 이미 LODGroup이 있는 물체는 그 설정을 따른다
            if (_cull && !renderer.TryGetComponent(out LODGroup _))
            {
                LODGroup group = renderer.gameObject.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(_cullScreenHeight, new Renderer[] { renderer }) });
                group.RecalculateBounds();
                culled++;
            }
        }

        Debug.Log($"[SmallPropCulling] 거리 컬링 {culled}개, 그림자 끔 {shadowsOff}개", this);
    }
}
