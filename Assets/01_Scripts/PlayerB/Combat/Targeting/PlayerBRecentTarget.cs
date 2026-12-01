using UnityEngine;

// B가 가장 최근에 때린 적을 기억한다 (R 스킬 중심 고르기: 고정한 적이 없을 때 다음 후보)
// 칼·범위 피해는 PlayerBHitRule.TryHit, 검기는 PlayerBSwordWave가 맞힐 때 알려 준다
// B는 하나뿐이라 한 곳(static)에 적어 둔다
public static class PlayerBRecentTarget
{
    private static ITargetable s_target; // 마지막으로 때린 적
    private static float s_time;         // 그때의 게임 시간

    // 맞힌 콜라이더의 주인이 타겟이 될 수 있는 적이면 기억한다
    public static void Remember(Collider hit)
    {
        ITargetable target = hit.GetComponentInParent<ITargetable>();

        if (target == null) return;

        s_target = target;
        s_time = Time.time;
    }

    // maxAge초 안에 때렸고 아직 살아 있는 적. 없으면 null (maxAge 0 = 쓰지 않음)
    public static ITargetable Get(float maxAge)
    {
        if (maxAge <= 0f) return null;

        // 플레이를 다시 시작하면 Time.time이 0부터 다시 센다 → 지난 플레이의 기록은 버린다
        if (s_time > Time.time || Time.time - s_time > maxAge) return null;

        if (!PlayerBTargetFinder.IsValid(s_target)) return null;

        return s_target;
    }
}
