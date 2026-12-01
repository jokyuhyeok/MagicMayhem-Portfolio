using UnityEngine;

// 부채꼴 판정 계산 (칼 판정 PlayerBSwordHitbox의 Sector 모양이 쓴다)
// B 몸 중심에서 앞쪽(정면을 YawOffset만큼 돌린 방향)으로 반경 Range, 전체 각도 Angle인 부채꼴
// 위아래로는 몸 중심에서 ±Height까지
//
// 적 중심이 아니라 적 콜라이더에서 B에 가장 가까운 점으로 본다 → 몸통 가장자리가 걸쳐도 맞는다
public static class PlayerBSector
{
    private const int GizmoSegments = 24; // Scene 뷰에 호를 그릴 때 나누는 수

    // 부채꼴이 가리키는 방향 (정면을 좌우로 yawOffset도 돌린 수평 방향)
    public static Vector3 GetDirection(Transform body, float yawOffset)
    {
        Vector3 forward = body.forward;
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;

        return Quaternion.AngleAxis(yawOffset, Vector3.up) * forward.normalized;
    }

    // collider가 부채꼴 안에 걸쳐 있으면 true. point = 콜라이더에서 몸 중심에 가장 가까운 점 (맞은 자리)
    public static bool Contains(Vector3 center, Vector3 direction, Collider collider, float range, float angle, float height, out Vector3 point)
    {
        point = PlayerBHitRule.ClosestPoint(collider, center);

        // 1. 높이: 몸 중심에서 위아래 height 안
        if (Mathf.Abs(point.y - center.y) > height) return false;

        // 2. 거리: 수평 거리가 반경 안
        Vector3 flat = point - center;
        flat.y = 0f;

        if (flat.sqrMagnitude > range * range) return false;

        // 3. 각도: 360도 이상이면 원이라 각도는 보지 않는다. 몸에 겹쳐 있으면(거리 거의 0) 맞는 것으로 본다
        if (angle >= 360f || flat.sqrMagnitude < 0.0001f) return true;

        return Vector3.Angle(direction, flat) <= angle * 0.5f;
    }

    // Scene 뷰에 부채꼴을 그린다 (몸 중심 높이의 수평 호와 양쪽 끝 선)
    public static void DrawGizmo(Vector3 center, Vector3 direction, float range, float angle)
    {
        float half = Mathf.Min(angle, 360f) * 0.5f;
        Vector3 previous = center + Quaternion.AngleAxis(-half, Vector3.up) * direction * range;

        if (angle < 360f) Gizmos.DrawLine(center, previous);

        for (int i = 1; i <= GizmoSegments; i++)
        {
            float a = Mathf.Lerp(-half, half, (float)i / GizmoSegments);
            Vector3 next = center + Quaternion.AngleAxis(a, Vector3.up) * direction * range;
            Gizmos.DrawLine(previous, next);
            previous = next;
        }

        if (angle < 360f) Gizmos.DrawLine(center, previous);
    }
}
