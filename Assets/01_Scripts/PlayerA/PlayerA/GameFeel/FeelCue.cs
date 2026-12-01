using System;
using UnityEngine;

// "행동의 언제 어떤 연출을 낼지" 한 줄. AttackStep 등에 배열로 붙여 쓴다. 발동 방식은 두 가지다.
//   시간: 그 행동의 진행도(0~1, 종료 시점 기준)가 지나면 낸다. PlayerAAction의 HasPassed와 같은 기준이다.
//   애니메이션 이벤트: 클립의 Animation Event OnFeel(문자열)이 같은 이름으로 불리는 순간에 낸다 (PlayerAFeelEvents가 전달한다).
//     정확한 프레임(타격 순간 등)에 맞춰야 할 때 쓴다. 이벤트 큐는 시간으로는 발동하지 않는다.
[Serializable]
public class FeelCue
{
    [Label("탄이 맞을 때 발동", "켜면 시간이나 이벤트가 아니라, 이 단계에서 OnFire로 쏜 탄이 실제로 맞아 터지는 순간에 발동한다 (탄이 날아가는 시간만큼 늦게 나온다). 연출은 맞은 지점에서 나온다. 스킬 단계에서만 쓴다. 켜면 아래 시간/이벤트 설정은 무시한다")]
    public bool UseImpact;

    [Label("애니메이션 이벤트로 발동", "켜면 시간이 아니라 클립의 Animation Event OnFeel(이벤트 이름)이 불리는 순간에 발동한다. 같은 행동(타, 대시 등)의 클립에서만 받는다")]
    public bool UseAnimationEvent;

    [Label("이벤트 이름", "클립의 Animation Event OnFeel에 넘긴 문자열과 같아야 한다 (대소문자 구분). 같은 이름의 큐는 모두 발동한다", ShowIf = nameof(UseAnimationEvent))]
    public string EventName;

    [Label("발동 시점(0~1)", "이 행동(타)의 진행도. 0.3이면 30% 지점에서 발동한다", ShowIf = "!" + nameof(UseAnimationEvent))]
    public float NormalizedTime = 0.3f;

    [Label("연출 프로필")]
    public GameFeelProfile Profile;

    [Label("흔들림을 반동 방향으로", "켜면 프로필의 흔들림 방향 대신 이 연출을 부른 행동이 넘긴 방향으로 흔든다 (스킬은 쏘는 방향의 반대 = 반동 방향). 방향을 넘기지 않는 행동에서는 프로필의 방향을 그대로 쓴다")]
    public bool ShakeAlongAim;

    // 아직 발동하지 않은 큐 중 진행도가 지난 것을 발동한다.
    // firedMask는 호출하는 쪽이 행동이 시작될 때 0으로 되돌리는 값이다 (큐 최대 64개).
    // 프레임을 건너뛰어도 지난 큐는 모두 한 번씩 발동하고, 행동이 끊기면 남은 큐는 자연히 버려진다.
    // source가 본체가 아니면 지난 큐를 소화만 하고 연출은 내지 않는다 (교체돼 빠진 캐릭터).
    // target은 타겟 기준 VFX가 쓸 기준 (스킬이 넘긴다). 비워 두면 타겟 기준 VFX는 만들지 않는다
    // scale은 연출 세기 배율(흔들림, FOV, 눈에 보이는 연출), aimDirection은 "흔들림을 반동 방향으로"를 켠 큐가 쓸 방향이다
    public static void PlayDue(FeelCue[] cues, ref ulong firedMask, float progress, IFeelSource source = null, FeelTarget target = default,
        float scale = 1f, Vector3? aimDirection = null)
    {
        PlayDue(cues, ref firedMask, progress, source, target, null, scale, aimDirection);
    }

    // 위와 같고, 타겟 기준이 필요할 때만 구하는 쪽이다. 큐가 발동하는 프레임에만 targetProvider를 한 번 부른다
    // (카메라 조준점처럼 구하는 데 비용이 드는 기준을 매 프레임 계산하지 않으려는 것이다)
    public static void PlayDue(FeelCue[] cues, ref ulong firedMask, float progress, IFeelSource source, Func<FeelTarget> targetProvider)
    {
        PlayDue(cues, ref firedMask, progress, source, default, targetProvider, 1f, null);
    }

