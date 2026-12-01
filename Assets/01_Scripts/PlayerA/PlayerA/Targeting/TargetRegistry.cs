using System.Collections.Generic;
using UnityEngine;

// 타겟이 될 수 있는 대상의 목록. 대상이 켜질 때 Register, 꺼질 때 Unregister를 부른다.
// 매번 FindObjects나 OverlapSphere로 찾지 않아도 되고, 적 종류가 늘어도 타겟팅 코드는 바뀌지 않는다.
public static class TargetRegistry
{
    private static readonly List<ITargetable> s_targets = new List<ITargetable>();
    // 자동 조준에만 잡히는 대상 (보스 기믹 오브젝트 등). 락온·미니맵 같은 All을 읽는 곳에는 나타나지 않는다
    private static readonly List<ITargetable> s_autoAimOnly = new List<ITargetable>();

    public static IReadOnlyList<ITargetable> All => s_targets;
    public static IReadOnlyList<ITargetable> AutoAimOnly => s_autoAimOnly;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 비운다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_targets.Clear();
        s_autoAimOnly.Clear();
    }

    public static void RegisterAutoAimOnly(ITargetable target)
    {
        if (target != null && !s_autoAimOnly.Contains(target))
            s_autoAimOnly.Add(target);
    }

    public static void UnregisterAutoAimOnly(ITargetable target)
    {
        s_autoAimOnly.Remove(target);
    }

    public static void Register(ITargetable target)
    {
        if (target != null && !s_targets.Contains(target))
            s_targets.Add(target);
    }

    public static void Unregister(ITargetable target)
    {
        s_targets.Remove(target);
    }
}
