// 대시 연속 횟수와 대기 (PlayerADodge가 new로 만들어 들고 있는다. PlayerB의 PlayerBDodgeChain과 같은 규칙)
// 스태미나 없이 연속 MaxChain회(기본 2)까지. 다 쓰면 마지막 대시가 끝난 뒤 ChainCooldown 동안 대시 불가
//   연속 = 대시가 끝나고 ChainWindow 안에 다시 대시하는 것. 그보다 늦으면 횟수가 처음으로
//   예) 대시1 -> 이어서 대시2 -> 대시2가 끝나면 대기 시작 -> 대기가 끝나면 다시 2회
// 수치는 PlayerAStat.Dodge에서 쓸 때마다 읽는다 (에셋을 고치면 바로 반영된다)
public class PlayerADodgeChain
{
    private int _count;          // 이번 연속에서 쓴 대시 횟수
    private float _chainTimer;   // 0보다 크면 다음 대시를 연속으로 센다 (대시가 끝난 뒤 ChainWindow부터 줄어든다)
    private float _cooldown;     // 0보다 크면 대기 중 (대시 불가)
    private bool _active;        // 횟수를 센 대시가 아직 안 끝났나 (끝날 때 대기 또는 연속 시간을 시작한다)

    // 남은 대기 시간(초). 0이면 대기 중 아님 (HUD용)
    public float CooldownRemaining => _cooldown > 0f ? _cooldown : 0f;

    // 지금 연속으로 더 쓸 수 있는 횟수 (HUD용. 대기 중이면 0)
    public int Remaining
    {
        get
        {
            if (_cooldown > 0f) return 0;
            if (IsNewChain) return PlayerAStat.Dodge.MaxChain;

            int left = PlayerAStat.Dodge.MaxChain - _count;
            return left > 0 ? left : 0;
        }
    }

    // 다음 대시가 새 연속의 첫 대시인가 (대시 중이 아니고, 연속 시간도 지났다)
    private bool IsNewChain => !_active && _chainTimer <= 0f;

    // 대기 중이 아니고, 새 연속이거나 연속 횟수가 남았는가
    public bool CanStart()
    {
        if (_cooldown > 0f) return false;
        if (IsNewChain) return true;

        return _count < PlayerAStat.Dodge.MaxChain;
    }

    // 대시를 시작했다: 새 연속이면 처음부터 세고, 한 번 더한다
    public void Begin()
    {
        if (IsNewChain) _count = 0;

        _count++;
        _active = true;
    }

    // 대시 하나가 끝났을 때 (끝 지점, 이동으로 끝냄, 끊김, 꺼짐). 이미 끝난 뒤에 또 불러도 아무 일도 없다
    // 1. 연속 횟수를 다 썼으면: 대기 시작, 횟수 초기화
    // 2. 아니면: 연속 시간 시작 (그 안에 대시하면 이어서 센다)
    public void End()
    {
        if (!_active) return;

        _active = false;

        if (_count >= PlayerAStat.Dodge.MaxChain)
        {
            _cooldown = PlayerAStat.Dodge.ChainCooldown;
            _count = 0;
            _chainTimer = 0f;
        }
        else
        {
            _chainTimer = PlayerAStat.Dodge.ChainWindow;
        }
    }

    // 매 프레임 시간을 줄인다
    public void Tick(float deltaTime)
    {
        if (_cooldown > 0f) _cooldown -= deltaTime;
        if (_chainTimer > 0f) _chainTimer -= deltaTime;
    }
}
