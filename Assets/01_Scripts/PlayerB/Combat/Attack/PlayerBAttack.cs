using UnityEngine;

// 좌클릭 일반 공격 (최대 3타 콤보)
// 사용권·잠금·시간·끊김 규칙은 PlayerBAction, 조각 재생·판정·연출·이동은 PlayerBPiecePlayer가 맡는다
//
// 여기서는 콤보 규칙만 정한다
// 1. 언제 다음 조각으로 넘길까: 조각 끝(ClipEnd)에 닿으면
// 2. 언제 다음 타로 넘길까: 마지막 조각의 NextInputStart가 지났고 예약 입력이 있으면 (예약은 1개만)
// 3. 언제 끝낼까: 마지막 조각 끝, 또는 후반 구간에서 이동·점프하면
// 4. 언제 1타로 돌아갈까: 3타가 끝나면, 끝나고 ComboResetTime이 지나면, 다른 행동에 끊기면
// 5. 어느 쪽으로 칠까: 휠 고정 대상이 있으면 그 적(거리 상관없이). 없으면 사거리(AutoAimRange) 안 가장 가까운 적
//    콤보 중엔 그 적을 유지, 없으면 앞으로 허공 공격
//    자동 조준은 자동 조준에서 빠진 적(페이즈 전환 중 무적 보스)을 건너뛰고, 자동 조준 전용 대상(Lusif 양초)도 본다
// 6. 공격 속도: 타를 시작할 때 공통 배율(CommonStat.AttackSpeed, 증강)을 읽어 그 타의 모든 조각에 쓴다
//    모션·판정 구간·다음 타 입력 지점이 같이 빨라진다 (일반 3타만. 이동·회피·스킬은 그대로)
// 7. 극한 회피 유효 시간 중 좌클릭: 1타 대신 강화 공격을 맡긴다 (PlayerBPerfectDodge). 끝나면 다음 좌클릭은 2타
// 8. 패링 구간 중 좌클릭: 하던 타를 끊고 패링 모션을 콤보의 한 타로 재생한다 (PlayerBParry). 극한 회피보다 먼저 본다
// 9. 높이: UseHeight 조각(3타 뛰어오르기·내려찍기)은 PlayerBPieceHeight가 타를 시작한 땅 기준으로 높이를 정한다
[DefaultExecutionOrder(PlayerBExecutionOrder.Attack)]
public class PlayerBAttack : PlayerBAction
{
    private const float ReturnBlendTime = 0.15f; // 공격이 끝나고 이동 모션으로 돌아갈 때 섞는 시간(초)

    [Header("Attack")]
    [SerializeField] private PlayerBComboData _combo;
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBAnimator _animator;
    [SerializeField] private PlayerBSwordHitbox _hitbox; // 칼 판정. 비어 있으면 휘두르기만 하고 피해는 주지 않는다
    [SerializeField] private PlayerBLockOn _lockOn;      // 휠 고정. 비어 있으면 자동 조준만 쓴다
    [SerializeField] private PlayerBPerfectDodge _perfect; // 극한 회피. 비어 있으면 같은 오브젝트에서 찾고, 없으면 강화 공격 없음
    [SerializeField] private PlayerBParry _parry;          // 일반 공격 패링. 비어 있으면 같은 오브젝트에서 찾고, 없으면 패링 없음

    private PlayerBPiecePlayer _pieces;  // 조각 재생 도우미
    private PlayerBPieceHeight _height;  // 조각 높이(UseHeight) 도우미 (3타 뛰어오르기)
    private bool _attackRequested;       // 이번 프레임에 좌클릭이 눌렸나
    private bool _bufferedInput;         // 예약된 다음 타 입력이 있나 (1개만)
    private bool _recovering;            // 후반 구간에 들어섰나
    private bool _isParry;               // 지금 타가 패링 모션인가
    private int _activeStep = -1;        // 진행 중인 타 번호 (0 = 1타, -1 = 공격 중 아님)
    private int _pieceIndex;             // 진행 중인 타 안에서 몇 번째 조각인가
    private int _nextStep;               // 다음에 시작할 타 번호
    private float _speedScale = 1f;      // 이번 타의 공격 속도 배율 (타 시작 때 정한다)
    private float _comboResetTimer;      // 0이 되면 1타로 돌아간다
    private ITargetable _aimTarget;      // 이번 콤보에서 노리는 적 (null = 허공 공격)

