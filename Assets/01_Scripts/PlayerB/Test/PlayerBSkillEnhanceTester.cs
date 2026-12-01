using UnityEngine;
using UnityEngine.InputSystem;

// 스킬 강화 시험 도우미 (게임 코드가 아니라 테스트 씬에만 둔다)
// 스킬창 신호가 연결되기 전까지 키로 강화를 바꿔 본다: 누를 때마다 없음 → 왼쪽 → 오른쪽 → 없음
//   F6 = E (왼쪽: 쿨타임 감소 / 오른쪽: 폭발 불 100)
//   F7 = Q (왼쪽: 충전 시간 감소 / 오른쪽: 피해 증가)
// 화면 오른쪽 위에 지금 강화 상태를 보여 준다
public class PlayerBSkillEnhanceTester : MonoBehaviour
{
    [SerializeField] private Key _firstSkillKey = Key.F6;
    [SerializeField] private Key _secondSkillKey = Key.F7;
    [Tooltip("화면 오른쪽 위 강화 상태 상자를 보여 줄지 (시연 녹화 때는 끈다. 키는 그대로 동작)")]
    [SerializeField] private bool _showPanel = true;

    private PlayerBSkill _first;  // E
    private PlayerBSkill _second; // Q
    private GUIStyle _style;

    // 꺼진 캐릭터의 스킬도 찾아야 해서 꺼진 오브젝트까지 찾는다
    private void Awake()
    {
        PlayerBSkill[] skills = FindObjectsByType<PlayerBSkill>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < skills.Length; i++)
        {
            if (skills[i].Slot == PlayerBSkill.SkillSlot.First) _first = skills[i];
            if (skills[i].Slot == PlayerBSkill.SkillSlot.Second) _second = skills[i];
        }
    }

    private void Update()
    {
        if (Keyboard.current == null) return;

        if (Keyboard.current[_firstSkillKey].wasPressedThisFrame) Cycle(_first);
        if (Keyboard.current[_secondSkillKey].wasPressedThisFrame) Cycle(_second);
    }

    private void Cycle(PlayerBSkill skill)
    {
        if (skill == null) return;

        PlayerBSkillEnhanceSide next = PlayerBSkillEnhanceSide.None;

        if (skill.Enhance == PlayerBSkillEnhanceSide.None) next = PlayerBSkillEnhanceSide.Left;
        else if (skill.Enhance == PlayerBSkillEnhanceSide.Left) next = PlayerBSkillEnhanceSide.Right;

        skill.SetEnhance(next);
        Debug.Log($"[테스트] {skill.Slot} 스킬 강화: {next}", this);
    }

    private void OnGUI()
    {
        if (!_showPanel) return;

        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.box);
            _style.fontSize = 16;
            _style.alignment = TextAnchor.UpperLeft;
        }

        string text = "강화 시험 (F6 = E, F7 = Q)\n";
        if (_first != null) text += "E: " + _first.Enhance + "\n";
        if (_second != null) text += "Q: " + _second.Enhance + "  충전 " + _second.Charges;

        GUI.Box(new Rect(Screen.width - 290f, 10f, 280f, 70f), text, _style);
    }
}
