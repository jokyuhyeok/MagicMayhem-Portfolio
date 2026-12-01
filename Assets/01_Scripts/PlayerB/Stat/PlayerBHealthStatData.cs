using UnityEngine;

// B 체력·피격 수치. 코드에서는 PlayerBStat.Health로 읽는다
// 기본값은 A(PlayerAHealthStatData)와 같게 맞춘다 (임시값)
// 파일 위치: Assets/Resources/Stat/PlayerB/PlayerBHealthStatData.asset
[CreateAssetMenu(fileName = "PlayerBHealthStatData", menuName = "PlayerB/Stat/Health")]
public class PlayerBHealthStatData : ScriptableObject
{
    [Header("체력")]
    [Label("최대 체력", "B의 기본 최대 체력. 증강 배율(CommonStatManager)을 곱한 값이 실제 최대 체력이 된다")]
    public float MaxHealth = 100f;

    [Header("피격")]
    [Label("피격 후 무적(초)", "맞은 직후 이 시간 동안은 다시 맞지 않는다 (연속 피격 방지). 0이면 없음")]
    public float HitInvincibleTime = 0.6f;

    [Label("넉백 힘", "맞은 방향으로 밀려나는 시작 속도(m/s). 피격 동안 서서히 줄어든다. 0이면 밀리지 않는다")]
    public float HitKnockbackStrength = 6f;

    [Label("피격 모션 상태 이름", "Animator의 피격 모션 상태 이름. 비워 두면 모션 없이 경직만 한다")]
    public string HitStateName = "Hit";

    [Label("피격 모션 전환 시간(초)", "지금 모션에서 피격 모션으로 섞이는 시간")]
    public float HitCrossFade = 0.05f;

    [Label("피격 모션 간격(번)", "이 횟수만큼 맞을 때마다 한 번 피격 모션·경직·넉백을 한다. 나머지는 체력만 깎이고 연출만 난다 (하던 행동은 그대로). 1이면 매번")]
    public int HitMotionEvery = 2;

    [Label("피격 경직 시간(초)", "맞은 뒤 움직이지 못하는 시간. 모션이 있어도 없어도 이 시간만큼 경직한다 (임시값)")]
    public float HitStunTime = 0.45f;

    [Label("피격 행동 취소 시작(0~1)", "경직 시간의 이 비율 이후부터 이동·공격·회피 입력이 경직을 끊는다")]
    public float HitMoveCancelStart = 0.7f;

    [Label("피격 연출", "맞는 순간 내는 연출 (카메라 흔들림, 히트스톱 등). 스킬 중에 맞아도 낸다. 비워 두면 없음")]
    public GameFeelProfile HitFeel;

    // 인스펙터에서 잘못된 값을 넣어도 바로잡는다
    private void OnValidate()
    {
        MaxHealth = Mathf.Max(1f, MaxHealth);
        HitInvincibleTime = Mathf.Max(0f, HitInvincibleTime);
        HitKnockbackStrength = Mathf.Max(0f, HitKnockbackStrength);
        HitCrossFade = Mathf.Max(0f, HitCrossFade);
        HitMotionEvery = Mathf.Max(1, HitMotionEvery);
        HitStunTime = Mathf.Max(0.05f, HitStunTime);
        HitMoveCancelStart = Mathf.Clamp01(HitMoveCancelStart);
    }
}
