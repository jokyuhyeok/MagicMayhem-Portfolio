using UnityEngine;

// 순간이동/호 이동 효과가 같이 쓰는 "기준점 주위의 자리" 계산.
// 자리(offset)는 시전 순간의 축(SkillContext.Axis) 기준이다.
//   X = 축의 오른쪽(+) / 왼쪽(-)   Y = 높이   Z = 축 방향으로 기준점 너머(+) / 이쪽(-)
// 기준점에서 그 자리까지 벽 같은 장애물에 막히면 그 앞에서 멈춘다. 기준점이 된 타겟 자신의 몸은 장애물로 보지 않는다.
public static class SkillPlacement
{
    private const int HitBufferSize = 8;
    private const float WallSkin = 0.05f;

    private static readonly RaycastHit[] s_hitBuffer = new RaycastHit[HitBufferSize];

    // 발 위치로 돌려준다. feetBelowAim은 타겟 조준 위치(보통 가슴)에서 발 높이까지의 차이다
    public static Vector3 GetFeetAroundTarget(SkillContext context, Vector3 offset, float feetBelowAim,
        LayerMask obstacleMask, float clearanceRadius)
    {
        Vector3 anchor = context.AnchorPosition;
        Vector3 axis = context.Axis;
        Vector3 right = Vector3.Cross(Vector3.up, axis);

        // 몸통 중심 기준으로 목표를 정하고, 기준점에서 거기까지 막히는지 본다
        Vector3 desiredCenter = anchor + right * offset.x + axis * offset.z + Vector3.up * offset.y;
        Vector3 center = ClampToObstacle(anchor, desiredCenter, context.Caster, context.Target, obstacleMask, clearanceRadius);

        return center - Vector3.up * feetBelowAim;
    }

    // 시전 자리(startFeet)에서 direction(수평)으로 distance만큼 간 발 위치. 가다가 벽에 막히면 그 앞에서 멈춘다 (기준점/타겟과 상관없이 플레이어 자리 기준)
    public static Vector3 GetFeetFromStart(SkillContext context, Vector3 startFeet, Vector3 direction, float distance,
        float feetBelowAim, LayerMask obstacleMask, float clearanceRadius)
    {
        Vector3 startCenter = startFeet + Vector3.up * feetBelowAim;
        Vector3 desiredCenter = startCenter + direction * Mathf.Max(0f, distance);
        Vector3 center = ClampToObstacle(startCenter, desiredCenter, context.Caster, context.Target, obstacleMask, clearanceRadius);

        return center - Vector3.up * feetBelowAim;
    }

    // anchor에서 desired로 가다가 처음 막히는 곳 앞까지만 간다
    private static Vector3 ClampToObstacle(Vector3 anchor, Vector3 desired, Transform owner, ITargetable target,
        LayerMask obstacleMask, float clearanceRadius)
    {
        Vector3 delta = desired - anchor;
        float distance = delta.magnitude;

        if (distance < 0.01f)
            return desired;

        Vector3 direction = delta / distance;

        int count = Physics.SphereCastNonAlloc(
            anchor, clearanceRadius, direction, s_hitBuffer, distance,
            obstacleMask, QueryTriggerInteraction.Ignore);

        // 자기 자신과 타겟 자신의 콜라이더는 빼고 가장 가까운 충돌을 찾는다.
        // (타겟 몸에 걸려 거리가 0으로 잡히면 타겟 안으로 들어가 버리기 때문이다)
        float nearest = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = s_hitBuffer[i];

            if (candidate.distance >= nearest
                || CombatHit.IsOwn(candidate.collider, owner.root)
                || IsTargetBody(candidate.collider, target))
                continue;

            nearest = candidate.distance;
        }

        return nearest == float.MaxValue
            ? desired
            : anchor + direction * Mathf.Max(0f, nearest - WallSkin);
    }

    private static bool IsTargetBody(Collider collider, ITargetable target)
    {
        return target != null && collider.GetComponentInParent<ITargetable>() == target;
    }
}
