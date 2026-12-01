using UnityEngine;

// 스킬 도중 한쪽 총(모델)을 안 보이게 하거나 다시 보이게 한다. 애니메이션은 두 팔을 쓰는데 컷신 연출이 한 손만 쓸 때, 그 구간에만 한 쪽 총을 숨기는 데 쓴다.
// 실제로 렌더러를 켜고 끄는 일은 PlayerAWeaponVisibility가 한다 (총구 위치와 발사 판정은 그대로 남는다). 스킬이 끝나거나 끊기면 숨겼던 총은 반드시 다시 보인다.
[CreateAssetMenu(fileName = "HideWeapon", menuName = "PlayerA/Skill Effect/Hide Weapon")]
public class HideWeaponEffect : SkillEffect
{
    [Label("대상 손", "숨기거나 다시 보이게 할 총이 들린 손")]
    [SerializeField] private PlayerAWeaponVisibility.Hand _hand = PlayerAWeaponVisibility.Hand.Right;

    [Label("숨기기", "켜면 총을 숨기고, 끄면 다시 보이게 한다 (숨긴 구간이 끝나는 단계에 끈 효과를 넣는다)")]
    [SerializeField] private bool _hide = true;

    public override void Execute(SkillContext context)
    {
        PlayerAWeaponVisibility weapons = context != null ? PlayerAWeaponVisibility.For(context.Fire) : null;

        if (weapons == null)
            return;

        weapons.SetVisible(_hand, !_hide);

        // 숨겼다면 스킬이 어떻게 끝나도 다시 보이게 한다
        if (_hide)
            context.OnEnd(this, interrupted => weapons.ShowAll());
    }
}
