using UnityEngine;

// 스킬 도중 몸 전체의 메시 이펙트(BodyMeshGlow)를 켠다. 켜질 때와 꺼질 때는 PSMeshRendererUpdater의 Fade Time으로 서서히 바뀐다.
// 켜는 시각은 효과 큐의 시간(또는 애니메이션 이벤트)으로 정한다. 쏘기 직전부터 켜 두려면 그만큼 앞선 시간에 넣는다.
// "끝내는 효과"로 쓰면 켜 두는 시간을 지금부터 N초로 바꿔서 이미 켜진 몸 이펙트를 곧 끈다. 샷 이벤트에 걸어 쏜 직후에 끄는 데 쓴다.
[CreateAssetMenu(fileName = "BodyGlow", menuName = "PlayerA/Skill Effect/Body Glow")]
public class BodyGlowEffect : SkillEffect
{
    [Label("켜 두는 시간(초)", "이 시간 동안 몸 이펙트를 켜 둔다. 이 시간이 지나면 서서히 꺼진다. 켜지는 데도 같은 Fade Time이 걸리니 그만큼 여유를 둔다")]
    [SerializeField, Min(0f)] private float _seconds = 1.2f;

    [Label("끝내는 효과", "켜면 몸 이펙트를 새로 켜지 않고, 이미 켜져 있는 것을 지금부터 위의 시간 뒤에 끈다. 샷 이벤트에 걸어 쏜 직후에 서서히 끄는 데 쓴다")]
    [SerializeField] private bool _endsGlow;

    public override void Execute(SkillContext context)
    {
        if (context == null || context.Caster == null)
            return;

        // 몸과 머리 메시 이펙트가 따로 있으므로 있는 것을 모두 켠다
        BodyMeshGlow[] glows = context.Caster.root.GetComponentsInChildren<BodyMeshGlow>(true);

        for (int i = 0; i < glows.Length; i++)
        {
            if (_endsGlow)
                glows[i].EndAfter(_seconds);
            else
                glows[i].Pulse(_seconds);
        }
    }
}
