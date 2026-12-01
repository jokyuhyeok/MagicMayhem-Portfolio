using UnityEngine;

// 교체로 빠지는 캐릭터 한 명의 수명. 교체가 시작될 때 만들어 끝날 때까지 이 안에서 전부 정리한다:
// 새 캐릭터와의 충돌 무시, 교체 순간부터 퇴장이 끝날 때까지의 무적, 행동이 끝나길 기다렸다가 퇴장시키기, 끝나면 충돌을 되돌리고 끄기.
// 한 곳이 어긋나서 다른 곳이 남는 일이 없도록 시작과 끝을 같은 객체가 맡는다.
internal sealed class PartyLeaving
{
    public IPartyMember Member { get; }
    public IPartyMember Partner { get; }   // 충돌을 서로 무시하게 해 둔 상대 (새로 조작하게 된 캐릭터)

    private readonly Vector3 _direction;
    private bool _exiting;                 // BeginExit을 불렀는지 (죽어서 퇴장을 생략한 경우도 true)
    private bool _done;                    // Exited를 받았는지
    private float _deadline;               // 이 시각까지 끝나지 않으면 강제로 끝낸다

    public PartyLeaving(IPartyMember member, IPartyMember partner, Vector3 direction)
    {
        Member = member;
        Partner = partner;
        _direction = direction;
    }

    // 교체가 시작된 직후에 한 번. 등장하는 캐릭터가 이전 자리로 들어오므로 서로 막지 않게 하고,
    // 하던 행동을 마치는 동안에도 맞지 않게 무적으로 만든다 (퇴장이 끝나 정리할 때 푼다)
    public void Begin()
    {
        SetCollisionIgnored(true);
        Member.SetInvincible(true);
    }

    // 퇴장 모션 없이 hideDelay 뒤에 끄도록 바꾼다 (죽은 캐릭터)
    public void MarkDead(float now, float hideDelay)
    {
        _exiting = true;
        _done = false;
        _deadline = now + hideDelay;
    }

    // 퇴장이 끝났다고 캐릭터가 알려 왔을 때
    public void NotifyExited()
    {
        if (_exiting)
            _done = true;
    }

    // 매 프레임: 행동이 끝나면 퇴장을 시작하고, 끝났으면 정리한다. 정리까지 마쳤으면 true
    public bool Tick(float now, float exitTimeout)
    {
        if (!_exiting)
        {
            if (Member.IsBusy)
                return false;

            _exiting = true;
            _deadline = now + exitTimeout;
            Member.BeginExit(_direction);
        }

        // BeginExit 안에서 곧바로 Exited가 온 경우(시작하지 못함)도 _done으로 잡힌다
        if (!_done && now < _deadline)
            return false;

        SetCollisionIgnored(false);
        Member.SetInvincible(false);
        Member.Transform.gameObject.SetActive(false);
        return true;
    }

    // 두 캐릭터의 모든 콜라이더끼리 충돌을 무시하거나 되돌린다. 꺼진 콜라이더는 건너뛴다
    private void SetCollisionIgnored(bool ignored)
    {
        Collider[] first = Member.Transform.GetComponentsInChildren<Collider>();
        Collider[] second = Partner.Transform.GetComponentsInChildren<Collider>();

        foreach (Collider x in first)
        {
            foreach (Collider y in second)
            {
                if (x != null && y != null && x.enabled && y.enabled)
                    Physics.IgnoreCollision(x, y, ignored);
            }
        }
    }
}
