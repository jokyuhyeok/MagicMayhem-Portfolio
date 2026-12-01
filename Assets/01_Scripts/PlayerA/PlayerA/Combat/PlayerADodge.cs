using System;
using UnityEngine;

// 대시. 평화 상태는 코드가 속도 커브로 이동시키고, 전투 상태는 4방향 모션의 루트모션으로 이동한다.
// 소유권, 이동 제어, 길이, 경과 시간, 끊김 처리는 PlayerAAction이 맡는다.
//
// 타이밍 대시: 대시의 무적 구간(InvincibleStart~End)에 들어온 공격을 TryEvade로 막으면 성공으로 기록하고,
// 대시가 끝날 때(시간이 다 차거나 이동 입력으로 끊길 때) 소유권을 놓지 않고 추가 모션(Perfect)으로 이어 간다.
// 추가 모션도 같은 대시 소유권 안에서 도는 "후속 구간"이라 길이, 이동 취소, 끊김 규칙이 대시와 같다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Dodge)]
public class PlayerADodge : PlayerAAction
{
    // 4방향 분류 경계 (바라보던 방향 기준): 앞은 ±45도 이내, 뒤는 135도 이상, 그 사이는 좌/우
    private const float FrontAngle = 45f;
    private const float BackAngle = 135f;
    private const int CurveSamples = 16;

    // 정면 판정 각도, 공중 대시 횟수, 평화/전투 대시 프로필은 PlayerAStat(ScriptableObject)에서 읽는다
    private PlayerADodgeStatData.PeaceDodgeProfile PeaceProfile => PlayerAStat.Dodge.Peace;
    private PlayerADodgeStatData.DodgeProfile CombatProfile => PlayerAStat.Dodge.Combat;

    public bool IsDodging => IsRunning;
    public bool IsCombatDodge { get; private set; }
    // 평화 대시용: 대시 직전에 바라보던 방향 기준으로 정면(허용 각도 이내)인지
    public bool IsForwardDodge { get; private set; }
    // 전투 대시용: 대시 직전 바라보던 방향 기준 4방향. 앞(0,1) 뒤(0,-1) 좌(-1,0) 우(1,0)
    public Vector2 LocalDodgeDirection { get; private set; }
    public Vector3 DodgeDirection { get; private set; }

    public event Action DodgeStarted;
    public event Action DodgeEnded;
    // 이동 입력으로 대시가 일찍 끝났을 때만 (DodgeEnded 직후). 애니메이션이 이동 모션으로 바로 넘어가는 데 쓴다
    public event Action DodgeCanceledByMove;
    // 타이밍 대시 추가 모션이 시작될 때 (애니메이션이 ActivePerfect로 상태를 재생하고 길이를 알려 준다)
    public event Action PerfectDodgeStarted;
    // 추가 모션이 끝났을 때 (끝까지 재생했거나 이동 입력으로 끊겼을 때. 공격 등에 끊긴 경우는 불리지 않는다)
    public event Action PerfectDodgeEnded;
    // 무적 구간에서 공격을 막을 때마다 (대시를 시작하고 흐른 시간(초), 타이밍 대시 성공 여부). 판정 시간 조절용 테스트 로그가 읽는다
    public event Action<float, bool> EvadeJudged;
    // 강화 상태(타이밍 대시 성공 뒤 좌클릭으로 강화 공격을 쓸 수 있는 상태)가 시작될 때 (유지 시간)
    public event Action<float> EmpowerStarted;
    // 강화 상태가 끝날 때 (강화 공격을 써서 끝났으면 true, 시간이 다 돼 사라졌으면 false)
    public event Action<bool> EmpowerEnded;
    // 강화 공격(스킬)이 시전되는 순간. 강화 상태가 끝난 직후에 불린다
    public event Action EmpowerStrikeStarted;

    public bool IsEmpowered => _empowered;
    public float EmpowerRemaining => _empowered ? _empowerTimer : 0f;

    public bool IsInPerfectFollowUp => _inFollowUp;
    public PlayerADodgeStatData.PerfectDodgeProfile ActivePerfect => _activeProfile.Perfect;

