using UnityEngine;

// 플레이어(PlayerA)가 쓰는 시간. 평소에는 Time.deltaTime과 같다.
// 스킬이 월드를 느리게 만드는 동안만 "슬로우 예외"가 되어 실제 시간(unscaled)으로 흐른다.
// 이동, 중력, 행동 진행, 카메라 추적처럼 플레이어와 같이 움직여야 하는 것은 Time.deltaTime 대신 이것을 쓴다.
//
// 슬로우가 풀려도 월드 배율이 1로 돌아올 때까지는 예외를 유지한다 (복귀 구간에서 플레이어만 느려지는 것을 막는다)
public static class PlayerTime
{
    public static bool RewardPaused { get; internal set; }

    // 슬로우 예외 중인 플레이어의 시간 배율. 1이 평소. 한 발마다 순간적으로 느려지는 연출처럼 플레이어도 잠깐 느리게 할 때 낮춘다
    public static float Scale { get; set; } = 1f;
    private static bool s_exempt;
    private static bool s_releasing;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 처음 상태로 시작한다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        RewardPaused = false;
        s_exempt = false;
        s_releasing = false;
        Scale = 1f;
    }

    // 지금 플레이어가 월드 배율을 무시하고 있는지
    public static bool IsExempt
    {
        get
        {
            if (s_exempt && s_releasing && Time.timeScale >= 0.999f)
            {
                s_exempt = false;
                s_releasing = false;
            }

            return !RewardPaused && !GamePause.IsPaused && s_exempt;
        }
    }

    public static float DeltaTime => IsExempt ? Time.unscaledDeltaTime * Scale : Time.deltaTime;

    // 월드 슬로우가 시작될 때 부른다
    public static void BeginExempt()
    {
        s_exempt = true;
        s_releasing = false;
    }

    // 월드 슬로우를 풀 때 부른다. 월드 배율이 1로 돌아온 뒤에 예외가 풀린다
    public static void EndExempt()
    {
        if (s_exempt)
            s_releasing = true;

        Scale = 1f;
    }
}
