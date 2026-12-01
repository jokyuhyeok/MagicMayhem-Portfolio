using UnityEngine;

// 일반 공격 콤보 한 세트 (1타~3타)
// PlayerBAttack이 이 에셋을 끼워 쓴다. 만들기: Create > PlayerB > Combo Data
[CreateAssetMenu(fileName = "Combo_PlayerB_Normal", menuName = "PlayerB/Combo Data")]
public class PlayerBComboData : ScriptableObject
{
    [Tooltip("1타부터 순서대로")]
    [SerializeField] private PlayerBAttackStep[] _steps;

    [Tooltip("한 타가 끝난 뒤 이 시간(초) 안에 공격하지 않으면 1타로 돌아간다 (임시값)")]
    [SerializeField, Min(0f)] private float _comboResetTime = 0.5f;

    [Tooltip("공격 입력 때 이 거리(m, 수평) 안의 가장 가까운 적 쪽으로 몸을 돌린다. 없으면 앞으로 허공 공격 (임시값)")]
    [SerializeField, Min(0f)] private float _autoAimRange = 4f;

    public PlayerBAttackStep[] Steps => _steps;
    public float ComboResetTime => _comboResetTime;
    public float AutoAimRange => _autoAimRange;

    // 타가 1개 이상이고, 모든 타가 재생 가능한가
    public bool IsValid()
    {
        if (_steps == null || _steps.Length == 0) return false;

        for (int i = 0; i < _steps.Length; i++)
        {
            if (!_steps[i].IsValid()) return false;
        }

        return true;
    }
}
