using System.Collections.Generic;
using UnityEngine;

// 맞은 적만 잠깐 굳힌다 (적의 Animator 속도를 0으로 했다가 되돌린다). 화면 전체를 멈추는 히트스톱과 달리 B와 세상은 계속 움직인다
// 판정 구간의 TargetFreeze가 0보다 크면 칼 판정(PlayerBSwordHitbox)이 맞힐 때마다 부른다
// 이미 굳은 적을 또 맞히면 풀리는 시각만 늦춘다. 되돌리기는 숨은 전용 오브젝트가 맡는다 (B가 꺼져도 적이 굳은 채 남지 않게)
// 적 코드는 건드리지 않는다 (Animator 속도만 잠깐 바꾼다)
public static class PlayerBHitFreeze
{
    private sealed class Runner : MonoBehaviour
    {
        private void Update()
        {
            Tick();
        }
    }

    private struct Frozen
    {
        public float Speed;  // 원래 속도
        public float Until;  // 풀 시각 (게임 시간)
    }

    private static readonly Dictionary<Animator, Frozen> s_frozen = new Dictionary<Animator, Frozen>();
    private static readonly List<Animator> s_done = new List<Animator>();
    private static Runner s_runner;

    // hit = 맞은 콜라이더. 그 위쪽에서 Animator를 찾아 seconds초 동안 멈춘다
    public static void Freeze(Collider hit, float seconds)
    {
        if (hit == null || seconds <= 0f) return;

        Animator animator = hit.GetComponentInParent<Animator>();

        if (animator == null) return;

        EnsureRunner();

        float until = Time.time + seconds;

        if (s_frozen.TryGetValue(animator, out Frozen frozen))
        {
            frozen.Until = Mathf.Max(frozen.Until, until);
            s_frozen[animator] = frozen;
            return;
        }

        s_frozen.Add(animator, new Frozen { Speed = animator.speed, Until = until });
        animator.speed = 0f;
    }

    private static void Tick()
    {
        if (s_frozen.Count == 0) return;

        s_done.Clear();

        foreach (KeyValuePair<Animator, Frozen> pair in s_frozen)
        {
            if (pair.Key == null) s_done.Add(pair.Key);
            else if (Time.time >= pair.Value.Until)
            {
                pair.Key.speed = pair.Value.Speed;
                s_done.Add(pair.Key);
            }
        }

        for (int i = 0; i < s_done.Count; i++)
        {
            s_frozen.Remove(s_done[i]);
        }
    }

    private static void EnsureRunner()
    {
        if (s_runner != null) return;

        GameObject go = new GameObject("PlayerBHitFreeze") { hideFlags = HideFlags.HideAndDontSave };
        Object.DontDestroyOnLoad(go);
        s_runner = go.AddComponent<Runner>();
    }

    // 플레이를 다시 시작할 때 지난 기록을 버린다 (도메인 리로드를 끈 경우)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        s_frozen.Clear();
        s_runner = null;
    }
}
