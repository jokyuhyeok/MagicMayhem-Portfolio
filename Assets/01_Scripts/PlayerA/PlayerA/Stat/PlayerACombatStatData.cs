using System;
using UnityEngine;

// PlayerA의 전투 수치: 콤보/전투 상태, 총격. 코드에서는 PlayerAStat.Combat으로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerACombatStatData.asset 에서 고친다.
[CreateAssetMenu(fileName = "PlayerACombatStatData", menuName = "PlayerA/Stat/Combat")]
public class PlayerACombatStatData : ScriptableObject
{
    // ───────── 전투 ─────────
    [Header("전투")]
    [Label("콤보 유지 시간(초)", "한 타가 끝난 뒤 이 시간 안에 누르면 콤보가 이어지고, 넘기면 처음으로 돌아간다")]
    public float ComboResetTime = 0.4f;

    [Label("전투 종료 대기(초)", "마지막 전투 행동 후 이 시간이 지나면 평화 상태로 돌아간다")]
    public float CombatExitDelay = 5f;

    [Label("공격 추가 이동 감속(1/초)", "공격 시작 때 밀려나는 힘이 줄어드는 정도. 클수록 빨리 멈춘다. 이동 거리는 대략 (추가 이동 힘 / 이 값)")]
    public float AttackImpulseDrag = 10f;

    [Label("끊긴 콤보 유지 시간(초)", "대시 등으로 콤보가 끊긴 뒤 이 시간 안에 다시 공격하면 끊긴 다음 타부터 이어진다. 시간은 끊긴 순간부터 센다")]
    public float ComboKeepAfterInterrupt = 3f;

    // ───────── 총격 ─────────
    [Header("총격")]
    [Label("공격력", "총알 한 발이 범위 안의 대상에게 주는 피해")]
    public float AttackDamage = 10f;

    [Label("사거리(m)", "투사체가 날아가는 최대 거리. 이 거리까지 아무것도 맞히지 못하면 피해 없이 사라진다. 조준점 계산에도 쓴다")]
    public float FireRange = 50f;

    [Label("타겟 주변 탄착 반경(m)", "락온 중일 때 타겟 조준점에서 이 반경 안의 무작위 위치를 쏜다. 0이면 정확히 조준점")]
    public float FireSpreadAtTarget = 0.5f;

    [Label("피해 범위 반경(m)", "착탄 지점에서 이 반경 안의 대상이 모두 피해를 받는다 (구 범위 공격)")]
    public float DamageRadius = 1f;

    [Label("탄 퍼짐 각도(도)", "발사 방향이 조준 방향에서 무작위로 벗어나는 최대 각도 (원뿔 안에서 고르게). 0이면 정확히 조준 방향")]
    public float FireSpreadAngle = 2f;

    [Label("투사체 속도(m/s)", "투사체가 날아가는 속도")]
    public float ProjectileSpeed = 40f;

    [Label("투사체 반경(m)", "충돌 판정에 쓰는 구의 반지름. 클수록 잘 맞고 좁은 틈을 못 지나간다")]
    public float ProjectileRadius = 0.1f;

    [Label("락온 유도 회전 속도(도/초)", "락온 중일 때 투사체가 타겟 쪽으로 꺾이는 최대 속도. 0이면 유도 없이 직선. 작을수록 약한 유도")]
    public float ProjectileHomingTurnRate = 60f;

    [Label("총알 충돌 레이어", "투사체가 막히는 레이어 (벽, 지면, 적 등). 플레이어 자신은 자동으로 제외된다")]
    public LayerMask FireHitMask = ~0;

    [Label("피해 대상 레이어", "범위 피해를 줄 수 있는 레이어 (적)")]
    public LayerMask DamageMask = ~0;

    private void OnValidate()
    {
        ComboResetTime = Mathf.Max(0f, ComboResetTime);
        CombatExitDelay = Mathf.Max(0f, CombatExitDelay);
        AttackImpulseDrag = Mathf.Max(0.1f, AttackImpulseDrag);
        ComboKeepAfterInterrupt = Mathf.Max(0f, ComboKeepAfterInterrupt);
        AttackDamage = Mathf.Max(0f, AttackDamage);
        FireRange = Mathf.Max(0.1f, FireRange);
        FireSpreadAtTarget = Mathf.Max(0f, FireSpreadAtTarget);
        DamageRadius = Mathf.Max(0f, DamageRadius);
        FireSpreadAngle = Mathf.Clamp(FireSpreadAngle, 0f, 45f);
        ProjectileSpeed = Mathf.Max(0.1f, ProjectileSpeed);
        ProjectileRadius = Mathf.Max(0.01f, ProjectileRadius);
        ProjectileHomingTurnRate = Mathf.Max(0f, ProjectileHomingTurnRate);
    }
}
