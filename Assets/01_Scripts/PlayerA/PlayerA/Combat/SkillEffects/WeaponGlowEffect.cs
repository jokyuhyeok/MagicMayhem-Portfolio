using UnityEngine;

// 스킬 도중 한쪽 총의 메시 이펙트(WeaponFireGlow)를 잠깐 켠다. 레이저처럼 PlayerAFire를 거치지 않는 연출에서 총이 빛나게 할 때 쓴다.
[CreateAssetMenu(fileName = "WeaponGlow", menuName = "PlayerA/Skill Effect/Weapon Glow")]
public class WeaponGlowEffect : SkillEffect
{
    private enum Hand
    {
        Left,
        Right
    }

    [Label("대상 손", "빛나게 할 총이 들린 손")]
    [SerializeField] private Hand _hand = Hand.Left;

    [Label("켜 두는 시간(초)", "이 시간 동안 총 이펙트를 켜 둔다")]
    [SerializeField, Min(0f)] private float _seconds = 2.5f;

    public override void Execute(SkillContext context)
    {
        if (context == null || context.Fire == null)
            return;

        Transform muzzle = context.Fire.GetFirePoint(_hand == Hand.Left ? 0 : 1);

        if (muzzle == null || muzzle.parent == null)
            return;

        WeaponFireGlow glow = muzzle.parent.GetComponentInChildren<WeaponFireGlow>(true);

        if (glow != null)
            glow.Pulse(_seconds);
    }
}
