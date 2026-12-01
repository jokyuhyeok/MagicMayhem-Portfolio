using UnityEngine;

// 스킬 단계 중 특정 시점에 한 번 실행되는 효과 하나 (공중으로 띄우기, 순간이동, 타겟 바라보기 ...).
// 에셋(ScriptableObject)이라 여러 스킬/단계가 같은 에셋을 같이 쓴다. 그래서 상태를 필드에 저장하지 않는다:
// 이번 시전에 필요한 정보는 모두 SkillContext에서 읽는다.
// 새 효과는 이 클래스를 상속하고 CreateAssetMenu를 붙이면 된다.
public abstract class SkillEffect : ScriptableObject
{
    public abstract void Execute(SkillContext context);
}
