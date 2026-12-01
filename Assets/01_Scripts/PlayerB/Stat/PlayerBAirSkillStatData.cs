using UnityEngine;

// B 공중 스킬 시전 수치 (공중에서 스킬을 누르면 바로 아래로 내리꽂고 착지한 뒤 스킬 시작). 코드에서는 PlayerBStat.AirSkill로 읽는다
// 파일 위치: Assets/Resources/Stat/PlayerB/PlayerBAirSkillStatData.asset
[CreateAssetMenu(fileName = "PlayerBAirSkillStatData", menuName = "PlayerB/Stat/Air Skill")]
public class PlayerBAirSkillStatData : ScriptableObject
{
    [Label("내리꽂기 시간(초)", "공중에서 스킬을 누르면 이 시간 안에 바로 아래 땅으로 내리꽂고 스킬을 시작한다 (높을수록 빨리 떨어진다)")]
    public float DiveTime = 0.1f;

    [Label("내리꽂기 최소 속도(m/s)", "낮을 때도 이 속도보다 느리게 떨어지지 않는다")]
    public float MinDiveSpeed = 30f;

    [Label("착지 앞 거리(m)", "바로 아래에서 몸 앞쪽으로 이만큼 나아가 내린다")]
    public float ForwardOffset = 0.5f;

    [Label("착지 후 대기(초)", "착지 팡 이펙트가 보일 시간. 이 시간 뒤에 스킬이 시작된다 (임시값)")]
    public float LandPause = 0.15f;

    [Label("내리꽂기 모션 상태", "내리꽂는 동안 재생할 Animator 상태 (급강하 베기와 같은 상태)")]
    public string DiveState = "Plunge_Loop";

    [Label("착지 모션 상태", "착지 후 대기 동안 재생할 Animator 상태")]
    public string LandState = "Plunge_Out";

    [Label("착지 연출", "착지 순간 흔들림·멈칫. 피해는 없다. 비워 두면 없음")]
    public GameFeelProfile LandFeel;

    [Label("착지 이펙트", "착지 지점에 만드는 이펙트 프리팹 (2초 뒤 지운다). 비워 두면 없음")]
    public GameObject LandEffect;

    // 인스펙터에서 잘못된 값을 넣어도 바로잡는다
    private void OnValidate()
    {
        DiveTime = Mathf.Max(0.02f, DiveTime);
        MinDiveSpeed = Mathf.Max(1f, MinDiveSpeed);
        ForwardOffset = Mathf.Max(0f, ForwardOffset);
        LandPause = Mathf.Max(0f, LandPause);
    }
}
