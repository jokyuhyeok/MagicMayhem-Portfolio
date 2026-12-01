// 콤보 스킬(Q)의 순서를 세는 도우미: 이번에 몇 번째 묶음을 쓸지, 다음 묶음을 예약했는지 (PlayerBSkill이 new로 만들어 들고 있는다)
// 한 번 쓸 때 조각 묶음 하나만 재생한다. 끝나고 Interval 안에 다시 쓰면 다음 묶음, 지나면 처음 묶음부터
// Interval 중에 이동·다른 행동을 하면 끊긴다 (Break). 진행 중에 다시 누르면 다음 묶음 1개를 예약한다 (Queue)
// 묶음이 1개인 스킬(E, R)은 늘 처음 묶음이고 예약도 하지 않는다
public class PlayerBSkillCombo
{
    private readonly int _count;    // 묶음 수
    private int _next;              // 다음에 재생할 묶음 번호
    private float _intervalTimer;   // 0보다 크면 다음 묶음으로 이어 쓸 수 있다
    private bool _queued;           // 진행 중에 눌러 둔 다음 묶음 예약 (1개만)

    public int Next => _next;
    public bool IsWaiting => _intervalTimer > 0f;
    public bool HasQueued => _queued;

    public PlayerBSkillCombo(int count)
    {
        _count = count < 1 ? 1 : count;
    }

    // 매 프레임: Interval이 지나면 처음 묶음으로
    public void Tick(float deltaTime)
    {
        if (_intervalTimer <= 0f) return;

        _intervalTimer -= deltaTime;

        if (_intervalTimer <= 0f) _next = 0;
    }

    // 시전을 시작할 때: 이번에 재생할 묶음 번호
    public int Begin()
    {
        _intervalTimer = 0f;
        return _next;
    }

    // 시전이 끝났을 때. 끝까지 간 묶음 다음이 남아 있으면 Interval 동안 이어 쓸 수 있다
    public void End(bool completed, float interval)
    {
        if (completed && _next + 1 < _count && interval > 0f)
        {
            _next++;
            _intervalTimer = interval;
            return;
        }

        _next = 0;
    }

    // Interval 중에 이동·다른 행동을 했을 때: 다음은 처음 묶음부터
    public void Break()
    {
        _intervalTimer = 0f;
        _next = 0;
    }

    // 진행 중에 다시 눌렀을 때: 다음 묶음을 1개 예약
    public void Queue()
    {
        if (_count > 1) _queued = true;
    }

    // 이동·공격·회피를 누르거나 끊겼을 때
    public void CancelQueue()
    {
        _queued = false;
    }

    // 끝났을 때: 예약이 있고 다음 묶음을 이어 쓸 수 있으면 true (예약은 비운다)
    public bool TakeQueued()
    {
        bool ready = _queued && IsWaiting;
        _queued = false;
        return ready;
    }
}
