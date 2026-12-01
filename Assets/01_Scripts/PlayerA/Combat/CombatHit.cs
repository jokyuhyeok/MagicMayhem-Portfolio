using UnityEngine;

// 공격(총알, 라인 조준)이 공유하는 충돌 결과 고르기. "자기 자신은 맞히지 않는다"는 규칙을 한 곳에 둔다
public static class CombatHit
{
    private static readonly RaycastHit[] s_cameraHitBuffer = new RaycastHit[16];

    // owner(공격한 쪽 루트) 아래의 콜라이더이거나, owner가 파티 멤버일 때 같은 파티의 동료인가.
    // 교체 뒤에도 빠지는 캐릭터의 스킬은 끝까지 이어지는데, 그 탄이 새로 들어온 동료를 맞히지 않게 동료도 "자기 편"으로 본다.
    // 적도 이 함수를 쓰므로 동료 검사는 플레이어 쪽 공격에만 한다 (적에게는 플레이어가 자기 편이 아니다)
    public static bool IsOwn(Collider collider, Transform owner)
    {
        if (owner == null)
            return false;

        if (collider.transform.IsChildOf(owner))
            return true;

        return collider.GetComponentInParent<IPartyMember>() != null && IsPartySide(owner);
    }

    // owner가 파티 멤버 쪽인가. 탄은 owner로 캐릭터 루트(패키지)를 넘기고 IPartyMember는 그 아래 몸에 붙어 있어서 위아래를 모두 본다
    private static bool IsPartySide(Transform owner)
    {
        return owner.GetComponentInParent<IPartyMember>() != null
            || owner.GetComponentInChildren<IPartyMember>(true) != null;
    }

    // Physics.*NonAlloc 결과 중 owner 자신을 뺀 가장 가까운 충돌. 없으면 false
    // (NonAlloc 결과는 거리순이 아니라서 직접 가장 가까운 것을 고른다)
    public static bool TryGetNearest(RaycastHit[] buffer, int count, Transform owner, out RaycastHit nearest)
    {
        float nearestDistance = float.MaxValue;
        bool found = false;
        nearest = default;

        for (int i = 0; i < count; i++)
        {
            RaycastHit candidate = buffer[i];

            if (candidate.distance >= nearestDistance || IsOwn(candidate.collider, owner))
                continue;

            nearestDistance = candidate.distance;
            nearest = candidate;
            found = true;
        }

        return found;
    }

    // 카메라 중앙(십자선)에서 앞으로 쏜 선이 처음 막히는 지점 (owner 자신은 뺀다). 아무것도 없으면 사거리 끝 지점.
    // 총구가 카메라와 다른 위치라서 십자선이 가리키는 곳을 기준으로 삼아야 할 때 쓴다 (총의 조준점, 타겟 없는 스킬의 연출 기준 등).
    // 공유 버퍼를 쓰고 바로 비우므로 메인 스레드에서만 부른다
    public static Vector3 GetCameraAimPoint(Camera camera, Transform owner, float range, LayerMask mask)
    {
        Transform cam = camera.transform;

        int count = Physics.RaycastNonAlloc(
            cam.position, cam.forward, s_cameraHitBuffer, range,
            mask, QueryTriggerInteraction.Ignore);

        return TryGetNearest(s_cameraHitBuffer, count, owner, out RaycastHit hit)
            ? hit.point
            : cam.position + cam.forward * range;
    }
}
