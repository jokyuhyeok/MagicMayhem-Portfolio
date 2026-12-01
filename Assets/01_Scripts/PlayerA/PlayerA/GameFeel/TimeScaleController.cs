using System.Collections.Generic;
using UnityEngine;

// Time.timeScale을 직접 여러 곳에서 건드리면 히트스톱 중에 슬로모가 끝나면서 배율이 1로 돌아가는 식의 충돌이 난다.
// 그래서 요청(배율, 지속 시간, 우선순위)을 목록에 쌓고, 매 프레임 한 곳에서 최종 배율을 계산해 적용한다.
//   - 지속 시간은 실제 시간(unscaledDeltaTime)으로 센다 (히트스톱 중에도 정상적으로 끝나도록)
//   - 우선순위가 높은 요청이 이기고, 같으면 더 느린 쪽이 이긴다
//   - 복귀 시간(blendOut) 동안은 배율이 1로 부드럽게 돌아온다
// 이 클래스만 Time.timeScale을 쓴다. 일시정지는 따로 두고 이 목록과 섞지 않는다.
public class TimeScaleController
{
    private struct Request
    {
        public float Scale;
        public float Remaining;
        public float BlendOut;
        public int Priority;
        public int Id;       // 0이면 Add로 만든 일반 요청, 아니면 AddHold가 돌려준 번호
        public bool Held;    // true면 Release 전까지 배율을 유지한다
    }

    // 놓친 Release로 슬로우가 영원히 남지 않게 하는 안전장치 (실제 시간, 초)
    private const float HoldSafetyTime = 30f;

    private int _nextId = 1;

    private readonly List<Request> _requests = new List<Request>();

    public bool HasRequests => _requests.Count > 0;

    public void Add(float scale, float duration, float blendOut, int priority)
    {
        if (duration <= 0f || scale >= 1f)
            return;

        _requests.Add(new Request
        {
            Scale = Mathf.Max(0f, scale),
            Remaining = duration,
            BlendOut = Mathf.Clamp(blendOut, 0f, duration),
            Priority = priority
        });
    }

    // Release를 부를 때까지 유지되는 요청. 돌려준 번호(0이면 실패)로 Release한다
    public int AddHold(float scale, int priority)
    {
        if (scale >= 1f)
            return 0;

        int id = _nextId++;

        _requests.Add(new Request
        {
            Scale = Mathf.Max(0f, scale),
            Remaining = HoldSafetyTime,
            Priority = priority,
            Id = id,
            Held = true
        });

        return id;
    }

    // AddHold로 만든 요청을 푼다. blendOut초 동안 배율이 1로 돌아온다 (0이면 바로)
    public void Release(int id, float blendOut)
    {
        if (id <= 0)
            return;

        for (int i = 0; i < _requests.Count; i++)
        {
            Request r = _requests[i];

            if (r.Id != id)
                continue;

            if (blendOut <= 0f)
            {
                _requests.RemoveAt(i);

                if (_requests.Count == 0)
                    Apply(1f);
            }
            else
            {
                r.Held = false;
                r.Remaining = blendOut;
                r.BlendOut = blendOut;
                _requests[i] = r;
            }

            return;
        }
    }

    public void Update(float unscaledDeltaTime)
    {
        if (_requests.Count == 0)
            return;

        float result = 1f;
        int bestPriority = int.MinValue;

        for (int i = _requests.Count - 1; i >= 0; i--)
        {
            Request r = _requests[i];
            r.Remaining -= unscaledDeltaTime;

            if (r.Remaining <= 0f)
            {
                _requests.RemoveAt(i);
                continue;
            }

            _requests[i] = r;

            float effective = r.Scale;

            if (!r.Held && r.BlendOut > 0f && r.Remaining < r.BlendOut)
                effective = Mathf.Lerp(1f, r.Scale, r.Remaining / r.BlendOut);

            if (r.Priority > bestPriority || (r.Priority == bestPriority && effective < result))
            {
                bestPriority = r.Priority;
                result = effective;
            }
        }

        Apply(_requests.Count == 0 ? 1f : result);
    }

    // 우선순위가 priority보다 낮은 일반 요청(Add로 만든 것)을 바로 지운다. 눌러 둔(Hold) 요청은 건드리지 않는다.
    // 느려지다가 풀리는 연출이 아직 남은 채로 더 센 연출(히트스톱)이 나오면, 센 연출이 끝난 뒤 다시 느려지는 걸 막는다
    public void CancelBelow(int priority)
    {
        bool removed = false;

        for (int i = _requests.Count - 1; i >= 0; i--)
        {
            if (_requests[i].Held || _requests[i].Priority >= priority)
                continue;

            _requests.RemoveAt(i);
            removed = true;
        }

        // 지운 뒤 남은 요청이 없으면 이번 프레임에 바로 1로 돌린다 (Update는 요청이 없으면 아무것도 하지 않는다)
        if (removed && _requests.Count == 0)
            Apply(1f);
    }

    // 모든 요청을 지우고 배율을 1로 되돌린다
    public void Reset()
    {
        _requests.Clear();
        Apply(1f);
    }

    private static void Apply(float scale)
    {
        if (!PlayerTime.RewardPaused && !GamePause.IsPaused) Time.timeScale = scale;
    }
}