    private static void PlayDue(FeelCue[] cues, ref ulong firedMask, float progress, IFeelSource source, FeelTarget target, Func<FeelTarget> targetProvider,
        float scale, Vector3? aimDirection)
    {
        if (cues == null)
            return;

        int count = Mathf.Min(cues.Length, 64);
        bool resolved = false;

        for (int i = 0; i < count; i++)
        {
            ulong bit = 1UL << i;

            if ((firedMask & bit) != 0 || cues[i] == null || cues[i].UseImpact || cues[i].UseAnimationEvent || progress < cues[i].NormalizedTime)
                continue;

            firedMask |= bit;

            if (!resolved && targetProvider != null)
            {
                target = targetProvider();
                resolved = true;
            }

            GameFeel.Play(source, cues[i].Profile, cues[i].ShakeAlongAim ? aimDirection : null, scale, target: target);
        }
    }

    // 애니메이션 이벤트 OnFeel(eventName)이 불렸을 때 부른다. 이벤트로 발동하는 큐 중 이름이 같은 것을 모두 낸다.
    // 시간으로 발동하는 큐와 달리 한 번만 내게 막지 않는다 (이벤트가 올 때마다 낸다).
    // source가 본체가 아니면 연출은 내지 않는다 (교체돼 빠진 캐릭터). target은 PlayDue와 같다
    public static void PlayEvent(FeelCue[] cues, string eventName, IFeelSource source = null, FeelTarget target = default,
        float scale = 1f, Vector3? aimDirection = null)
    {
        PlayEvent(cues, eventName, source, target, null, scale, aimDirection);
    }

    // 위와 같고, 타겟 기준이 필요할 때만 구하는 쪽이다. 큐가 발동할 때 한 번만 부른다
    public static void PlayEvent(FeelCue[] cues, string eventName, IFeelSource source, Func<FeelTarget> targetProvider)
    {
        PlayEvent(cues, eventName, source, default, targetProvider, 1f, null);
    }

    private static void PlayEvent(FeelCue[] cues, string eventName, IFeelSource source, FeelTarget target, Func<FeelTarget> targetProvider,
        float scale, Vector3? aimDirection)
    {
        if (cues == null || string.IsNullOrEmpty(eventName))
            return;

        bool resolved = false;

        for (int i = 0; i < cues.Length; i++)
        {
            if (cues[i] == null || cues[i].UseImpact || !cues[i].UseAnimationEvent || cues[i].EventName != eventName)
                continue;

            if (!resolved && targetProvider != null)
            {
                target = targetProvider();
                resolved = true;
            }

            GameFeel.Play(source, cues[i].Profile, cues[i].ShakeAlongAim ? aimDirection : null, scale, target: target);
        }
    }

    // 탄이 맞아 터졌을 때 부른다. "탄이 맞을 때 발동"을 켠 큐를 모두 낸다 (맞은 지점 point에서).
    // direction은 탄이 날아온 방향이고 "흔들림을 반동 방향으로"를 켠 큐가 그 방향으로 흔든다.
    // 타겟 기준 VFX는 맞은 지점에 나온다 (타겟 오브젝트는 넘기지 않는다)
    public static void PlayImpact(FeelCue[] cues, IFeelSource source, Vector3 point, Vector3 direction, float scale = 1f)
    {
        if (cues == null)
            return;

        for (int i = 0; i < cues.Length; i++)
        {
            if (cues[i] == null || !cues[i].UseImpact)
                continue;

            GameFeel.Play(source, cues[i].Profile, cues[i].ShakeAlongAim ? direction : (Vector3?)null, scale, point, new FeelTarget(null, point));
        }
    }

    // 이 중에 "탄이 맞을 때 발동" 큐가 하나라도 있는지 (탄을 쏠 때 착탄 콜백을 달지 정하는 데 쓴다)
    public static bool HasImpact(FeelCue[] cues)
    {
        if (cues == null)
            return false;

        for (int i = 0; i < cues.Length; i++)
        {
            if (cues[i] != null && cues[i].UseImpact)
                return true;
        }

        return false;
    }
}
