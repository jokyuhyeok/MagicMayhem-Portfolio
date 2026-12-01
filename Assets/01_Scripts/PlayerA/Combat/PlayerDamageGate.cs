using UnityEngine;

// 플레이어(대리·부장)가 받는 피해를 잠시 막는다. 튜토리얼처럼 적의 공격 모션·투사체는 그대로 두고 체력만 깎이지 않게 할 때 쓴다.
// 패링·회피 판정은 피격 판정(Hurtbox)이 체력보다 먼저 처리하므로, 막아 둔 동안에도 패링·극한 회피는 그대로 된다
public static class PlayerDamageGate
{
    public static bool Blocked { get; set; }

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 처음 상태로 시작한다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Blocked = false;
    }
}