    // 휠 고정 없이 공격 중에 자동 조준으로 노리는 적 (화면 락온 표식이 "자동 락온"으로 보여 준다). 공격 중이 아니면 null
    public event System.Action AttackStarted;

    public ITargetable AutoAimTarget => IsRunning && (_lockOn == null || !_lockOn.HasTarget) ? _aimTarget : null;

    protected override PlayerBActionType OwnedAction => PlayerBActionType.Attack;

    // 진행 중인 타의 모션. 패링이면 패링 모션 (콤보 번호 _activeStep은 그대로 센다)
    private PlayerBAttackStep CurrentStep
    {
        get
        {
            if (_isParry) return _parry.Data.Motion;
            return _combo.Steps[_activeStep];
        }
    }

    // ---------------- Unity 함수 ---------------------------------------------------

    protected override void Awake()
    {
        base.Awake();

        if (!enabled) return;

        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();
        if (_hitbox == null) _hitbox = GetComponent<PlayerBSwordHitbox>();
        if (_lockOn == null) _lockOn = GetComponent<PlayerBLockOn>();
        if (_perfect == null) _perfect = GetComponent<PlayerBPerfectDodge>();
        if (_parry == null) _parry = GetComponent<PlayerBParry>();

        if (_hitbox == null)
        {
            Debug.LogWarning("PlayerBAttack에 칼 판정(PlayerBSwordHitbox)이 없어 피해를 주지 않습니다.", this);
        }

        if (_motor == null || _animator == null || _combo == null || !_combo.IsValid())
        {
            Debug.LogError("PlayerBAttack에 Motor, Animator, 콤보 데이터(1타 이상, 조각마다 Clip)를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _pieces = new PlayerBPiecePlayer(_motor, _animator, _hitbox) { LaunchWaves = true }; // 3타 부채꼴 검기
        _height = new PlayerBPieceHeight(transform, _motor);
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
        {
            InputHandler.AttackPressed += HandleAttackPressed;
        }

        if (_hitbox != null)
        {
            _hitbox.Hit += HandleHit;
        }
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
        {
            InputHandler.AttackPressed -= HandleAttackPressed;
        }

        if (_hitbox != null)
        {
            _hitbox.Hit -= HandleHit;
        }

        base.OnDisable();

        _attackRequested = false;
        _bufferedInput = false;
        _recovering = false;
        _isParry = false;
        _activeStep = -1;
        _nextStep = 0;
        _aimTarget = null;

        if (_pieces != null)
        {
            _pieces.Stop();
            _height.Stop();
        }
    }

    private void Update()
    {
        bool request = _attackRequested;
        _attackRequested = false;

        if (IsRunning)
        {
            UpdateAttacking(request);
            return;
        }

        // 쉬는 중: 콤보 유지 시간이 지나면 1타로
        if (_nextStep > 0)
        {
            _comboResetTimer -= PlayerTime.DeltaTime;

            if (_comboResetTimer <= 0f) _nextStep = 0;
        }

        if (!request) return;
        if (!_motor.IsGroundedStable) return; // 공중 좌클릭은 PlayerBPlunge(급강하 베기)가 맡는다

        // 패링 구간이면 이 좌클릭은 패링이다 (이번 타 = 다음에 칠 타)
        if (_parry != null && _parry.IsReady)
        {
            StartParry(_nextStep);
            return;
        }

        // 극한 회피 유효 시간이면 이 좌클릭은 강화 공격이 가져간다 (회피 중에 눌러도 기억했다가 낸다)
        if (_perfect != null && _perfect.TryTakeAttack()) return;

        StartStep(_nextStep);
    }

    // ---------------- 공격 진행 ---------------------------------------------------

    private void UpdateAttacking(bool request)
    {
        // 패링 구간이면 하던 타를 끊고 패링한다 (이번 타 = 하던 타의 다음 타, 3타였으면 1타)
        if (request && _parry != null && _parry.IsReady)
        {
            int parryStep = _activeStep + 1;
            if (parryStep >= _combo.Steps.Length) parryStep = 0;

            StartParry(parryStep);
            return;
        }

        if (request) _bufferedInput = true;

        Tick();
        float progress = _pieces.Tick(Elapsed);

        PlayerBAttackStep step = CurrentStep;
        _height.Tick(step.Pieces[_pieceIndex], progress);
        bool isLastPiece = _pieceIndex == step.Pieces.Length - 1;

        // 1. 마지막 조각이 아니면: 끝에 닿았을 때 다음 조각으로
        if (!isLastPiece)
        {
            if (_pieces.IsAtEnd) PlayPiece(_pieceIndex + 1);
            return;
        }

        // 2. 예약 입력 + 다음 타 있음 + 넘어갈 수 있는 지점 → 다음 타
        bool hasNextStep = _activeStep + 1 < _combo.Steps.Length;

        if (_bufferedInput && hasNextStep && progress >= step.NextInputStart)
        {
            StartStep(_activeStep + 1);
            return;
        }

        // 3. 후반 구간에 들어서면 한 번만: 끊기 허용, 이동·점프 잠금 해제
        if (!_recovering && progress >= step.RecoveryStart)
        {
            _recovering = true;
            EnterRecovery();
        }

        // 4. 후반 구간에서 이동하거나 점프해서 땅을 떠나면 바로 끝낸다
        if (_recovering && (PlayerMove.HasMoveInput || !_motor.IsGroundedStable))
        {
            EndAttack();
            return;
        }

        // 5. 끝 지점: 끝낸다. 예약 입력이 남아 있으면 다음 타(3타 뒤면 1타)를 바로 시작
        if (_pieces.IsAtEnd)
        {
            bool startAgain = _bufferedInput;
            EndAttack();

            if (startAgain) StartStep(_nextStep);
        }
    }

    // 한 타를 시작한다
    private void StartStep(int stepIndex)
    {
        if (!TryAcquire()) return; // 사용권을 못 얻으면(회피 중 등) 입력을 버린다

        _activeStep = stepIndex;
        _nextStep = stepIndex;
        _bufferedInput = false;
        _recovering = false;
        _isParry = false;

        _speedScale = CommonStatManager.Get(CommonStat.AttackSpeed);

        AimAtTarget(stepIndex);
        Run();         // 시간 0, 이동·점프 잠금
        _height.BeginStep();
        PlayPiece(0);
        AttackStarted?.Invoke();
    }

    // 패링 모션을 콤보의 stepIndex 타로 시작한다. 끝나면 다음 좌클릭은 stepIndex + 1 타
    // 사용권을 못 얻으면(회피·스킬·피격 중) 구간을 그대로 두어 교체 패링에 쓸 수 있게 한다
    private void StartParry(int stepIndex)
    {
        if (!TryAcquire()) return;

        if (!_parry.Begin(out ParrySignal signal))
        {
            // 구간이 막 닫혔다: 사용권만 얻은 상태가 되지 않게 평소 공격으로 처리한다
            if (IsRunning) _bufferedInput = true;
            else StartStep(stepIndex);
            return;
        }

        _activeStep = stepIndex;
        _nextStep = stepIndex;
        _bufferedInput = false;
        _recovering = false;
        _isParry = true;
        _speedScale = 1f; // 패링 모션은 공속 증강을 받지 않는다 (A와 같다)

        // 공격한 적을 이번 콤보의 대상으로 삼는다 (다음 타도 그 적을 친다)
        ITargetable attacker = null;
        if (signal.Source != null) attacker = signal.Source.GetComponentInParent<ITargetable>();

        if (attacker != null) _aimTarget = attacker;

        if (_parry.Data.FaceAttacker && signal.Source != null)
        {
            TurnTo(signal.Source.transform.position - transform.position);
        }

        Run();
        _height.BeginStep();
        PlayPiece(0);
    }

    private void PlayPiece(int pieceIndex)
    {
        _pieceIndex = pieceIndex;
        _pieces.DamageScale = CommonStatManager.Get(CommonStat.BasicAttackPower); // 기본 공격 피해 증강 (칼 판정은 스킬과 같이 쓰므로 여기서 정한다)
        _pieces.Play(CurrentStep.Pieces[pieceIndex], Elapsed, _speedScale);
        _height.StartPiece(CurrentStep.Pieces[pieceIndex]);
    }

    // 스스로 끝낼 때 (끝 지점, 후반 구간 이동·점프)
    private void EndAttack()
    {
        // 다음에 시작할 타. 3타였으면 1타로
        _nextStep = _activeStep + 1 < _combo.Steps.Length ? _activeStep + 1 : 0;
        _comboResetTimer = _combo.ComboResetTime;

        _activeStep = -1;
        _bufferedInput = false;
        _recovering = false;
        _isParry = false;

        Finish();      // 사용권 반납, 잠금 해제
        _pieces.Stop(); // 칼 판정·루트모션 끄기
        _height.Stop(); // 중력 되돌리기
        _animator.PlayLocomotion(ReturnBlendTime);
    }

    // 다른 행동(회피 등)이 사용권을 가져갔을 때
    // 기획서: 끊기면 1타로 돌아가고, 아직 안 맞은 타격은 취소한다
    // 애니메이션은 새 행동이 자기 모션을 재생하므로 건드리지 않는다
    protected override void OnInterrupted()
    {
        _activeStep = -1;
        _nextStep = 0;
        _bufferedInput = false;
        _recovering = false;
        _isParry = false;
        _aimTarget = null;
        _pieces.Stop();
        _height.Stop();
    }

    // 공격 방향을 정한다 (공격 입력으로 시작할 때만 불린다 → 입력 없이 저절로 치지 않는다)
    // 1. 휠 고정 대상이 있으면 그 적 (사거리 밖이어도 그쪽으로 돈다)
    // 2. 2·3타이고 노리던 적이 아직 살아 있고 사거리 안이면 그 적을 유지한다
    // 3. 아니면 사거리 안의 가장 가까운 적을 새로 찾는다
    // 4. 적이 있으면 그쪽으로 돌고, 없으면 이동 입력 방향(입력이 없으면 지금 앞)으로 허공 공격
    private void AimAtTarget(int stepIndex)
    {
        Vector3 position = transform.position;
        bool keepTarget = stepIndex > 0 && PlayerBTargetFinder.IsInRange(_aimTarget, position, _combo.AutoAimRange, autoAim: true);

        if (_lockOn != null && _lockOn.HasTarget)
        {
            _aimTarget = _lockOn.Current;
        }
        else if (!keepTarget)
        {
            _aimTarget = PlayerBTargetFinder.FindNearest(position, _combo.AutoAimRange, autoAim: true);
        }

        if (_aimTarget == null)
        {
            TurnToInputDirection();
            return;
        }

        // 자동 조준 대상도 화면 락온 표식(안쪽 원)으로 보여 준다. 표식이 아직 없으면 만든다
        UI.LockOnMarkerView.Ensure();

        TurnTo(_aimTarget.AimPosition - position);
    }

    // ---------------- 다른 행동이 부르는 함수 -------------------------------------------

    // 다음 좌클릭에 시작할 타를 정한다 (급강하 베기 착지 뒤 2타로 잇기). 콤보 유지 시간도 새로 센다
    // 공격 중이면 무시한다
    public void ContinueFrom(int stepIndex)
    {
        if (IsRunning) return;

        _nextStep = Mathf.Clamp(stepIndex, 0, _combo.Steps.Length - 1);
        _comboResetTimer = _combo.ComboResetTime;
    }

    // ---------------- 이벤트 ---------------------------------------------------------

    private void HandleAttackPressed()
    {
        _attackRequested = true;
    }

    // 칼이 적을 맞혔을 때: 지금 구간의 타격 연출은 조각 재생 도우미가 낸다
    private void HandleHit(DamageInfo info)
    {
        if (!IsRunning) return;

        _pieces.HandleHit(info);
    }

    // ---------------- 에디터 표시 ---------------------------------------------------

    // 선택했을 때 Scene 뷰에 자동 조준 사거리를 노란 원으로 보여준다
    private void OnDrawGizmosSelected()
    {
        if (_combo == null) return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, _combo.AutoAimRange);
    }
}
