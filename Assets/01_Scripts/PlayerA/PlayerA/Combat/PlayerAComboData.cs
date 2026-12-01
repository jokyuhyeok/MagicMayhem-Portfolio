using UnityEngine;

// 콤보 한 세트(기본 / 이동 / 공중)의 스텝 목록. PlayerAAttack이 이 에셋을 끼워 쓴다.
// 다른 캐릭터나 다른 콤보로 통째로 바꾸거나 재사용할 수 있다.
[CreateAssetMenu(fileName = "ComboData", menuName = "PlayerA/Combo Data")]
public class PlayerAComboData : ScriptableObject
{
    [SerializeField]
    private AttackStep[] _steps =
    {
        new AttackStep { StateName = "Attack1" }
    };

    public AttackStep[] Steps => _steps;
}
