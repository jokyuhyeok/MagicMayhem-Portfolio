using System;
using UnityEngine;

// "단계의 언제 어떤 효과를 낼지" 한 줄. SkillStep에 배열로 붙여 쓴다. 발동 방식은 FeelCue와 같이 두 가지다.
//   시간: 그 단계의 진행도(0~1)가 지나면 낸다.
//   애니메이션 이벤트: 클립의 Animation Event OnFeel(문자열)이 같은 이름으로 불리는 순간에 낸다 (PlayerAFeelEvents가 전달한다).
//     쏘는 프레임처럼 정확한 순간에 맞춰야 하는 효과(탄 발사, 반동)에 쓴다. 이벤트 큐는 시간으로는 발동하지 않는다.
[Serializable]
public class SkillEffectCue
{
    [Label("애니메이션 이벤트로 발동", "켜면 시간이 아니라 클립의 Animation Event OnFeel(이벤트 이름)이 불리는 순간에 발동한다")]
    public bool UseAnimationEvent;

    [Label("이벤트 이름", "클립의 Animation Event OnFeel에 넘긴 문자열과 같아야 한다 (대소문자 구분). 같은 이름의 효과는 위에서부터 순서대로 모두 발동한다", ShowIf = nameof(UseAnimationEvent))]
    public string EventName;

    [Label("발동 시점(0~1)", "이 단계의 진행도. 0이면 단계가 시작되는 순간, 0.5면 절반 지점에서 발동한다", ShowIf = "!" + nameof(UseAnimationEvent))]
    public float NormalizedTime = 0f;

    [Label("효과", "실행할 효과 에셋 (Create > PlayerA > Skill Effect 아래)")]
    public SkillEffect Effect;

    // 아직 발동하지 않은 큐 중 진행도가 지난 것을 발동한다 (FeelCue.PlayDue와 같은 방식). 이벤트로 발동하는 큐는 건너뛴다.
    // firedMask는 호출하는 쪽이 단계가 시작될 때 0으로 되돌린다 (큐 최대 64개)
    public static void PlayDue(SkillEffectCue[] cues, ref ulong firedMask, float progress, SkillContext context)
    {
        if (cues == null || context == null)
            return;

        int count = Mathf.Min(cues.Length, 64);

        for (int i = 0; i < count; i++)
        {
            ulong bit = 1UL << i;

            if ((firedMask & bit) != 0 || cues[i] == null || cues[i].UseAnimationEvent || progress < cues[i].NormalizedTime)
                continue;

            firedMask |= bit;

            if (cues[i].Effect != null)
                cues[i].Effect.Execute(context);
        }
    }

    // 애니메이션 이벤트 OnFeel(eventName)이 불렸을 때 부른다. 이벤트로 발동하는 큐 중 이름이 같은 것을 위에서부터 모두 낸다.
    // 시간으로 발동하는 큐와 달리 한 번만 내게 막지 않는다 (이벤트가 올 때마다 낸다)
    public static void PlayEvent(SkillEffectCue[] cues, string eventName, SkillContext context)
    {
        if (cues == null || context == null || string.IsNullOrEmpty(eventName))
            return;

        for (int i = 0; i < cues.Length; i++)
        {
            if (cues[i] == null || !cues[i].UseAnimationEvent || cues[i].EventName != eventName)
                continue;

            if (cues[i].Effect != null)
                cues[i].Effect.Execute(context);
        }
    }
}
