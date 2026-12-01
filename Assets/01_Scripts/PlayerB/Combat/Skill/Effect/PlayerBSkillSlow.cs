using UnityEngine;

// 스킬의 슬로우 (PlayerBSkill이 new로 만들어 들고 있는다)
// 월드와 B를 함께 느리게 한다 (A의 GameFeel 시간 요청을 쓰고, PlayerTime 예외는 걸지 않는다 → B도 느려진다)
//
// "스윽" 느려지게: A의 시간 요청은 거는 순간 그 배율이 되므로,
// 바뀌는 동안 매 프레임 조금씩 다른 배율의 요청으로 갈아 끼운다 (새 요청을 먼저 걸고 옛 요청을 지워 배율이 1로 튀지 않게)
// 풀 때는 A의 GameFeel이 정한 시간 동안 서서히 1로 돌아온다
// 시간은 모두 실제 시간(unscaled)으로 센다 (느려진 시간으로 세면 슬로우가 끝나지 않는다)
public class PlayerBSkillSlow
{
    private const int Priority = 5;        // 히트스톱(0~1)보다 높고 첫 스킬 시간정지(10)보다 낮다
    private const float MinStep = 0.01f;   // 배율이 이만큼 바뀌었을 때만 요청을 갈아 끼운다

    private int _holdId;           // 지금 걸어 둔 시간 요청 번호 (0 = 슬로우 없음)
    private float _current = 1f;   // 지금 걸려 있는 배율
    private float _from;           // 바뀌기 시작할 때 배율
    private float _to;             // 목표 배율
    private float _blendTime;      // 목표까지 걸리는 시간(초)
    private float _timer;          // 바뀌기 시작한 뒤 흐른 시간(초)
    private bool _changing;        // 목표 배율로 바뀌는 중인가

    public bool IsActive => _holdId != 0;

    // blendTime초 동안 scale배로 서서히 바꾼다. scale이 1 이상이면 그 시간 동안 풀린다
    public void Change(float scale, float blendTime)
    {
        if (scale >= 1f)
        {
            Release(blendTime);
            return;
        }

        _from = _current;
        _to = scale;
        _blendTime = blendTime;
        _timer = 0f;
        _changing = true;

        if (blendTime <= 0f) Update(0f); // 바로 바꾼다
    }

    // 매 프레임 PlayerBSkill이 부른다 (실제 시간)
    public void Update(float unscaledDeltaTime)
    {
        if (!_changing) return;

        _timer += unscaledDeltaTime;
        float t = _blendTime > 0f ? Mathf.Clamp01(_timer / _blendTime) : 1f;
        float scale = Mathf.Lerp(_from, _to, t);

        if (t >= 1f) _changing = false;

        if (Mathf.Abs(scale - _current) >= MinStep || !_changing) Apply(scale);
    }

    // 슬로우를 푼다. blendOut초(실제 시간) 동안 1로 돌아온다 (0이면 바로)
    public void Release(float blendOut)
    {
        _changing = false;
        _current = 1f;

        if (_holdId == 0) return;

        GameFeel.ReleaseTime(_holdId, blendOut);
        _holdId = 0;
    }

    // ---------------------- 내부 처리 ----------------------------------------

    // 새 배율 요청을 먼저 걸고 옛 요청을 지운다 (둘 사이에 배율이 1로 돌아가지 않게)
    private void Apply(float scale)
    {
        int newId = GameFeel.HoldTime(scale, Priority);

        if (_holdId != 0) GameFeel.ReleaseTime(_holdId, 0f);

        _holdId = newId;
        _current = scale;
    }
}
