using System;
using UnityEditor;
using UnityEngine;

// 통합 스탯(PlayerAStatData) 에셋의 값을 영역별 스탯 에셋 6개로 옮긴다. 메뉴: Tools > PlayerA > Migrate Stat Data
// 새 에셋은 Assets/Resources/Stat/PlayerA 에 만든다. 이미 있는 에셋은 덮어쓰지 않고 건너뛴다 (직접 고친 값을 지키기 위해).
// 옮긴 뒤 PlayerAStatData.cs와 기존 에셋은 지워도 된다.
public static class PlayerAStatMigration
{
    private const string Folder = "Assets/Resources/Stat/PlayerA";

    [MenuItem("Tools/PlayerA/Migrate Stat Data")]
    private static void Migrate()
    {
        string[] guids = AssetDatabase.FindAssets("t:PlayerAStatData");

        if (guids.Length == 0)
        {
            Debug.LogWarning("옮길 PlayerAStatData 에셋을 찾지 못했습니다. 영역별 에셋은 Create > PlayerA > Stat 으로 직접 만드세요.");
            return;
        }

        string oldPath = AssetDatabase.GUIDToAssetPath(guids[0]);
        PlayerAStatData old = AssetDatabase.LoadAssetAtPath<PlayerAStatData>(oldPath);

        if (old == null)
            return;

        Create<PlayerALocomotionStatData>(d =>
        {
            d.MoveSpeed = old.MoveSpeed;
            d.RotationSpeed = old.RotationSpeed;
            d.JumpSpeed = old.JumpSpeed;
            d.MaxAirJumps = old.MaxAirJumps;
            d.AirJumpSpeed = old.AirJumpSpeed;
            d.Gravity = old.Gravity;
            d.GroundedGraceTime = old.GroundedGraceTime;
            d.MinPitch = old.MinPitch;
            d.MaxPitch = old.MaxPitch;
        });

        Create<PlayerADodgeStatData>(d =>
        {
            d.ForwardAngle = old.DodgeForwardAngle;
            d.MaxAirDodges = old.MaxAirDodges;
            d.Peace = old.PeaceDodge;
            d.Combat = old.CombatDodge;
        });

        Create<PlayerACombatStatData>(d =>
        {
            d.ComboResetTime = old.ComboResetTime;
            d.CombatExitDelay = old.CombatExitDelay;
            d.AttackImpulseDrag = old.AttackImpulseDrag;
            d.ComboKeepAfterInterrupt = old.ComboKeepAfterInterrupt;
            d.AttackDamage = old.AttackDamage;
            d.FireRange = old.FireRange;
            d.FireSpreadAtTarget = old.FireSpreadAtTarget;
            d.DamageRadius = old.DamageRadius;
            d.FireSpreadAngle = old.FireSpreadAngle;
            d.ProjectileSpeed = old.ProjectileSpeed;
            d.ProjectileRadius = old.ProjectileRadius;
            d.ProjectileHomingTurnRate = old.ProjectileHomingTurnRate;
            d.FireHitMask = old.FireHitMask;
            d.DamageMask = old.DamageMask;
        });

        Create<PlayerATargetingStatData>(d =>
        {
            d.AcquireRange = old.TargetAcquireRange;
            d.ReleaseRange = old.TargetReleaseRange;
            d.ViewMargin = old.TargetViewMargin;
            d.BreakAngle = old.TargetBreakAngle;
            d.SwitchRadius = old.TargetSwitchRadius;
        });

        Create<PlayerACameraStatData>(d =>
        {
            d.FollowHorizontalTime = old.CameraFollowHorizontalTime;
            d.FollowVerticalTime = old.CameraFollowVerticalTime;
            d.MaxLag = old.CameraMaxLag;
        });

        Create<PlayerAHealthStatData>(d =>
        {
            d.MaxHealth = old.MaxHealth;
            d.Hit = old.Hit;
        });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("스탯 이전이 끝났습니다. 영역별 에셋 값을 확인한 뒤 PlayerAStatData.cs와 기존 에셋은 지워도 됩니다.");
    }

    private static void Create<T>(Action<T> fill) where T : ScriptableObject
    {
        string path = $"{Folder}/{typeof(T).Name}.asset";

        if (AssetDatabase.LoadAssetAtPath<T>(path) != null)
        {
            Debug.LogWarning($"{path} 가 이미 있어 건너뜁니다.");
            return;
        }

        T asset = ScriptableObject.CreateInstance<T>();
        fill(asset);
        AssetDatabase.CreateAsset(asset, path);
        Debug.Log($"{path} 를 만들었습니다.");
    }
}