    // 지금 공격을 맞지 않는 구간인지
    public bool IsInvincible
    {
        get
        {
            if (!IsRunning)
                return false;

            if (_inFollowUp)
                return _activeProfile.Perfect.Invincible;

            float progress = ActiveDuration > 0f ? Elapsed / ActiveDuration : 1f;
            return progress >= _activeProfile.InvincibleStart && progress <= _activeProfile.InvincibleEnd;
        }
    }

    [Header("Game Feel")]
    [Tooltip("타겟 기준 연출(VFX의 기준 = 타겟)에 락온 타겟이나 카메라 중앙 지점을 넘겨 주는 곳. 비워 두면 타겟 기준 VFX는 나오지 않는다")]
    [SerializeField] private PlayerAAim _playerAim;
    [Tooltip("강화 공격을 시전할 스킬 (비어 있으면 같은 캐릭터 아래에서 찾는다)")]
    [SerializeField] private PlayerASkill _skill;
    [Tooltip("강화 상태에서 좌클릭하면 시전할 스킬 데이터. RainBullet의 공중 이동 사격을 한 번 쓰고 땅으로 돌아오는 스킬. 비워 두면 퍼펙트 모션을 대신 재생한다")]
    [SerializeField] private PlayerASkillData _empowerStrike;

    private PlayerADodgeStatData.DodgeProfile _activeProfile;
    private const float InputBufferTime = 0.2f;  // 쿨다운 등으로 못 쓴 회피 입력을 기억해 두는 시간
    private bool _dodgeRequested;
    private float _dodgeBufferTimer;
    private float _cooldownTimer;
    private readonly PlayerADodgeChain _chain = new PlayerADodgeChain();  // 연속 횟수와 소진 뒤 대기
    private int _airDodgesUsed;
    private ulong _cuesFiredMask;  // 이번 대시에서 이미 낸 게임필 큐 (시작할 때 0으로 되돌린다)
    private bool _evadedHit;       // 이번 대시의 무적 구간에서 공격을 막았는지 (타이밍 대시 성공 표시)
    private bool _inFollowUp;      // 타이밍 대시 추가 모션 구간인지
    private int _worldSlowId;          // 타이밍 대시 성공으로 건 월드 슬로우 번호 (0이면 안 걸려 있음)
    private float _worldSlowTimer;     // 슬로우가 풀리기 시작할 때까지 남은 실제 시간(초)
    private int _strikeSlowId;         // 강화 공격 중 더 깊게 건 슬로우 번호 (0이면 없음)
    private int _slowVisualId;         // 슬로우 동안 켜 둔 화면 연출 번호 (0이면 없음)
    private Vector3? _backRollReturnFacing;   // 입력 없이 전투 대시(뒤 구르기)를 하면 처음 바라보던 방향. 구르는 중간에 다시 이 방향으로 돌아선다
    private bool _awaitStrikeHit;      // 강화 공격을 시작해서 첫 명중으로 슬로우를 풀기를 기다리는 중
    private float _strikeSlowTimer;    // 명중이 없을 때 슬로우를 풀기까지 남은 실제 시간
    private int _strikeHits;           // 강화 공격 중 터진 총알 수
    private PlayerAFire _fireForSlow;
    private float _worldSlowBlendOut;  // 풀 때의 복귀 시간 (건 순간의 값을 기억한다)
    private bool _empowered;           // 강화 상태인지 (좌클릭하면 강화 공격)
    private float _empowerTimer;       // 강화 상태가 사라질 때까지 남은 시간(초)
    private float _empowerClickTimer;  // 강화 상태에서 눌러 둔 좌클릭을 기억하는 남은 시간 (대시가 도는 동안은 줄지 않는다)
    private float _peaceSpeedScale; // 커브 값 -> 속도(m/s) 환산 계수. 대시를 시작할 때 한 번 계산한다
    private Func<FeelTarget> _feelTargetProvider;  // 타겟 기준 연출이 쓸 기준 (큐가 발동할 때만 구한다)

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Dodge;
    // 뒤 구르기는 클립 전체를 구른다 (전투 대시의 종료 지점이 짧아도 구르기 중간에 끊기지 않게)
    private const float BackRollEndNormalizedTime = 0.95f;
    private bool _isBackRoll;
    private float _accentTimer;   // 한 발 터질 때마다 플레이어가 잠깐 느려지는 남은 시간(실제 시간)
    private const float BackRollTurnStart = 0.7f;   // 뒤 구르기에서 몸을 돌려 세우기 시작하는 진행도
    private const float BackRollTurnSpeed = 1500f;  // 도는 속도(도/초)
    // 타이밍 회피에 성공해 뒤로 빠지며 뒤돌아 도는 구르기(roll_front_TurnBack)로 바뀐 상태
    private const float PerfectRollEndNormalizedTime = 0.97f;
    private bool _perfectRoll;
    public bool IsPerfectRoll => _perfectRoll;

