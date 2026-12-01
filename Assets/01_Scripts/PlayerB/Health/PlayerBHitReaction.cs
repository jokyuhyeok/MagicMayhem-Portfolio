using UnityEngine;

// 맞았을 때 B의 반응: 피격 연출, 밀림, 피격 모션과 경직 (A의 PlayerAHitReaction과 같은 역할)
// 체력·무적 판정은 하지 않는다 (PlayerBHurtbox가 정한 "맞았다"를 Damaged로 받아 반응만 한다)
// 사용권·잠금·시간·끊김 규칙은 PlayerBAction이 맡는다
//
// 끼어들기: 피격(3)이 공격(1)·회피(2)보다 우선이라 그 도중에도 바로 경직한다 (공격은 끊기고 다음은 1타부터)
// 슈퍼아머 스킬 중에는 사용권 심판이 피격을 거절한다 → 체력은 깎이고 연출만 난다 (스킬 데이터의 SuperArmor)
// 경직: HitStunTime초. 그 중 HitMoveCancelStart 비율 이후(후반 구간)에는 이동·공격·회피가 경직을 끊는다
// 밀림: 맞은 방향으로 HitKnockbackStrength(m/s)에서 시작해 경직이 끝날 때 0이 되도록 줄어든다
// 모션: Animator에 HitStateName 상태가 있으면 재생하고, 없으면 모션 없이 경직만 한다
// 간격: HitMotionEvery번 맞을 때마다 한 번만 모션·경직·넉백 (11/26: 2번에 1번). 나머지 피격은 체력·연출만
[DefaultExecutionOrder(PlayerBExecutionOrder.Hit)]
public class PlayerBHitReaction : PlayerBAction
{
    private const float ReturnBlendTime = 0.15f; // 경직이 끝나고 이동 모션으로 돌아갈 때 섞는 시간(초)

    [Header("Hit")]
    [SerializeField] private PlayerBHurtbox _hurtbox;
    [SerializeField] private PlayerBHealth _health;
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBAnimator _animator;

    private Vector3 _knockbackDirection; // 밀리는 방향 (높이 0, 길이 1. 0이면 밀리지 않음)
    private float _stunTime;             // 이번 경직 길이(초)
    private bool _recovering;            // 후반 구간에 들어섰나
    private int _hitCount;               // 피격 모션 간격을 세는 맞은 횟수 (모션을 하면 0으로)

    public bool IsStunned => IsRunning;

    protected override PlayerBActionType OwnedAction => PlayerBActionType.Hit;

    // ---------------- Unity 함수 ---------------------------------------------------

    protected override void Awake()
    {
        base.Awake();

        if (!enabled) return;

        if (_hurtbox == null) _hurtbox = GetComponent<PlayerBHurtbox>();
        if (_health == null) _health = GetComponent<PlayerBHealth>();
        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();

        if (_hurtbox == null || _health == null || _motor == null || _animator == null)
        {
            Debug.LogError("PlayerBHitReaction에 Hurtbox, Health, Motor, Animator를 연결해주세요.", this);
            enabled = false;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (_hurtbox != null) _hurtbox.Damaged += HandleDamaged;
    }

    protected override void OnDisable()
    {
        if (_hurtbox != null) _hurtbox.Damaged -= HandleDamaged;

        base.OnDisable();
        _recovering = false;
    }

    private void Update()
    {
        if (!IsRunning) return;

        Tick();

        // 1. 밀림: 처음 속도에서 경직이 끝날 때 0이 되도록 줄인다
        float remain = 1f - Mathf.Clamp01(Elapsed / _stunTime);
        _motor.MoveHorizontal(_knockbackDirection * (PlayerBStat.Health.HitKnockbackStrength * remain * PlayerTime.DeltaTime));

        // 2. 후반 구간에 들어서면 한 번만: 끊기 허용, 이동·점프 잠금 해제
        if (!_recovering && Elapsed >= _stunTime * PlayerBStat.Health.HitMoveCancelStart)
        {
            _recovering = true;
            EnterRecovery();
        }

        // 3. 후반 구간에서 이동하면, 또는 경직 시간이 끝나면 끝낸다
        if ((_recovering && PlayerMove.HasMoveInput) || Elapsed >= _stunTime) EndHit();
    }

    // ---------------- 피격 ---------------------------------------------------------

    // 실제로 맞았을 때 (PlayerBHurtbox.Damaged)
    private void HandleDamaged(DamageInfo info)
    {
        // 연출은 스킬 중(슈퍼아머)에도 낸다
        GameFeel.Play(PlayerBStat.Health.HitFeel, info.Direction);

        // 죽었으면 사망 처리(PlayerBDeath)가 이어받는다
        if (_health.IsDead) return;

        // HitMotionEvery번 맞을 때마다 한 번만 모션·경직·넉백 (나머지는 하던 행동을 그대로 한다)
        _hitCount++;
        if (_hitCount < Mathf.Max(1, PlayerBStat.Health.HitMotionEvery)) return;

        // 슈퍼아머 스킬 중이면 사용권 심판이 거절한다 (횟수는 남겨 두어 스킬이 끝난 뒤 첫 피격에 모션)
        if (!TryAcquire()) return;

        _hitCount = 0;

        Vector3 away = info.Direction;
        away.y = 0f;
        _knockbackDirection = away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.zero;
        _stunTime = PlayerBStat.Health.HitStunTime;
        _recovering = false;

        Run();                    // 시간 0, 이동·점프 잠금
        _motor.StopRootMotion();  // 앞 행동의 루트모션이 남지 않게

        if (_animator.HasState(PlayerBStat.Health.HitStateName))
        {
            _animator.PlayAction(PlayerBStat.Health.HitStateName, PlayerBStat.Health.HitCrossFade, 0f, 1f);
        }
    }

    // 스스로 끝낼 때 (경직 끝, 후반 구간 이동)
    private void EndHit()
    {
        _recovering = false;

        Finish(); // 사용권 반납, 잠금 해제
        _animator.PlayLocomotion(ReturnBlendTime);
    }

    // 다른 행동(후반 구간의 공격·회피 등)이 사용권을 가져갔을 때. 밀림은 Update가 멈추면서 같이 멈춘다
    protected override void OnInterrupted()
    {
        _recovering = false;
    }
}
