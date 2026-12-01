using System.Collections.Generic;
using UnityEngine;

// 사거리 안에서 가장 가까운 타겟을 찾는다 (A의 TargetRegistry 목록을 읽기만 한다)
// 스킬(중심 고르기)과 일반 공격(자동 조준)이 같이 쓴다
public static class PlayerBTargetFinder
{
    // 수평 거리 기준으로 range 안의 가장 가까운 타겟. 없으면 null
    // autoAim = 일반 공격 자동 조준: 자동 조준에서 빠진 적(IAutoAimTarget)은 건너뛰고, 자동 조준 전용 대상(양초 등)도 함께 본다
    public static ITargetable FindNearest(Vector3 origin, float range, bool autoAim = false)
    {
        ITargetable nearest = null;
        float nearestSqr = range * range;

        FindNearestIn(TargetRegistry.All, origin, autoAim, ref nearest, ref nearestSqr);

        if (autoAim)
            FindNearestIn(TargetRegistry.AutoAimOnly, origin, true, ref nearest, ref nearestSqr);

        return nearest;
    }

    private static void FindNearestIn(IReadOnlyList<ITargetable> targets, Vector3 origin, bool autoAim,
        ref ITargetable nearest, ref float nearestSqr)
    {
        // foreach 대신 for: 인터페이스 목록을 foreach로 돌면 매번 메모리가 새로 잡힌다
        for (int i = 0; i < targets.Count; i++)
        {
            ITargetable target = targets[i];

            if (!IsValid(target) || (autoAim && !CanAutoAim(target))) continue;

            Vector3 offset = target.AimPosition - origin;
            offset.y = 0f;

            float sqr = offset.sqrMagnitude;

            if (sqr <= nearestSqr)
            {
                nearestSqr = sqr;
                nearest = target;
            }
        }
    }

    // 타겟이 유효하고 origin에서 수평 거리 range 안에 있는가 (콤보 중 노리던 적을 계속 노릴지 정할 때)
    // autoAim이면 자동 조준에서 빠진 적도 false (콤보 중 보스가 페이즈 전환으로 빠지면 다음 타에서 새로 찾는다)
    public static bool IsInRange(ITargetable target, Vector3 origin, float range, bool autoAim = false)
    {
        if (!IsValid(target) || (autoAim && !CanAutoAim(target))) return false;

        Vector3 offset = target.AimPosition - origin;
        offset.y = 0f;

        return offset.sqrMagnitude <= range * range;
    }

    // 살아 있고(파괴되지 않았고) 타겟이 될 수 있는가
    public static bool IsValid(ITargetable target)
    {
        // 파괴된 MonoBehaviour는 C#에서 null이 아니라서 Unity 방식(== null)으로 한 번 더 확인한다
        if (target == null || (target is Object unityObject && unityObject == null)) return false;

        return target.IsTargetable;
    }

    // 자동 조준 대상이 될 수 있는가 (IAutoAimTarget을 구현하지 않았으면 항상 true)
    private static bool CanAutoAim(ITargetable target)
    {
        return !(target is IAutoAimTarget autoAimTarget) || autoAimTarget.CanAutoAim;
    }
}
