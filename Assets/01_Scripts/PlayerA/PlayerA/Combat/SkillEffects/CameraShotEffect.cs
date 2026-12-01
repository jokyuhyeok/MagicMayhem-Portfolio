using UnityEngine;

// 이 시점부터 카메라가 찍는 방식(샷)을 바꾼다. 단계 안의 어느 시점에든 넣을 수 있다 (예: 단계 절반에서 컷 전환).
// 새 샷은 다음 CameraShot 효과가 올 때까지 스킬이 끝날 때까지 유지된다.
// 스킬 카메라는 첫 CameraShot 효과가 발동하는 순간 켜지고, CameraShot 효과가 하나도 없는 스킬은 평소 카메라를 쓴다.
[CreateAssetMenu(fileName = "CameraShot", menuName = "PlayerA/Skill Effect/Camera Shot")]
public class CameraShotEffect : SkillEffect
{
    [Tooltip("이 시점부터 적용할 샷. 방식(Face, Orbit, Shoulder)별 값의 뜻은 각 항목의 설명을 확인한다")]
    [SerializeField] private SkillShot _shot = new SkillShot();

    public override void Execute(SkillContext context)
    {
        context.RequestShot(_shot);
    }
}
