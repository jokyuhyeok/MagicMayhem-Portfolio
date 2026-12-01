using UnityEngine;

// 스킬을 지금 쓸 수 있는지 세는 도우미: 쿨타임과 충전 (PlayerBSkill이 new로 만들어 들고 있는다)
// 충전 1개짜리(보통 스킬): 쓰고 나면 쿨타임 동안 못 쓴다 (스킬이 끝나거나 끊긴 순간부터 센다)
// 충전 여러 개(Q): 한 번 쓸 때 1개를 쓴다. 비어 있는 칸은 하나씩 차례로 충전된다 (1개 충전 시간 = 쿨타임)
public class PlayerBSkillCharges
{
    private readonly int _maxCharges;
    private int _charges;           // 지금 쓸 수 있는 횟수
    private float _rechargeTimer;   // 다음 1개가 차기까지 남은 시간
    private float _cooldownTimer;   // 충전 1개짜리의 쿨타임

    public int Charges => _charges;

    // 지금 쓸 수 있나
    public bool CanCast
    {
        get
        {
            if (_maxCharges <= 1) return _cooldownTimer <= 0f;
            return _charges > 0;
        }
    }

    // HUD: 충전 1개짜리는 쿨타임, 여러 개는 하나도 없을 때 다음 1개까지 남은 시간
    public float Remaining
    {
        get
        {
            if (_maxCharges <= 1) return Mathf.Max(0f, _cooldownTimer);
            if (_charges > 0) return 0f;
            return Mathf.Max(0f, _rechargeTimer);
        }
    }

    public PlayerBSkillCharges(int maxCharges)
    {
        _maxCharges = Mathf.Max(1, maxCharges);
        _charges = _maxCharges;
    }

    // 매 프레임. cooldown = 지금 적용되는 쿨타임 (강화 반영)
    public void Tick(float deltaTime, float cooldown)
    {
        if (_cooldownTimer > 0f) _cooldownTimer -= deltaTime;

        if (_maxCharges <= 1 || _charges >= _maxCharges) return;

        _rechargeTimer -= deltaTime;

        if (_rechargeTimer > 0f) return;

        _charges++;
        _rechargeTimer = cooldown;
    }

    // 시전을 시작할 때: 충전형이면 1개를 쓴다 (꽉 찬 상태에서 쓰면 그때부터 충전 시작)
    public void Use(float cooldown)
    {
        if (_maxCharges <= 1) return;

        if (_charges >= _maxCharges) _rechargeTimer = cooldown;
        _charges--;
    }

    // 남은 충전을 모두 쓴다 (Q: 적이 없으면 한 번만 돌진하고 다 쓴 것과 같은 쿨타임). 비어 있는 칸은 평소처럼 하나씩 찬다
    public void UseAll(float cooldown)
    {
        if (_maxCharges <= 1 || _charges <= 0) return;

        if (_charges >= _maxCharges) _rechargeTimer = cooldown;
        _charges = 0;
    }

    // 시전이 끝나거나 끊겼을 때: 충전 1개짜리는 이때부터 쿨타임
    public void EndCast(float cooldown)
    {
        if (_maxCharges <= 1) _cooldownTimer = cooldown;
    }
}
