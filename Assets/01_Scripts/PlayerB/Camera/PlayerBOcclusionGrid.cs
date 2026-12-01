using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// B 투명화(PlayerBOcclusionFade)가 쓰는 "가릴 수 있는 메쉬 렌더러" 목록을 바닥 칸(CellSize m)으로 나눠 담아 둔다
// 매 프레임 맵 전체(실맵 2만여 개)를 검사하지 않고, 카메라 → B 선분이 지나는 칸의 렌더러만 꺼내 준다
//   1. 모으기: 씬이 로드될 때, 기준(레이어·크기)이 바뀔 때, refreshInterval이 0보다 크면 그 간격마다 (0이면 다시 모으지 않음)
//      규칙은 A의 OcclusionRendererCache와 같다 (레이어, 가장 긴 변 maxSize 이하, 플레이어·적 몸 제외)
//      A 캐시를 같이 쓰지 않는 이유: A와 B의 레이어가 달라 교체할 때마다 서로 다시 모으고(34ms), A 캐시는 칸 나누기가 없다
//   2. 칸: 렌더러 영역(Bounds)이 걸친 수평(x, z) 칸마다 번호를 넣는다. 영역은 모을 때의 값 (움직이지 않는 배경이 대상)
//   3. 꺼내기: 선분을 감싼 상자(+여유)에 걸친 칸들의 번호를 중복 없이 돌려준다
public static class PlayerBOcclusionGrid
{
    private const float CellSize = 10f;

    private static readonly List<OcclusionRendererCache.Entry> s_entries = new List<OcclusionRendererCache.Entry>();
    private static readonly Dictionary<long, List<int>> s_cells = new Dictionary<long, List<int>>();

    private static int[] s_stamp = new int[0]; // 번호마다 마지막으로 꺼낸 회차 (한 번 꺼낼 때 중복을 빼는 데 쓴다)
    private static int s_query;
    private static int s_layerMask;
    private static float s_maxSize;
    private static float s_builtAt;
    private static bool s_built;

    public static IReadOnlyList<OcclusionRendererCache.Entry> Entries => s_entries;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        s_entries.Clear();
        s_cells.Clear();
        s_built = false;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        s_built = false;
    }

    // from → to 선분에서 margin(m) 안쪽 칸에 걸친 렌더러 번호를 results에 담는다 (번호는 Entries의 위치)
    public static void Query(Vector3 from, Vector3 to, float margin, LayerMask layerMask, float maxSize, float refreshInterval, List<int> results)
    {
        results.Clear();

        bool stale = !s_built
            || s_layerMask != layerMask.value
            || !Mathf.Approximately(s_maxSize, maxSize)
            || (refreshInterval > 0f && Time.unscaledTime - s_builtAt >= refreshInterval);

        if (stale) Build(layerMask.value, maxSize);

        int minX = ToCell(Mathf.Min(from.x, to.x) - margin);
        int maxX = ToCell(Mathf.Max(from.x, to.x) + margin);
        int minZ = ToCell(Mathf.Min(from.z, to.z) - margin);
        int maxZ = ToCell(Mathf.Max(from.z, to.z) + margin);

        s_query++;

        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                if (!s_cells.TryGetValue(Key(x, z), out List<int> cell)) continue;

                for (int i = 0; i < cell.Count; i++)
                {
                    int index = cell[i];

                    if (s_stamp[index] == s_query) continue;

                    s_stamp[index] = s_query;
                    results.Add(index);
                }
            }
        }
    }

    private static void Build(int layerMask, float maxSize)
    {
        s_entries.Clear();
        s_cells.Clear();
        s_layerMask = layerMask;
        s_maxSize = maxSize;
        s_builtAt = Time.unscaledTime;
        s_built = true;

        MeshRenderer[] all = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        for (int i = 0; i < all.Length; i++)
        {
            MeshRenderer renderer = all[i];

            if ((layerMask & (1 << renderer.gameObject.layer)) == 0) continue;

            // 플레이어(A·B)와 타겟(적)의 몸은 가림으로 보지 않는다
            if (renderer.GetComponentInParent<CharacterController>() != null || renderer.GetComponentInParent<PlayerAState>() != null
                || renderer.GetComponentInParent<ITargetable>() != null) continue;

            Bounds bounds = renderer.bounds;

            if (Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) > maxSize) continue;

            int index = s_entries.Count;
            s_entries.Add(new OcclusionRendererCache.Entry { Renderer = renderer, Bounds = bounds });

            for (int x = ToCell(bounds.min.x); x <= ToCell(bounds.max.x); x++)
            {
                for (int z = ToCell(bounds.min.z); z <= ToCell(bounds.max.z); z++)
                {
                    long key = Key(x, z);

                    if (!s_cells.TryGetValue(key, out List<int> cell))
                    {
                        cell = new List<int>();
                        s_cells.Add(key, cell);
                    }

                    cell.Add(index);
                }
            }
        }

        s_stamp = new int[s_entries.Count];
        s_query = 0;
    }

    private static int ToCell(float value)
    {
        return Mathf.FloorToInt(value / CellSize);
    }

    private static long Key(int x, int z)
    {
        return ((long)x << 32) | (uint)z;
    }
}
