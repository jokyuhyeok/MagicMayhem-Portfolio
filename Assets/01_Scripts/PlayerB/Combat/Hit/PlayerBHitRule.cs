using System.Collections.Generic;
using UnityEngine;

// "이 콜라이더를 맞춰도 되나?"에 관한 규칙
// B의 공격 판정 (칼, 스킬 폭발)이 함께 쓴다
//
// 맞힐 수 없는 경우
//  1. 자기 몸일 때 (CombatHit.IsOwn)
//  2. IDamageable이 없을 때 (바닥이나 벽)
//  3. 이번 판정에서 이미 맞은 적일 때
//  4. 기준점과 적 사이에 벽이 있을 때
//
// 이를 통과한 적만 "맞은 목록"에 넣고, 최근에 때린 적으로 기억한다 (PlayerBRecentTarget)
// 벽에 막힌 적은 넣지 않음 -> 벽 옆으로 돌아 나오면 맞을 수 있다
//
// 벽인 걸 어떻게 인식하나?
// Ray에 걸린 것 중에 자기 몸 X, 적(IDamageable) X, 트리거 X인 모든 콜라이더
// 다른 적은 벽으로 치지 않는다
// 벽 전용 레이어는 없으므로 wallMask는 Everything으로 사용 -> 나중에 정해지면 바꿀 계획

public static class PlayerBHitRule
{
    private const int RayBufferSize = 16; // 하나의 선 위에서 볼 수 있는 콜라이더 수

    private static readonly RaycastHit[] s_rayBuffer = new RaycastHit[RayBufferSize]; // 만들어두고 재사용

    // ----------------------- 판정할 때 부르는 함수들 ----------------------

    // other를 맞혀도 되면 true, 그 적(target)을 반환하고, 맞은 목록(hitTargets)에 넣는다
    // origin = 벽 검사를 시작할 지점 (칼은 B 가슴, 폭발은 폭발 중심)
    public static bool TryHit(Collider other, Transform owner, Vector3 origin, HashSet<IDamageable> hitTargets,
        LayerMask wallMask, out IDamageable target)
    {
        target = null;

        if (CombatHit.IsOwn(other, owner)) return false; // 1. 자기 몸일 때

        IDamageable damageable = other.GetComponentInParent<IDamageable>(); // 2. IDamageable이 없을 때
        if (damageable == null) return false;

        if (hitTargets.Contains(damageable)) return false; // 3. 이번 판정에서 이미 맞은 적 (벽 검사보다 우선)

        if (IsBlocked(origin, other.bounds.center, owner, wallMask)) return false; // 4. 벽에 막혔을 때 (목록에 안 넣는다)

        hitTargets.Add(damageable);
        target = damageable;
        PlayerBRecentTarget.Remember(other); // 최근에 때린 적 (R 중심 고르기)
        return true;
    }

    // origin과 point 사이에 벽이 있나?
    // 4. 벽에 막혔을 때에 필요한 함수
    public static bool IsBlocked(Vector3 origin, Vector3 point, Transform owner, LayerMask wallMask)
    {
        Vector3 toPoint = point - origin;
        float distance = toPoint.magnitude;

        if (distance < 0.01f) return false; // 둘이 붙어있으면 false

        // 선 위의 모든 것을 본다 (첫 충돌에 보면 앞에선 적에서 멈춰 그 뒤의 벽을 못 본다)
        int count = Physics.RaycastNonAlloc(origin, toPoint / distance, s_rayBuffer, distance, wallMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hit = s_rayBuffer[i].collider;

            if (CombatHit.IsOwn(hit, owner)) continue; // 자기 몸
            if (hit.GetComponentInParent<IDamageable>() != null) continue; // 적 (맞히려는 적 자신도 포함)

            return true; // 그 밖의 콜라이더 = 벽
        }

        return false;
    }

    // collider에서 position에 가장 가까운 점 (맞은 자리, 부채꼴 판정에 쓴다)
    // Unity의 ClosestPoint는 Box·Sphere·Capsule·볼록(Convex) MeshCollider만 된다
    // 그 밖의 콜라이더(볼록 아닌 맵 메쉬, 지형 등)에 부르면 경고가 쏟아지므로, 그때는 영역 상자(Bounds) 기준으로 구한다
    public static Vector3 ClosestPoint(Collider collider, Vector3 position)
    {
        if (CanUseExactClosestPoint(collider)) return collider.ClosestPoint(position);

        return collider.ClosestPointOnBounds(position);
    }

    private static bool CanUseExactClosestPoint(Collider collider)
    {
        if (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider) return true;

        MeshCollider meshCollider = collider as MeshCollider;
        return meshCollider != null && meshCollider.convex;
    }
}