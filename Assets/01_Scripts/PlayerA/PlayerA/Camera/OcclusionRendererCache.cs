using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// 가린 물체 투명화(PlayerAOcclusionFade)가 쓰는 "씬의 메쉬 렌더러와 그 영역(Bounds)" 목록.
// 캐릭터마다 따로 모으지 않고 한 번만 모아 모든 캐릭터가 같이 쓴다. 조작 캐릭터가 교체돼도 다시 모으지 않는다.
// 다음 경우에 다시 모은다: 처음 쓸 때, 씬이 로드될 때, 레이어/크기 기준이 바뀔 때, 갱신 간격이 지났을 때(맵을 나중에 생성하는 경우를 위한 것)
// 영역은 모을 때의 값을 기억한다. 움직이지 않는 배경 소품이 대상이다.
public static class OcclusionRendererCache
{
    public struct Entry
    {
        public Renderer Renderer;
        public Bounds Bounds;
    }

    private static readonly List<Entry> s_entries = new List<Entry>();

    private static int s_layerMask;
    private static float s_maxSize;
    private static float s_builtAt;
    private static bool s_built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        s_entries.Clear();
        s_built = false;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Invalidate();
    }

    // 다음 Get에서 다시 모으게 한다. 맵을 코드로 생성한 직후에 부르면 바로 반영된다
    public static void Invalidate()
    {
        s_built = false;
    }

    // layerMask 레이어의 메쉬 렌더러 중 가장 긴 변이 maxSize 이하인 것을 돌려준다.
    // refreshInterval이 0보다 크면 그 시간(초)마다 다시 모으고, 0이면 Invalidate나 기준 변경 전까지 다시 모으지 않는다
    public static IReadOnlyList<Entry> Get(LayerMask layerMask, float maxSize, float refreshInterval, bool log)
    {
        bool stale = !s_built
            || s_layerMask != layerMask.value
            || !Mathf.Approximately(s_maxSize, maxSize)
            || (refreshInterval > 0f && Time.unscaledTime - s_builtAt >= refreshInterval);

        if (stale)
            Build(layerMask.value, maxSize, log);

        return s_entries;
    }

    private static void Build(int layerMask, float maxSize, bool log)
    {
        s_entries.Clear();
        s_layerMask = layerMask;
        s_maxSize = maxSize;
        s_builtAt = Time.unscaledTime;
        s_built = true;

        MeshRenderer[] all = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int tooLarge = 0;

        for (int i = 0; i < all.Length; i++)
        {
            MeshRenderer renderer = all[i];

            if ((layerMask & (1 << renderer.gameObject.layer)) == 0)
                continue;

            // 플레이어와 타겟(적)의 몸은 가림으로 보지 않는다
            if (renderer.GetComponentInParent<PlayerAState>() != null || renderer.GetComponentInParent<ITargetable>() != null)
                continue;

            Bounds bounds = renderer.bounds;

            if (Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z) > maxSize)
            {
                tooLarge++;
                continue;
            }

            s_entries.Add(new Entry { Renderer = renderer, Bounds = bounds });
        }

        if (log)
            Debug.Log($"[OcclusionRendererCache] 렌더러 {s_entries.Count}개 수집 (씬 전체 {all.Length}개, 너무 커서 제외 {tooLarge}개)");
    }
}
