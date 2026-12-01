using System.Collections.Generic;
using UnityEngine;

// 범위 피해 계산: 범위 안의 적을 모두 한 번씩 맞힌다. 원(HitCircle), 앞쪽 부채꼴(HitSector) 또는 지나간 길(HitPath)
// 쓰는 곳: 스킬 범위 타격·E 폭발·Q 후속 피해·급강하 착지(원), R 컷씬 피해(부채꼴)
// 콜라이더가 여러 개인 적도 한 번만 맞는다. 자기 몸은 맞히지 않는다
// 중심(또는 길)과 적 사이에 벽이 있으면 맞지 않는다 (기획서: 피해는 벽이 차단). 판단 규칙은 PlayerBHitRule
// 맞은 적마다 불을 elementAmount만큼 쌓는다. 폭발 가능 여부는 B를 조작 중인지로 정한다 (PlayerBElement)
// 연출(흔들림·카메라·이펙트)은 부르는 쪽이 맡는다
public static class PlayerBSkillAreaDamage
{
    private const float CenterHeight = 1f;  // 폭발 중심을 바닥에서 띄우는 높이(m) = 적 몸통 높이
    private const float SectorHeight = 4f;  // 부채꼴이 위아래로 닿는 높이(m). 큰 적·조금 뜬 적도 맞게 넉넉히

    // 한 번 만들어 두고 비워서 다시 쓴다 (매번 new 하면 쓰레기 메모리가 생긴다)
    // 부채꼴은 30m처럼 넓게 찾으므로 바닥·벽 콜라이더까지 넉넉히 담는다
    private static readonly Collider[] s_overlapBuffer = new Collider[128];
    private static readonly HashSet<IDamageable> s_hitTargets = new HashSet<IDamageable>();

    // groundCenter = 바닥 높이의 중심점, wallMask = 벽으로 볼 레이어
    // owner = 폭발을 일으킨 B (자기 몸 제외, 피해 정보의 공격자), elementAmount = 적마다 쌓을 불
    // hitCenters = 맞은 적의 몸 가운데(콜라이더 중심)를 담을 목록 (이펙트용, 필요 없으면 null)
    public static void HitCircle(Vector3 groundCenter, float radius, float damage, float elementAmount, LayerMask wallMask, Transform owner, List<Vector3> hitCenters = null)
    {
        if (hitCenters != null) hitCenters.Clear();

        damage = CommonStatManager.Apply(CommonStat.AttackPower, damage);
        bool canBurst = PlayerBElement.IsControlled(PlayerBElement.FindInput(owner)); // 한 번만 읽는다

        Vector3 center = groundCenter + Vector3.up * CenterHeight;
        int count = Physics.OverlapSphereNonAlloc(center, radius, s_overlapBuffer, ~0, QueryTriggerInteraction.Ignore);

        s_hitTargets.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider hit = s_overlapBuffer[i];

            // 자기 몸, 피해 못 받는 것, 이미 맞힌 적, 폭발 중심에서 벽에 막힌 적은 건너뛴다
            if (!PlayerBHitRule.TryHit(hit, owner, center, s_hitTargets, wallMask, out IDamageable target)) continue;

            Vector3 point = PlayerBHitRule.ClosestPoint(hit, center);
            Vector3 direction = point - center;
            direction.y = 0f;

            target.TakeDamage(new DamageInfo
            {
                Amount = damage,
                Element = DamageElement.Fire,
                Point = point,
                Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : owner.forward,
                Source = owner.gameObject,
                ElementAmount = elementAmount,
                CanTriggerBurst = canBurst
            });

            if (hitCenters != null) hitCenters.Add(hit.bounds.center);
        }

        s_hitTargets.Clear();
    }

    // B 앞쪽 부채꼴 안의 적을 한 번씩 맞힌다 (R 컷씬 피해)
    // groundOrigin = 바닥 높이의 B 위치, direction = 부채꼴이 향하는 수평 방향 (0도), range = 길이, angle = 전체 각도
    // 벽 검사는 B 몸통 높이에서. 맞은 적의 몸 가운데(콜라이더 중심)를 hitCenters에 담는다 (이펙트용)
    public static void HitSector(Vector3 groundOrigin, Vector3 direction, float range, float angle, float damage, float elementAmount, LayerMask wallMask, Transform owner, List<Vector3> hitCenters)
    {
        hitCenters.Clear();
        damage = CommonStatManager.Apply(CommonStat.AttackPower, damage);
        bool canBurst = PlayerBElement.IsControlled(PlayerBElement.FindInput(owner));

        Vector3 center = groundOrigin + Vector3.up * CenterHeight;
        int count = Physics.OverlapSphereNonAlloc(center, range, s_overlapBuffer, ~0, QueryTriggerInteraction.Ignore);

        s_hitTargets.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider hit = s_overlapBuffer[i];

            // 부채꼴 밖이면 건너뛴다 (적 콜라이더에서 B에 가장 가까운 점 기준)
            if (!PlayerBSector.Contains(center, direction, hit, range, angle, SectorHeight, out Vector3 point)) continue;

            if (!PlayerBHitRule.TryHit(hit, owner, center, s_hitTargets, wallMask, out IDamageable target)) continue;

            target.TakeDamage(new DamageInfo
            {
                Amount = damage,
                Element = DamageElement.Fire,
                Point = point,
                Direction = direction,
                Source = owner.gameObject,
                ElementAmount = elementAmount,
                CanTriggerBurst = canBurst
            });

            hitCenters.Add(hit.bounds.center);
        }

        s_hitTargets.Clear();
    }

    // 지나간 길(start → end, 바닥 높이) 위의 적을 한 번씩 맞힌다. 맞은 자리를 hitPoints에 담는다 (이펙트용)
    // 벽 검사는 길에서 적에게 가장 가까운 점 기준
    public static void HitPath(Vector3 groundStart, Vector3 groundEnd, float radius, float damage, float elementAmount, LayerMask wallMask, Transform owner, List<Vector3> hitPoints)
    {
        damage = CommonStatManager.Apply(CommonStat.AttackPower, damage);
        bool canBurst = PlayerBElement.IsControlled(PlayerBElement.FindInput(owner));

        Vector3 start = groundStart + Vector3.up * CenterHeight;
        Vector3 end = groundEnd + Vector3.up * CenterHeight;
        int count = Physics.OverlapCapsuleNonAlloc(start, end, radius, s_overlapBuffer, ~0, QueryTriggerInteraction.Ignore);

        s_hitTargets.Clear();

        for (int i = 0; i < count; i++)
        {
            Collider hit = s_overlapBuffer[i];
            Vector3 origin = ClosestOnSegment(start, end, hit.bounds.center);

            if (!PlayerBHitRule.TryHit(hit, owner, origin, s_hitTargets, wallMask, out IDamageable target)) continue;

            Vector3 point = PlayerBHitRule.ClosestPoint(hit, origin);
            Vector3 direction = end - start;
            direction.y = 0f;

            target.TakeDamage(new DamageInfo
            {
                Amount = damage,
                Element = DamageElement.Fire,
                Point = point,
                Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : owner.forward,
                Source = owner.gameObject,
                ElementAmount = elementAmount,
                CanTriggerBurst = canBurst
            });

            if (hitPoints != null) hitPoints.Add(point);
        }

        s_hitTargets.Clear();
    }

    // 선분 a-b 위에서 p에 가장 가까운 점
    private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float lengthSq = ab.sqrMagnitude;

        if (lengthSq < 0.0001f) return a;

        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lengthSq);
        return a + ab * t;
    }
}