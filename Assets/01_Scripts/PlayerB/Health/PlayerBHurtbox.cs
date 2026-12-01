using System;
using UnityEngine;

// B가 공격을 받는 입구 (A의 PlayerAHurtbox와 같은 모양)
// 적의 공격은 IDamageable만 알면 되므로 이 컴포넌트가 받아서 "맞을지 말지"만 정한다
//   1. 이미 죽었으면 무시한다
//   2. 패링한 적의 공격이면 막는다               → Parried
//      일반 공격 패링(좌클릭, 판정은 PlayerBParry) 또는 교체 지원 패링(교체로 들어올 때, RegisterAssistParry)
//   3. 회피 무적 구간이면 막는다                → Evaded (회피에 알려 극한 회피 판정도 한다: PlayerBDodge.TryEvade)
//   4. 피격 후 무적·교체 무적이면 무시한다       → Blocked
//   5. 아니면 체력을 깎고 피격 후 무적을 건다   → Damaged
//   (패링 전용 공격(DamageInfo.ParryOnly)은 3·4를 건너뛴다. 패링으로만 막는다)
// 피격 모션·경직·밀림은 Damaged를 구독하는 PlayerBHitReaction이 맡는다
// 공격은 콜라이더의 부모 방향으로 IDamageable을 찾으므로, B 몸 콜라이더(CharacterController)와 같은 오브젝트에 둔다
public class PlayerBHurtbox : MonoBehaviour, IDamageable
{
    [SerializeField] private PlayerBHealth _health;
    [SerializeField] private PlayerBDodge _dodge; // 비어 있으면 회피 무적 없이 맞는다
    [SerializeField] private PlayerBParry _parry; // 비어 있으면 일반 공격 패링으로 막지 않는다

    [Header("Debug")]
    [Tooltip("켜면 맞음·회피·무적으로 막음을 Console에 남긴다 (테스트용)")]
    [SerializeField] private bool _log = true;

    // 패링으로 막은 공격 (일반 공격 패링, 교체 지원 패링)
    public event Action<DamageInfo> Parried;

    // 회피 무적으로 막은 공격
    public event Action<DamageInfo> Evaded;

    // 피격 후 무적·교체 무적이라 무시한 공격
    public event Action<DamageInfo> Blocked;

    // 실제로 맞은 공격 (체력이 이미 깎인 뒤)
    public event Action<DamageInfo> Damaged;

    private float _invincibleTimer; // 0보다 크면 무적 (피격 후 무적, 교체 등장 무적)
    private bool _invincibleHold;   // 켜 둔 동안 계속 무적 (교체로 빠지는 동안)
    private bool _skillInvincible;  // 켜 둔 동안 계속 무적 (무적 스킬을 쓰는 동안). 교체 무적과 따로 둬야 서로 끄지 않는다

    // 교체 지원 패링으로 막는 적과 남은 시간 (게임 시간). 교체로 들어올 때 생긴다 (일반 공격 패링은 PlayerBParry가 따로 기억한다)
    private GameObject _parryBlockSource;
    private float _parryBlockTimer;

    // 막는 시간 여유(초). A의 패링 막기와 같다
    private const float ParryBlockGrace = 0.15f;

    // 무적 중인가 (회피 무적은 따로 본다)
    public bool IsInvincible => _invincibleTimer > 0f || _invincibleHold || _skillInvincible;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_health == null) _health = GetComponent<PlayerBHealth>();
        if (_dodge == null) _dodge = GetComponent<PlayerBDodge>();
        if (_parry == null) _parry = GetComponent<PlayerBParry>();

        if (_health == null)
        {
            Debug.LogError("PlayerBHurtbox에 PlayerBHealth가 연결되지 않았습니다. 모든 공격이 무시됩니다.", this);
            enabled = false;
            return;
        }

        if (_dodge == null)
        {
            Debug.LogWarning("PlayerBHurtbox에 PlayerBDodge가 없어 회피 무적 없이 공격을 받습니다.", this);
        }
    }

    private void Update()
    {
        if (_invincibleTimer > 0f) _invincibleTimer -= PlayerTime.DeltaTime;

        // 적의 공격(WaitForSeconds)과 같은 게임 시간으로 센다
        if (_parryBlockTimer > 0f) _parryBlockTimer -= Time.deltaTime;
    }

    // --------------------- 다른 스크립트가 부르는 함수 --------------------------------

    // 일정 시간 동안 무적 (교체 등장 등). 이미 더 긴 무적이 남아 있으면 그대로 둔다
    public void GrantInvincibility(float seconds)
    {
        _invincibleTimer = Mathf.Max(_invincibleTimer, seconds);
    }

    // 켜 둔 동안 계속 무적 (교체로 빠지는 동안: 하던 행동을 마치는 중부터 퇴장이 끝날 때까지)
    public void SetInvincibleHold(bool hold)
    {
        _invincibleHold = hold;
    }

    // 무적 스킬을 쓰는 동안 계속 무적 (PlayerBSkill이 시전 시작에 켜고 끝나거나 끊길 때 끈다)
    public void SetSkillInvincible(bool invincible)
    {
        _skillInvincible = invincible;
    }

    // 교체 지원 패링으로 B가 들어올 때 부른다. 신호를 보낸 적의 공격을 적이 피해를 판정하는 순간(부딪치기까지 남은 시간 + 허용 시간, +여유)까지 막고,
    // 그 적에게 패링당했다고 바로 알린다
    public void RegisterAssistParry(ParrySignal signal)
    {
        if (signal.Source == null) return;

        _parryBlockSource = signal.Source;
        _parryBlockTimer = signal.Duration + signal.AcceptAfter + ParryBlockGrace;
        signal.Source.GetComponentInParent<IParryable>()?.OnParried(gameObject);
    }

    // 적의 공격이 들어오는 곳 (IDamageable)
    public void TakeDamage(DamageInfo info)
    {
        if (!enabled || _health.IsDead) return;

        if (_parry != null && _parry.TryBlock(info))
        {
            Log("패링으로 막음", info);
            Parried?.Invoke(info);
            return;
        }

        if (_parryBlockTimer > 0f && info.Source != null && info.Source == _parryBlockSource)
        {
            Log("교체 지원 패링으로 막음", info);
            Parried?.Invoke(info);
            return;
        }

        // 패링 전용 공격은 회피와 무적으로 막지 않는다
        if (!info.ParryOnly && _dodge != null && _dodge.TryEvade(info))
        {
            Log("회피로 막음", info);
            Evaded?.Invoke(info);
            return;
        }

        if (!info.ParryOnly && IsInvincible)
        {
            Log("무적이라 무시", info);
            Blocked?.Invoke(info);
            return;
        }

        if (!_health.Damage(info.Amount)) return;

        Log("맞음", info);
        _invincibleTimer = PlayerBStat.Health.HitInvincibleTime;
        Damaged?.Invoke(info);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 테스트용 로그 (끄면 문자열도 만들지 않는다)
    private void Log(string result, DamageInfo info)
    {
        if (!_log) return;

        string source = info.Source != null ? info.Source.name : "알 수 없음";
        Debug.Log($"[PlayerB 피격] {result}: 피해 {info.Amount} (공격자 {source}) → 체력 {_health.Current}/{_health.Max}", this);
    }
}
