using UnityEngine;

// NPC 모델을 시작할 때 발밑 땅에 내려놓는다.
// 보상 NPC(NPC_Test)는 웨이브 지점마다 놓인 높이가 달라서, 모델을 고정 높이에 두면 떠 있거나 파묻힌다.
// 이 컴포넌트가 붙은 오브젝트의 원점이 발 위치여야 한다.
public class NpcGroundSnap : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _searchUp = 2f;    // 이만큼 위에서부터
    [SerializeField, Min(0.1f)] private float _searchDown = 6f; // 이만큼 아래까지 땅을 찾는다
    [SerializeField] private LayerMask _groundLayers = ~0;

    private static readonly RaycastHit[] s_hits = new RaycastHit[16];

    private void Start()
    {
        Snap();
    }

    public void Snap()
    {
        // 자기 NPC(부모)의 콜라이더와 트리거는 땅으로 치지 않는다
        Transform owner = transform.parent != null ? transform.parent : transform;
        Vector3 origin = transform.position + Vector3.up * _searchUp;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_hits, _searchUp + _searchDown, _groundLayers, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        Vector3 point = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_hits[i];
            if (hit.collider.transform.IsChildOf(owner)) continue;
            if (hit.collider.attachedRigidbody != null) continue; // 플레이어·몬스터 같은 움직이는 대상은 제외
            if (hit.distance < best)
            {
                best = hit.distance;
                point = hit.point;
            }
        }

        if (best < float.MaxValue)
            transform.position = new Vector3(transform.position.x, point.y, transform.position.z);
    }
}
