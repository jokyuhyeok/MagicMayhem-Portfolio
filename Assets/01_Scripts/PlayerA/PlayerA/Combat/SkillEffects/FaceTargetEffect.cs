using UnityEngine;

// 몸을 지금 기준점(타겟, 없으면 가상 지점) 쪽으로 돌린다. 이후 단계도 이 방향을 이어 쓴다.
// 몸 회전이 꺼진 단계에서는 몸은 돌지 않고 방향 값만 바뀐다.
[CreateAssetMenu(fileName = "FaceTarget", menuName = "PlayerA/Skill Effect/Face Target")]
public class FaceTargetEffect : SkillEffect
{
    public override void Execute(SkillContext context)
    {
        context.SetFacing(context.AnchorPosition - context.Caster.position);
    }
}