    protected override float EndNormalizedTime =>
        _inFollowUp ? _activeProfile.Perfect.EndNormalizedTime
        : _perfectRoll ? PerfectRollEndNormalizedTime
        : _isBackRoll ? Mathf.Max(_activeProfile.EndNormalizedTime, BackRollEndNormalizedTime)
        : _activeProfile.EndNormalizedTime;

    protected override void Awake()
    {
        base.Awake();
        _activeProfile = PeaceProfile;

        if (_playerAim != null)
            _feelTargetProvider = _playerAim.GetFeelTarget;
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
        {
            InputHandler.DodgePressed += RequestDodge;
            InputHandler.AttackPressed += OnAttackPressed;
        }
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
        {
            InputHandler.DodgePressed -= RequestDodge;
            InputHandler.AttackPressed -= OnAttackPressed;
        }

        base.OnDisable();
        EndWorldSlow(0.1f);
        EndEmpower(false);
        _chain.End();
        _dodgeRequested = false;
        _dodgeBufferTimer = 0f;
    }

    private void RequestDodge() => _dodgeRequested = true;

    // 강화 상태에서만 좌클릭을 기억해 둔다 (평소 공격은 PlayerAAttack이 따로 받는다)
    private void OnAttackPressed()
    {
        if (_empowered)
            _empowerClickTimer = InputBufferTime;
    }

    // 전투 구르기 동안만 루트모션 거리를 늘린다 (다른 행동의 루트모션에는 영향을 주지 않는다)
    private void ApplyRollDistance()
    {
        Motor.RootMotionScale = IsRunning && IsCombatDodge && !_inFollowUp ? _activeProfile.RollDistanceScale : 1f;
    }

    private void Update()
    {
        UpdateWorldSlow();
        ApplyRollDistance();
        UpdateEmpower();

        // 뒤 구르기가 중간 복귀 지점 전에 끝났으면(프레임이 길 때 등) 끝난 자리에서 처음 바라보던 쪽으로 돌려 세운다
        if (_backRollReturnFacing.HasValue && !IsRunning)
        {
            Vector3 flat = Vector3.ProjectOnPlane(_backRollReturnFacing.Value, Vector3.up);

            if (flat.sqrMagnitude > 0.0001f)
                Motor.transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);

            _backRollReturnFacing = null;
        }

        // 입력 버퍼: 쿨다운이나 다른 행동 때문에 못 쓴 입력을 잠깐 기억했다가 조건이 되면 바로 쓴다
        if (_dodgeRequested)
            _dodgeBufferTimer = InputBufferTime;
        else
            _dodgeBufferTimer -= Time.deltaTime;

        _dodgeRequested = false;
        bool request = _dodgeBufferTimer > 0f;

        _cooldownTimer = Mathf.Max(0f, _cooldownTimer - Time.deltaTime);
        _chain.Tick(Time.deltaTime);

        // 땅에 닿으면 공중 대시 횟수를 되돌린다
        if (Motor.IsGrounded)
            _airDodgesUsed = 0;

        // 시간이 다 찼으면 이번 프레임 처음에 끝낸다 (마지막 프레임의 이동도 유지하기 위해)
        if (IsRunning && HasPassed(1f))
            EndDodge();

        // 후반 구간: 다른 행동(공격)이 이어받을 수 있고, 이동 입력이 있으면 바로 끝낸다
        if (IsRunning && CheckRecovery(_inFollowUp ? _activeProfile.Perfect.MoveCancelStart : _activeProfile.MoveCancelStart))
            EndDodge(canceledByMove: true);

