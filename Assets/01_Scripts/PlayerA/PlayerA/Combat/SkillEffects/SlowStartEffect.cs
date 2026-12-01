using UnityEngine;

// 월드를 느리게 만든다 (플레이어만 정상 속도). SlowEnd 효과가 풀 때까지 유지된다.
// 스킬이 끝나거나 끊기면 풀리지 않았더라도 자동으로 풀린다.
[CreateAssetMenu(fileName = "SlowStart", menuName = "PlayerA/Skill Effect/Slow Start")]
public class SlowStartEffect : SkillEffect
{
    [Label("배율", "월드 속도. 0.1이면 10분의 1 속도. 플레이어는 영향을 받지 않는다")]
    [SerializeField, Range(0.01f, 0.99f)] private float _scale = 0.1f;

    [Label("우선순위", "다른 시간 연출(히트스톱 등)과 겹칠 때 높은 쪽이 이긴다")]
    [SerializeField] private int _priority = 10;

    [Label("슬로우 연출 프로필", "슬로우가 유지되는 동안 켜져 있는 눈에 보이는 연출(후처리, 셰이더, VFX, 머티리얼). 이 프로필의 Visual 설정만 쓰고 시간/흔들림 설정은 쓰지 않는다. 슬로우가 풀리면 돌아오는 시간 동안 사라진다. 비워 두면 연출 없음")]
    [SerializeField] private GameFeelProfile _visualProfile;

    public override void Execute(SkillContext context)
    {
        context.BeginSlow(_scale, _priority, _visualProfile);
    }
}
