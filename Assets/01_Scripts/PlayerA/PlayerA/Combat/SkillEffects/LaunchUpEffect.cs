using UnityEngine;

// 위로 솟구친다: 수직 속도를 이 값으로 덮어쓴다. 이후에는 중력이 평소처럼 끌어내린다.
// 이 효과가 있는 단계는 "중력 적용"이 켜져 있어야 한다 (꺼져 있으면 수직이 묶여서 뜨지 않는다).
// 공중에 멈춰 있게 하려면 다음 단계에서 "중력 적용"을 끈다.
[CreateAssetMenu(fileName = "LaunchUp", menuName = "PlayerA/Skill Effect/Launch Up")]
public class LaunchUpEffect : SkillEffect
{
    [Label("솟구치는 속도(m/s)", "클수록 높이 뜬다. 대략 높이 = 속도² / (2 x 중력)")]
    [SerializeField] private float _speed = 6f;

    private void OnValidate()
    {
        _speed = Mathf.Max(0f, _speed);
    }

    public override void Execute(SkillContext context)
    {
        context.Motor.SetVerticalVelocity(_speed);
    }
}