        // 강화 상태에서 좌클릭이 들어왔고 대시 입력이 같이 오지 않았으면 강화 공격을 바로 시작한다
        if (!IsRunning && !request)
            TryStartEmpoweredAttack();

        if (!IsRunning)
        {
            if (!CanStartDodge(request))
                return;

            _dodgeBufferTimer = 0f;
            StartDodge();
            ApplyRollDistance();
        }

        // Motor(100)가 이 프레임에 이 속도로 움직인다 -> 시작한 프레임부터 이동
        // (전투 대시는 루트모션이 이동하므로 코드 속도는 쓰지 않는다)
        if (!IsCombatDodge && !_inFollowUp)
            ApplyPeaceSpeed();

        Tick();

        // 뒤 구르기: 구르는 동안 등을 돌리고 가다가, 후반에 처음 바라보던 쪽으로 다시 돌아선다 (구르기 클립은 앞으로 구르는 모션이라 먼저 뒤돌아서 쓴다)
        // (중간에 한 번에 돌리면 남은 루트모션이 처음 방향으로 되돌아가므로, 이동이 거의 끝나는 후반에 빠르게 돌아선다)
        if (_backRollReturnFacing.HasValue && IsRunning && !_perfectRoll && HasPassed(BackRollTurnStart))
        {
            Vector3 flat = Vector3.ProjectOnPlane(_backRollReturnFacing.Value, Vector3.up);

            if (flat.sqrMagnitude > 0.0001f)
            {
                Quaternion target = Quaternion.LookRotation(flat.normalized, Vector3.up);
                Motor.transform.rotation = Quaternion.RotateTowards(Motor.transform.rotation, target, BackRollTurnSpeed * PlayerTime.DeltaTime);

                if (Quaternion.Angle(Motor.transform.rotation, target) < 1f)
                    _backRollReturnFacing = null;
            }
            else
                _backRollReturnFacing = null;
        }

