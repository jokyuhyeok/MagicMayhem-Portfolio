using System.Collections.Generic;
using UnityEngine;

// 플레이어가 든 총(모델)의 표시 상태를 한곳에서 맡는다. 스킬 효과(HideWeaponEffect)는 어느 손 총을 보이게/숨기게 할지만 말하고,
// 어떤 렌더러와 메시 이펙트를 켜고 끄는지, 숨긴 것을 되돌리는 일은 여기서 한다.
// 총은 PlayerAFire의 총구(GetFirePoint)의 부모 오브젝트로 찾는다 (0 = 왼쪽, 1 = 오른쪽). 총구 위치와 발사 판정은 건드리지 않는다.
// 씬에 따로 붙이지 않아도 되도록 For로 가져오면 없을 때 PlayerAFire 오브젝트에 붙인다.
public class PlayerAWeaponVisibility : MonoBehaviour
{
    public enum Hand
    {
        Left,
        Right
    }

    private PlayerAFire _fire;
    private readonly HashSet<Hand> _hidden = new HashSet<Hand>();

    // fire가 붙은 오브젝트의 컴포넌트를 가져온다. 없으면 붙인다. fire가 없으면 null
    public static PlayerAWeaponVisibility For(PlayerAFire fire)
    {
        if (fire == null)
            return null;

        PlayerAWeaponVisibility weapons = fire.GetComponent<PlayerAWeaponVisibility>();

        if (weapons == null)
            weapons = fire.gameObject.AddComponent<PlayerAWeaponVisibility>();

        weapons._fire = fire;
        return weapons;
    }

    public bool IsHidden(Hand hand) => _hidden.Contains(hand);

    public void SetVisible(Hand hand, bool visible)
    {
        Transform gun = GetGun(hand);

        if (gun == null)
            return;

        if (visible)
            _hidden.Remove(hand);
        else
            _hidden.Add(hand);

        Apply(gun, visible);
    }

    // 숨긴 총을 모두 다시 보이게 한다 (스킬이 끝나거나 끊길 때)
    public void ShowAll()
    {
        foreach (Hand hand in new List<Hand>(_hidden))
            SetVisible(hand, true);
    }

    private Transform GetGun(Hand hand)
    {
        if (_fire == null)
            return null;

        Transform muzzle = _fire.GetFirePoint(hand == Hand.Left ? 0 : 1);

        return muzzle != null ? muzzle.parent : null;
    }

    // 총 모델의 메시 렌더러만 켜고 끈다 (이펙트 파티클은 건드리지 않는다)
    private static void Apply(Transform gun, bool visible)
    {
        foreach (Renderer renderer in gun.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                renderer.enabled = visible;
        }

        // 총에 붙인 메시 이펙트(MeshEffectAsset)도 같이 숨기고, 다시 보일 때 처음부터 켠다
        foreach (PSMeshRendererUpdater effect in gun.GetComponentsInChildren<PSMeshRendererUpdater>(true))
            effect.gameObject.SetActive(visible);
    }
}
