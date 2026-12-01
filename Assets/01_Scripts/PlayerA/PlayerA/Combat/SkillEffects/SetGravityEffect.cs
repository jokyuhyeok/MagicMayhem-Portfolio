using UnityEngine;

// 단계 도중에 중력을 켜거나 끈다. 단계의 "중력 적용" 설정을 그 단계가 끝날 때까지 덮어쓴다.
//   끄기: 그 순간부터 공중에 멈춘다 (부유).
//   켜기: 공중 정지를 풀어 다시 떨어지게 한다. 정지해 있던 단계에서 위로 튕기는 효과(Launch Self의 Y)를 쓰려면
//         같은 시점에 이 효과를 그 효과보다 위에 둔다 (정지 중에는 수직 속도가 무시되기 때문이다).
// 다음 단계가 시작되면 그 단계의 "중력 적용" 설정으로 돌아간다.
[CreateAssetMenu(fileName = "SetGravity", menuName = "PlayerA/Skill Effect/Set Gravity")]
public class SetGravityEffect : SkillEffect
{
    [Label("중력 적용", "켜면 이 시점부터 중력을 받는다. 끄면 이 시점부터 공중에 멈춘다")]
    [SerializeField] private bool _applyGravity = true;

    public override void Execute(SkillContext context)
    {
        context.SetGravity(_applyGravity);
    }
}
