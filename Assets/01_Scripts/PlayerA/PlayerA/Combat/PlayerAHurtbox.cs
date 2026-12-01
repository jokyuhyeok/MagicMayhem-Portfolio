using System;
using UnityEngine;

// 플레이어가 공격을 받는 입구. 적의 공격은 IDamageable만 알면 되므로 이 컴포넌트가 받아서 "맞을지 말지"만 정한다.
//   1. 이미 죽었으면 무시한다
//   2. 패링한 적의 공격이면 막는다 (판정은 PlayerAParry가 한다)            -> Parried
//      무적 스킬 시전 중이면 패링 전용 공격까지 모두 막는다                    -> Blocked
//   3. 대시 무적 구간이면 막는다 (타이밍 대시 판정은 PlayerADodge가 한다)  -> Evaded
//   4. 피격 후 무적 시간이면 무시한다                                       -> Blocked
//   (패링 전용 공격(DamageInfo.ParryOnly)은 3·4를 건너뛴다. 패링으로만 막는다)
//   5. 아니면 체력을 깎고 피격 후 무적을 건다                               -> Damaged
// 피격 모션/넉백/연출은 Damaged를 구독하는 PlayerAHitReaction이 맡는다.
// 적의 DamageMask에 이 오브젝트의 콜라이더 레이어가 들어 있어야 공격이 도달한다
// (공격은 콜라이더의 부모 방향으로 IDamageable을 찾으므로, 이 컴포넌트는 콜라이더와 같은 오브젝트나 그 부모에 둔다).
public class PlayerAHurtbox : MonoBehaviour, IDamageable, IStunReceiver
{
    [SerializeField] private PlayerAHealth _health;
    [SerializeField] private PlayerADodge _dodge;
    [Tooltip("비어 있으면 패링해도 공격을 막지 않는다")]
    [SerializeField] private PlayerAParry _parry;
    [Tooltip("비어 있으면 결계 등의 기절 요청(IStunReceiver)을 받지 않는다")]
    [SerializeField] private PlayerAStun _stun;
    [Tooltip("무적 스킬 시전 중인지 읽는다. 비어 있으면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerASkill _skill;

    // 패링으로 막은 공격
    public event Action<DamageInfo> Parried;
    // 무적(대시)으로 막은 공격
    public event Action<DamageInfo> Evaded;
    // 피격 후 무적 시간이라 무시한 공격
    public event Action<DamageInfo> Blocked;
    // 실제로 맞은 공격 (체력이 이미 깎인 뒤)
    public event Action<DamageInfo> Damaged;

    private float _invincibleTimer;
    private bool _invincibleHold;

    // 무적 중인지 (피격 후 무적 시간이 남았거나, 교체로 빠지는 동안의 고정 무적, 무적 스킬 시전 중)
    public bool IsInvincible => _invincibleTimer > 0f || _invincibleHold || IsSkillInvincible;

    private bool IsSkillInvincible => _skill != null && _skill.IsInvincible;

    private void Awake()
    {
        if (_health == null)
        {
            Debug.LogError("PlayerAHurtbox에 PlayerAHealth가 연결되지 않았습니다. 모든 공격이 무시됩니다.", this);
            enabled = false;
            return;
        }

        if (_dodge == null)
            Debug.LogWarning("PlayerAHurtbox에 PlayerADodge가 연결되지 않았습니다. 대시 무적 판정 없이 공격을 받습니다.", this);

        if (_skill == null)
            _skill = transform.root.GetComponentInChildren<PlayerASkill>(true);
    }

    // 일정 시간 동안 무적으로 만든다 (캐릭터 교체의 퇴장/등장). 이미 더 긴 무적이 남아 있으면 그대로 둔다
    public void GrantInvincibility(float seconds)
    {
        _invincibleTimer = Mathf.Max(_invincibleTimer, seconds);
    }

    // 켜 둔 동안 계속 무적이다 (캐릭터 교체로 빠지는 동안: 하던 행동을 마치는 중부터 퇴장이 끝날 때까지). 시간제 무적과 따로 쓴다
    public void SetInvincibleHold(bool hold)
    {
        _invincibleHold = hold;
    }

    private void Update()
    {
        if (_invincibleTimer > 0f)
            _invincibleTimer -= PlayerTime.DeltaTime;
    }

    // 결계 등이 부른다: 피해 없이 기절 모션만 재생한다. 죽었거나 연결이 없으면 false
    public bool ReceiveStun(float duration = 0f)
    {
        return enabled && !_health.IsDead && !IsSkillInvincible && _stun != null && _stun.Play(duration);
    }

    public void TakeDamage(DamageInfo info)
    {
        if (!enabled || _health.IsDead)
            return;

        if (_parry != null && _parry.TryBlock(info))
        {
            Parried?.Invoke(info);
            return;
        }

        // 무적 스킬은 시전 중에 패링할 수 없으므로 패링 전용 공격도 막는다
        if (IsSkillInvincible)
        {
            Blocked?.Invoke(info);
            return;
        }

        // 패링 전용 공격은 대시와 무적으로 막지 않는다
        if (!info.ParryOnly && _dodge != null && _dodge.TryEvade())
        {
            Evaded?.Invoke(info);
            return;
        }

        if (!info.ParryOnly && IsInvincible)
        {
            Blocked?.Invoke(info);
            return;
        }

        if (!_health.Damage(info.Amount))
            return;

        _invincibleTimer = PlayerAStat.Health.Hit.InvincibleTime;
        Damaged?.Invoke(info);
    }
}
