using UnityEngine;

// [이전 전용] 영역별 스탯 에셋으로 나누기 전의 통합 스탯이다. 코드에서는 더 이상 읽지 않는다.
// 기존 에셋(Resources/Stat/PlayerA/PlayerAStatData.asset)의 값을 읽어 새 에셋으로 옮기는 데만 쓴다:
//   메뉴 Tools > PlayerA > Migrate Stat Data 를 실행한 뒤, 이 파일과 에셋을 지워도 된다.
// 영역별 에셋: PlayerALocomotionStatData, PlayerADodgeStatData, PlayerACombatStatData,
//              PlayerATargetingStatData, PlayerACameraStatData, PlayerAHealthStatData
public class PlayerAStatData : ScriptableObject
{
    public float MoveSpeed = 5f;
    public float RotationSpeed = 720f;
    public float JumpSpeed = 10f;
    public int MaxAirJumps = 1;
    public float AirJumpSpeed = 10f;
    public float Gravity = -20f;
    public float GroundedGraceTime = 0.1f;
    public float MinPitch = -35f;
    public float MaxPitch = 70f;

    public float DodgeForwardAngle = 45f;
    public int MaxAirDodges = 1;
    public PlayerADodgeStatData.PeaceDodgeProfile PeaceDodge = new PlayerADodgeStatData.PeaceDodgeProfile();
    public PlayerADodgeStatData.DodgeProfile CombatDodge = new PlayerADodgeStatData.DodgeProfile();

    public float ComboResetTime = 0.4f;
    public float CombatExitDelay = 5f;
    public float AttackImpulseDrag = 10f;
    public float ComboKeepAfterInterrupt = 3f;

    public float TargetAcquireRange = 15f;
    public float TargetReleaseRange = 20f;
    public float TargetViewMargin = 0.05f;
    public float TargetBreakAngle = 45f;
    public float TargetSwitchRadius = 0.15f;

    public float CameraFollowHorizontalTime = 0.12f;
    public float CameraFollowVerticalTime = 0.25f;
    public float CameraMaxLag = 1.5f;

    public float MaxHealth = 100f;
    public PlayerAHealthStatData.HitProfile Hit = new PlayerAHealthStatData.HitProfile();

    public float AttackDamage = 10f;
    public float FireRange = 50f;
    public float FireSpreadAtTarget = 0.5f;
    public float DamageRadius = 1f;
    public float FireSpreadAngle = 2f;
    public float ProjectileSpeed = 40f;
    public float ProjectileRadius = 0.1f;
    public float ProjectileHomingTurnRate = 60f;
    public LayerMask FireHitMask = ~0;
    public LayerMask DamageMask = ~0;
}