        // 게임필 큐: 진행도가 지난 것을 한 번씩 낸다
        FeelCue[] cues = _inFollowUp ? _activeProfile.Perfect.Cues : _activeProfile.Cues;
        FeelCue.PlayDue(cues, ref _cuesFiredMask, ActiveDuration > 0f ? Elapsed / ActiveDuration : 1f, PlayerState, _feelTargetProvider);
    }

    // 애니메이션 이벤트 OnFeel(이름)이 오면 PlayerAFeelEvents가 부른다. 진행 중인 대시의 이벤트 큐 중 이름이 같은 것을 낸다
    public void PlayFeelEvent(string eventName)
    {
        if (!IsRunning)
            return;

        FeelCue[] cues = _inFollowUp ? _activeProfile.Perfect.Cues : _activeProfile.Cues;
        FeelCue.PlayEvent(cues, eventName, PlayerState, _feelTargetProvider);
    }

    // 적의 공격이 들어왔을 때 PlayerAHurtbox가 부른다. 무적 구간이면 true(공격을 막았다).
    // 대시를 시작하고 판정 시간 안에 처음 막았을 때만 타이밍 대시 성공으로 기록하고 막는 순간의 연출을 낸다
    public bool TryEvade()
    {
        if (!IsInvincible)
            return false;

        if (!_inFollowUp && !_evadedHit)
        {
            // 타이밍 대시는 대시를 시작한 직후(판정 시간 안)에 공격이 닿아야 성공이다. 그 뒤에 닿으면 피하기만 하고 보상은 없다
            bool inWindow = Elapsed <= _activeProfile.Perfect.PerfectWindow;

            EvadeJudged?.Invoke(Elapsed, inWindow && _activeProfile.Perfect.Enabled);

            if (inWindow)
            {
                _evadedHit = true;

                if (_activeProfile.Perfect.Enabled)
                {
                    BeginPerfectRoll();
                    GameFeel.Play(PlayerState, _activeProfile.Perfect.EvadeFeel, target: _playerAim != null ? _playerAim.GetFeelTarget() : default);
                    SpawnFlash();
                    BeginWorldSlow();
                    BeginEmpower();
                }
            }
        }

        return true;
    }

    // 완벽 회피 구르기: 구르기 클립은 앞으로 구르며 몸을 180도 돌려 서는 모션이다.
    // 구르는 방향은 그대로 두고, 클립이 끝나면 (모델이 돌아선 방향과 몸을 맞춰) 구르기 전에 보던 쪽, 입력이 있었다면 굴러온 쪽을 바라보게 한다
    private void BeginPerfectRoll()
    {
        if (!IsCombatDodge || _inFollowUp)
            return;

        _perfectRoll = true;
        PushImpulse(DodgeDirection, Vector2.up, _activeProfile.Perfect.RollBoost, 0f);

        if (!_backRollReturnFacing.HasValue)
            _backRollReturnFacing = -Motor.Forward;
    }

    // 막은 순간 몸 중심에서 빛이 터진다. 이펙트는 월드 시간으로 재생되므로 슬로우 동안 천천히 퍼진다
    private void SpawnFlash()
    {
        PlayerADodgeStatData.PerfectDodgeProfile perfect = _activeProfile.Perfect;

        if (perfect.FlashEffect == null)
            return;

        GameObject flash = Instantiate(perfect.FlashEffect, Motor.Position + Vector3.up * perfect.FlashHeight, Motor.transform.rotation);
        flash.transform.localScale *= perfect.FlashScale;
        Destroy(flash, perfect.FlashLifetime);
    }

    // 타이밍 대시 성공 순간 월드(적, 총알)만 느리게 한다. 플레이어는 PlayerTime 예외로 정상 속도를 유지한다
    private void BeginWorldSlow()
    {
        PlayerADodgeStatData.PerfectDodgeProfile perfect = _activeProfile.Perfect;

        if (!perfect.UseWorldSlow || _worldSlowId != 0)
            return;

        _worldSlowId = GameFeel.HoldTime(PlayerState, perfect.WorldSlowScale, perfect.WorldSlowPriority);

        if (_worldSlowId == 0)
            return;

        PlayerTime.BeginExempt();
        _worldSlowTimer = perfect.WorldSlowDuration;
        _worldSlowBlendOut = perfect.WorldSlowBlendOut;
        _awaitStrikeHit = false;

        if (perfect.SlowVisual != null)
            _slowVisualId = GameFeel.HoldVisual(PlayerState, perfect.SlowVisual, _playerAim != null ? _playerAim.GetFeelTarget() : default);
    }

    // 슬로우 유지 시간은 실제 시간(unscaled)으로 센다. 일시정지 중에는 세지 않는다
    // 한 발이 터질 때마다 플레이어도 순간 느려졌다가(슈웅) 실제 시간으로 1로 돌아온다 (타다다당의 리듬)
    private void UpdateAccent()
    {
        if (_accentTimer <= 0f)
            return;

        PlayerADodgeStatData.PerfectDodgeProfile perfect = _activeProfile.Perfect;

        _accentTimer -= Time.unscaledDeltaTime;

        float t = perfect.StrikeAccentTime > 0f ? Mathf.Clamp01(1f - _accentTimer / perfect.StrikeAccentTime) : 1f;
        PlayerTime.Scale = _accentTimer > 0f ? Mathf.Lerp(perfect.StrikeAccentScale, 1f, t * t) : 1f;
    }

    private void UpdateWorldSlow()
    {
        UpdateAccent();

        if (_worldSlowId == 0 || GamePause.IsPaused)
            return;

        // 강화 공격을 시작했으면 시간이 아니라 명중으로 푼다 (명중이 없을 때만 최대 시간으로 푼다)
        if (_awaitStrikeHit)
        {
            _strikeSlowTimer -= Time.unscaledDeltaTime;

            if (_strikeSlowTimer <= 0f)
                EndWorldSlow(_worldSlowBlendOut);

            return;
        }

        _worldSlowTimer -= Time.unscaledDeltaTime;

        if (_worldSlowTimer <= 0f)
            EndWorldSlow(_worldSlowBlendOut);
    }

    // 강화 공격을 시작하는 순간: 월드를 더 느리게 하고 (적이 거의 멈춘다), 총알이 몇 발 터지면 슬로우를 푼다
    private void BeginStrikeSlow()
    {
        PlayerADodgeStatData.PerfectDodgeProfile perfect = _activeProfile.Perfect;

        if (_worldSlowId == 0 || _awaitStrikeHit)
            return;

        _strikeSlowId = GameFeel.HoldTime(PlayerState, perfect.StrikeWorldSlowScale, perfect.WorldSlowPriority + 1);
        _awaitStrikeHit = true;
        _strikeSlowTimer = perfect.StrikeSlowMaxTime;
        _strikeHits = 0;

        if (_fireForSlow == null)
            _fireForSlow = transform.root.GetComponentInChildren<PlayerAFire>(true);

        if (_fireForSlow != null)
        {
            _fireForSlow.ProjectileImpacted += OnStrikeImpact;
            _fireForSlow.AreaBursted += OnStrikeImpact;
        }
    }

    private void OnStrikeImpact(Vector3 point)
    {
        _accentTimer = _activeProfile.Perfect.StrikeAccentTime;
        _strikeHits++;

        if (_strikeHits >= _activeProfile.Perfect.StrikeSlowReleaseHits)
            EndWorldSlow(_worldSlowBlendOut);
    }

    private void EndWorldSlow(float blendOut)
    {
        if (_worldSlowId == 0)
            return;

        _accentTimer = 0f;
        PlayerTime.Scale = 1f;

        if (_strikeSlowId != 0)
        {
            GameFeel.ReleaseTime(_strikeSlowId, 0f);   // 기본 슬로우로 돌아갔다가 그것과 함께 풀린다
            _strikeSlowId = 0;
        }

        if (_slowVisualId != 0)
        {
            GameFeel.ReleaseVisual(_slowVisualId);
            _slowVisualId = 0;
        }

        if (_fireForSlow != null)
        {
            _fireForSlow.ProjectileImpacted -= OnStrikeImpact;
            _fireForSlow.AreaBursted -= OnStrikeImpact;
        }

        _awaitStrikeHit = false;

        GameFeel.ReleaseTime(_worldSlowId, blendOut);
        _worldSlowId = 0;
        PlayerTime.EndExempt();
    }

    // 소유권 획득이 마지막 조건이다 (성공하면 공격 등 낮은 우선순위 행동이 끊긴다)
    private bool CanStartDodge(bool request)
    {
        return request
            && _cooldownTimer <= 0f
            && _chain.CanStart()
            && (Motor.IsGrounded || _airDodgesUsed < PlayerAStat.Dodge.MaxAirDodges)
            && TryAcquire();
    }

    private void StartDodge()
    {
        if (!Motor.IsGrounded)
            _airDodgesUsed++;

        _chain.Begin();

        // 시작하는 순간의 전투 상태로 프로필을 고정한다
        IsCombatDodge = PlayerState.InCombat;
        _activeProfile = IsCombatDodge ? CombatProfile : PeaceProfile;
        _cuesFiredMask = 0;
        _evadedHit = false;
        _inFollowUp = false;
        _perfectRoll = false;

        // 입력이 없으면 바라보는 방향의 반대(뒤)로 물러난다. 평화 대시도 몸은 돌리지 않고 뒤로 간다
        bool backDash = !PlayerMove.HasMoveInput;
        Vector3 facingBefore = Motor.Forward;
        DodgeDirection = PlayerMove.GetActionDirection(backDash ? -Motor.Forward : Motor.Forward);
        _isBackRoll = backDash && IsCombatDodge;
        _backRollReturnFacing = _isBackRoll ? facingBefore : (Vector3?)null;
        ClassifyDirection(DodgeDirection);

        // 전투 대시: 4방향 모션이라 몸을 돌리지 않고, 이동은 클립의 루트모션이 맡는다.
        // 평화 대시: 대시 방향으로 몸을 돌리고(Rotation이 즉시 회전), 속도는 이 프레임의 ApplyPeaceSpeed가 정한다
        Run(IsCombatDodge
            ? PlayerAMoveControl.RootMotion(DodgeDirection, rotateBody: true)
            : PlayerAMoveControl.Code(DodgeDirection, rotateBody: !backDash));

        ApplyAddForce();

        // 애니메이션이 이 안에서 SetAnimationLength로 실제 길이를 알려 준다
        DodgeStarted?.Invoke();
        ResolveAnimationLength("대시");

        // 길이가 정해진 뒤에 계산해야 하므로 이벤트 이후에 둔다
        if (!IsCombatDodge)
            _peaceSpeedScale = CalculatePeaceSpeedScale();
    }

    // 대시가 시작될 때 한 번만 대시 방향(DodgeDirection)으로 더 밀어 준다
    private void ApplyAddForce()
    {
        if (!_activeProfile.UseAddForce)
            return;

        float scale = IsCombatDodge ? _activeProfile.RollDistanceScale : 1f;

        PushImpulse(DodgeDirection, Vector2.up, _activeProfile.AddForceStrength * scale, _activeProfile.AddForceCurveAngle);
    }

    private void EndDodge(bool canceledByMove = false)
    {
        // 무적 구간에서 공격을 막았으면 끝내지 않고 추가 모션으로 이어 간다
        if (!_inFollowUp && TryStartFollowUp())
            return;

        bool wasFollowUp = _inFollowUp;
        _inFollowUp = false;

        Finish();
        _chain.End();
        _cooldownTimer = _activeProfile.Cooldown;
        DodgeEnded?.Invoke();

        if (wasFollowUp)
            PerfectDodgeEnded?.Invoke();
        else if (canceledByMove)
            DodgeCanceledByMove?.Invoke();
    }

    // 대시가 끝날 때 강화 공격을 이어 간다. 강화 상태에서 좌클릭이 눌려 있었을 때만 (자동으로 이어지지 않는다).
    // 조건이 안 맞으면 false (대시를 평소처럼 끝낸다. 강화 상태는 시간이 다 될 때까지 남는다)
    private bool TryStartFollowUp()
    {
        PlayerADodgeStatData.PerfectDodgeProfile perfect = _activeProfile.Perfect;

        bool strike = CanUseStrikeSkill();

        if (!_empowered || _empowerClickTimer <= 0f || perfect == null || !perfect.Enabled || (!strike && string.IsNullOrEmpty(perfect.StateName)))
            return false;

        if (strike)
        {
            // 대시를 마무리하고 스킬에 넘긴다
            _backRollReturnFacing = null;
            Finish();
            _chain.End();
            _cooldownTimer = _activeProfile.Cooldown;
            DodgeEnded?.Invoke();
            StartEmpowerStrike();
            return true;
        }

        EndEmpower(true);

        // 소유권은 그대로 두고 시간/길이만 새로 시작한다
        BeginEmpoweredAttack();
        return true;
    }

    // 대시가 끝난 뒤(소유권이 비었을 때) 강화 상태에서 좌클릭이 눌려 있으면 강화 공격을 시작한다
    private void TryStartEmpoweredAttack()
    {
        PlayerADodgeStatData.PerfectDodgeProfile perfect = _activeProfile.Perfect;

        bool strike = CanUseStrikeSkill();

        if (!_empowered || _empowerClickTimer <= 0f || perfect == null || !perfect.Enabled || (!strike && string.IsNullOrEmpty(perfect.StateName)))
            return;

        if (strike)
        {
            StartEmpowerStrike();
            return;
        }

        if (!TryAcquire())
            return;

        EndEmpower(true);
        BeginEmpoweredAttack();
    }

    private bool CanUseStrikeSkill()
    {
        if (_empowerStrike == null)
            return false;

        if (_skill == null)
            _skill = transform.root.GetComponentInChildren<PlayerASkill>(true);

        return _skill != null;
    }

    // 강화 상태를 쓰고 스킬(공중 이동 사격 + 복귀)을 시전한다. 시전하지 못하면(예: 다른 스킬 시전 중) 강화 상태를 그대로 둔다
    private bool StartEmpowerStrike()
    {
        _backRollReturnFacing = null;
        if (!_skill.TryCast(_empowerStrike))
            return false;

        EndEmpower(true);
        EmpowerStrikeStarted?.Invoke();
        return true;
    }

    // 퍼펙트 모션을 강화 공격으로 재생한다. 몸은 공격 방향(락온, 카메라, 입력)으로 돌리고 이동은 모션의 루트모션이 맡는다
    private void BeginEmpoweredAttack()
    {
        _backRollReturnFacing = null;
        _evadedHit = false;
        _inFollowUp = true;
        _cuesFiredMask = 0;

        Vector3 direction = _playerAim != null
            ? _playerAim.GetAttackDirection(Motor.Forward)
            : PlayerMove.GetActionDirection(Motor.Forward);

        Run(PlayerAMoveControl.RootMotion(direction, rotateBody: true));

        PerfectDodgeStarted?.Invoke();
        ResolveAnimationLength("강화 공격");
    }

    // 타이밍 대시 성공: 강화 상태를 시작한다 (이미 강화 중이면 시간을 새로 채운다)
    private void BeginEmpower()
    {
        float duration = _activeProfile.Perfect.EmpowerDuration;

        _empowered = true;
        _empowerTimer = duration;
        _empowerClickTimer = 0f;
        EmpowerStarted?.Invoke(duration);
    }

    // 강화 상태를 끝낸다. used는 강화 공격을 써서 끝났는지 (false면 시간이 다 돼 사라진 것)
    private void EndEmpower(bool used)
    {
        if (!_empowered)
            return;

        _empowered = false;
        _empowerTimer = 0f;
        _empowerClickTimer = 0f;

        if (used)
            BeginStrikeSlow();

        EmpowerEnded?.Invoke(used);
    }

    // 강화 시간은 플레이어 시간으로 센다 (월드 슬로우 중에도 실제 시간으로 흐른다).
    // 눌러 둔 좌클릭은 대시가 도는 동안 기억하고, 대시가 아닐 때만 줄어든다
    private void UpdateEmpower()
    {
        if (!_empowered || GamePause.IsPaused)
            return;

        float dt = PlayerTime.DeltaTime;

        if (!IsRunning)
            _empowerClickTimer = Mathf.Max(0f, _empowerClickTimer - dt);

        _empowerTimer -= dt;

        if (_empowerTimer <= 0f)
            EndEmpower(false);
    }

    // 다른 행동(공격, 이후 스킬 등)이 대시를 끊고 소유권을 가져갔을 때
    protected override void OnInterrupted()
    {
        _inFollowUp = false;
        _evadedHit = false;

        // 대시로 밀던 힘이 다음 행동으로 이어지지 않게 지운다 (다음 행동은 자기 힘을 새로 준다)
        Motor.ClearImpulse();
        Motor.RootMotionScale = 1f;

        _chain.End();
        _cooldownTimer = _activeProfile.Cooldown;
        DodgeEnded?.Invoke();
    }

    // 대시 직전 몸이 향하던 방향(Rotation은 이 뒤에 실행된다)과 비교해 방향을 분류한다
    private void ClassifyDirection(Vector3 direction)
    {
        Vector3 facing = Vector3.ProjectOnPlane(Motor.Forward, Vector3.up).normalized;

        float signedAngle = Vector3.SignedAngle(facing, direction, Vector3.up);
        float absAngle = Mathf.Abs(signedAngle);

        IsForwardDodge = absAngle <= PlayerAStat.Dodge.ForwardAngle;

        if (absAngle <= FrontAngle)
            LocalDodgeDirection = Vector2.up;
        else if (absAngle >= BackAngle)
            LocalDodgeDirection = Vector2.down;
        else
            LocalDodgeDirection = signedAngle > 0f ? Vector2.right : Vector2.left;
    }

    private void ApplyPeaceSpeed()
    {
        float t = Mathf.Clamp01(Elapsed / ActiveDuration);
        float shape = Mathf.Max(0f, PeaceProfile.SpeedCurve.Evaluate(t));

        PlayerMove.SetControlSpeed(_peaceSpeedScale * shape);
    }

    // 커브 모양을 유지하면서 총 이동 거리가 distance가 되도록 속도 환산 계수를 구한다
    private float CalculatePeaceSpeedScale()
    {
        float sum = 0f;

        for (int i = 0; i < CurveSamples; i++)
            sum += Mathf.Max(0f, PeaceProfile.SpeedCurve.Evaluate((i + 0.5f) / CurveSamples));

        float average = sum / CurveSamples;

        if (average < 0.0001f)
            return 0f;

        return PeaceProfile.Distance / ActiveDuration / average;
    }
}
