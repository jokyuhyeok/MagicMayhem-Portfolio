using System;
using System.Collections.Generic;
using UnityEngine;

// 좌클릭 콤보 공격. 땅(정지/이동)과 공중에서 서로 다른 콤보 세트를 쓴다.
// 소유권, 이동 제어, 길이, 경과 시간, 끊김 처리는 PlayerAAction이 맡는다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Attack)]
public class PlayerAAttack : PlayerAAction
{
    private enum ComboSet
    {
        Normal, // 정지 상태 콤보
        Move,   // 이동 입력을 누른 채 시작한 콤보
        Air,    // 공중 콤보
        Counter // 패링 교체 반격 (한 타)
    }

    // 콤보 데이터(스텝 목록)는 ScriptableObject로 분리되어 있다. 새로 만들려면 Create > PlayerA > Combo Data
    [Header("Combo Data")]
    [Tooltip("정지 상태에서 시작하는 기본 콤보 (필수)")]
    [SerializeField] private PlayerAComboData _normalCombo;
    [Tooltip("이동 입력을 누른 채 시작하는 콤보. 비어 있으면 기본 콤보를 쓴다. 한 번 시작한 콤보는 한 바퀴가 끝날 때까지 같은 세트로 이어지고, 다시 처음부터 돌 때 지금 이동 입력으로 세트를 다시 정한다")]
    [SerializeField] private PlayerAComboData _moveCombo;
    [Tooltip("켜면 공격 중 이동(루트모션, 추가 이동)이 이동 입력(WASD) 방향을 따른다. 몸은 그대로 공격 방향(타겟/카메라)을 보고, 움직이는 방향만 입력 쪽이 된다. 입력이 없으면 각 타에 정해진 방향으로 움직인다")]
    [SerializeField] private bool _moveFollowsInput = true;
    [Tooltip("공격 중 이동 입력이 있을 때 추가 이동(밀려나는 방향)이 입력 방향으로 틀어지는 속도(도/초). 타겟 주위를 도는 중이어도 입력이 있으면 입력 방향으로 틀어진다. 클수록 바로 꺾인다")]
    [SerializeField, Min(0f)] private float _inputSteerSpeed = 720f;
    [Tooltip("공격 방향과 궤도 이동 중심을 정해 주는 곳. 비어 있으면 입력/정면 방향을 쓰고 타겟팅은 꺼진다")]
    [SerializeField] private PlayerAAim _playerAim;
    [Tooltip("공중(점프, 낙하 중)에서 시작하는 콤보. 비어 있으면 공중 공격이 없다. 마지막 타 뒤에는 처음으로 돌아가지 않는다")]
    [SerializeField] private PlayerAComboData _airCombo;
    [Tooltip("교체 패링(패링 구간에 교체해 등장) 뒤에 나가는 반격 한 타. 기본은 뒤로 빠지며 쏘는 AirAttack2 (attack_AvoidBackCombo)")]
    [SerializeField]
    private AttackStep _counterStep = new AttackStep
    {
        StateName = "AirAttack2",
        CrossFade = 0.1f,
        MoveCancelStart = 0.8f,
        ApplyGravity = true,
        UseAddForce = true,
        AddForceDirection = new Vector2(0f, -1f),
        AddForceStrength = 45f
    };

    // 타가 시작될 때 (콤보 인덱스). 이어지는 타도 매번 호출된다
    public event Action<int> AttackStarted;
    // 다음 타 없이 공격이 끝났을 때만 (대시로 끊기면 호출되지 않는다)
    public event Action AttackEnded;

    private ComboSet _activeSet;    // 진행 중인 콤보 세트
    private ComboSet _comboSet;     // 다음에 이어질 콤보 세트 (세트가 바뀌면 0콤보부터)
    private int _activeStep = -1;   // 진행 중인 타 (-1이면 공격 중 아님)
    private int _comboIndex;        // 다음에 시작할 타
    private float _comboResetTimer;
    private bool _keepSetOnResume;  // 대시 등에 끊긴 직후: 다시 시작할 때 이전 콤보 세트와 순서를 이어 간다
    [Tooltip("좌클릭을 이 시간(초) 넘게 누르고 있어야 '꾹 누름(자동 연타)'으로 본다. 짧게 눌렀다 뗀 클릭은 한 번의 공격만 낸다 (한 번 눌렀는데 다음 타가 이어서 나가는 것을 막는다)")]
    [SerializeField, Min(0f)] private float _holdRepeatDelay = 0.3f;
    private const float InputBufferTime = 0.2f;  // 다른 행동(회피 등)에 막힌 공격 입력을 기억해 두는 시간
    private bool _attackRequested;
    private bool _counterRequested;
    private AttackStep[] _counterSteps;
    private float _holdTime;  // 좌클릭을 누르고 있는 시간 (실제 시간)
    private float _attackBufferTimer;
    private bool _bufferedInput;
    private PlayerAMotor.OrbitCenterProvider _orbitCenterProvider;  // 궤도 이동 중심 (할당을 피하려고 한 번만 만든다)
    private ulong _cuesFiredMask;  // 이번 타에서 이미 낸 게임필 큐
    private Func<FeelTarget> _feelTargetProvider;  // 타겟 기준 연출이 쓸 기준 (큐가 발동할 때만 구한다)

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Attack;
    protected override float EndNormalizedTime => ActiveSteps[_activeStep].EndNormalizedTime;

    private bool HasMoveSet => HasSteps(_moveCombo);
    private bool HasAirSet => HasSteps(_airCombo);

    // 진행 중인 콤보의 스텝 배열
    private AttackStep[] ActiveSteps => GetSteps(_activeSet);

    public string GetStateName(int stepIndex) => ActiveSteps[stepIndex].StateName;
    public float GetCrossFade(int stepIndex) => ActiveSteps[stepIndex].CrossFade;

    // 진행 중인 콤보의 이 타가 시작할 때 앞으로 밀려나는지 (돌진 사운드용)
    public bool UsesAddForce(int stepIndex) => ActiveSteps[stepIndex].UseAddForce;

    // 모든 콤보 세트에 쓰인 상태 이름 (Animator Controller 검사용)
    public IEnumerable<string> GetAllStateNames()
    {
        foreach (PlayerAComboData combo in new[] { _normalCombo, _moveCombo, _airCombo })
        {
            if (!HasSteps(combo))
                continue;

            foreach (AttackStep step in combo.Steps)
                yield return step.StateName;
        }

        if (_counterStep != null)
            yield return _counterStep.StateName;
    }

    protected override void Awake()
    {
        base.Awake();

        if (!enabled)
            return;

        _counterSteps = new[] { _counterStep };

        if (_playerAim == null)
            Debug.LogWarning("PlayerAAttack에 PlayerAAim이 연결되지 않아 타겟 방향 공격과 궤도 이동이 꺼집니다.", this);

        if (_playerAim != null)
        {
            _orbitCenterProvider = _playerAim.TryGetOrbitCenter;
            _feelTargetProvider = _playerAim.GetFeelTarget;
        }

        if (!HasSteps(_normalCombo))
        {
            Debug.LogError("PlayerAAttack에 기본 콤보 데이터(Normal Combo)와 스텝이 없습니다.", this);
            enabled = false;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
            InputHandler.AttackPressed += RequestAttack;
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
            InputHandler.AttackPressed -= RequestAttack;

        base.OnDisable();

        _activeStep = -1;
        _comboIndex = 0;
        _attackRequested = false;
        _attackBufferTimer = 0f;
        _bufferedInput = false;
        _holdTime = 0f;
    }

    private void RequestAttack() => _attackRequested = true;

    // 반격 공격을 요청한다 (패링 타이밍 교체로 등장한 캐릭터가 도착한 직후). 콤보를 처음부터 시작한다.
    // 소유권을 얻을 수 있는 다음 Update에 시작하고, 얻지 못하면 일반 공격 입력처럼 버려진다
    public void RequestCounterAttack()
    {
        _keepSetOnResume = false;
        _counterRequested = true;
    }

    private static bool HasSteps(PlayerAComboData combo) => combo != null && combo.Steps != null && combo.Steps.Length > 0;

    private AttackStep[] GetSteps(ComboSet set)
    {
        switch (set)
        {
            case ComboSet.Move: return _moveCombo.Steps;
            case ComboSet.Air: return _airCombo.Steps;
            case ComboSet.Counter: return _counterSteps;
            default: return _normalCombo.Steps;
        }
    }

    private void Update()
    {
        // 꾹 누르고 있으면(_holdRepeatDelay 이상) 계속 공격 입력으로 본다 (연타와 같다). 짧은 클릭은 한 번만 친다.
        // 새 콤보를 시작하는 건 땅에서만 이어 간다 (공중 정지 콤보를 무한 반복하지 못하게)
        bool pressed = InputHandler != null && InputHandler.IsAttackHeld;
        _holdTime = pressed ? _holdTime + Time.unscaledDeltaTime : 0f;
        bool held = pressed && _holdTime >= _holdRepeatDelay;
        bool request = _attackRequested;
        _attackRequested = false;

        if (IsRunning)
        {
            UpdateAttacking(request || held);
            return;
        }

        // 교체 패링 반격: 소유권을 얻을 수 있는 지금 바로 한 타를 시작한다 (끝나면 일반 콤보로 돌아간다)
        if (_counterRequested)
        {
            _counterRequested = false;
            _comboSet = ComboSet.Counter;
            _comboIndex = 0;
            _attackBufferTimer = 0f;
            StartStep(0, ComboSet.Counter);
            return;
        }

        request |= held && Motor.IsGrounded;

        if (_comboIndex > 0)
        {
            _comboResetTimer -= Time.deltaTime;

            if (_comboResetTimer <= 0f)
            {
                _comboIndex = 0;
                _keepSetOnResume = false;
            }
        }

        // 입력 버퍼: 회피 후반 등으로 시작하지 못한 입력을 잠깐 기억했다가 조건이 되면 바로 시작한다
        if (request)
            _attackBufferTimer = InputBufferTime;
        else
            _attackBufferTimer -= Time.deltaTime;

        if (_attackBufferTimer <= 0f)
            return;

        // 끊긴 콤보를 유지하는 동안은 이전 세트로 이어 간다 (이동 입력 때문에 세트가 바뀌어 처음으로 돌아가지 않게)
        if (_keepSetOnResume && _comboIndex > 0 && CanKeepSet(_comboSet))
            BeginCombo(_comboSet);
        else if (Motor.IsGrounded)
            BeginCombo(HasMoveSet && PlayerMove.HasMoveInput ? ComboSet.Move : ComboSet.Normal);
        else if (HasAirSet)
            BeginCombo(ComboSet.Air);

        if (IsRunning)
            _attackBufferTimer = 0f;
    }

    // 이전 세트를 지금 상태에서 그대로 이어 갈 수 있는지 (땅 콤보는 땅에서, 공중 콤보는 공중에서)
    private bool CanKeepSet(ComboSet set)
    {
        return set == ComboSet.Air
            ? !Motor.IsGrounded && HasAirSet
            : Motor.IsGrounded;
    }

    // 지난 콤보와 세트가 다르면 0콤보부터 시작한다.
    // 세트와 순서는 StartStep이 소유권을 얻은 뒤에만 바꾼다. 여기서 먼저 바꾸면, 피격 중(넉백으로 잠깐 공중 판정)에
    // 눌린 입력처럼 시작하지 못한 요청이 이어 갈 콤보 순서를 지운다
    private void BeginCombo(ComboSet set)
    {
        StartStep(set == _comboSet ? _comboIndex : 0, set);
    }

    // 애니메이션 이벤트 OnFeel(이름)이 오면 PlayerAFeelEvents가 부른다. 진행 중인 타의 이벤트 큐 중 이름이 같은 것을 낸다
    public void PlayFeelEvent(string eventName)
    {
        if (!IsRunning || _activeStep < 0)
            return;

        FeelCue.PlayEvent(ActiveSteps[_activeStep].Cues, eventName, PlayerState, _feelTargetProvider);
    }

    // 제자리 타에서 공격 방향으로 몸을 돌리는 속도(도/초)
    private const float StandTurnSpeed = 720f;
    private bool _standStill;

    private void UpdateAttacking(bool request)
    {
        // 공중에 멈춰 있는 타 중에 착지하면 바로 끊고 이동 모션으로 돌아간다.
        // 떨어지면서 치는 타(applyGravity)는 착지해도 모션을 끝까지 이어 간다
        if (_activeSet == ComboSet.Air && !ActiveSteps[_activeStep].ApplyGravity && Motor.IsGrounded)
        {
            EndAttack();
            return;
        }

        // 입력 버퍼링: 언제 눌렀든 저장해 두었다가 이어질 수 있는 시점에 소비한다
        if (request)
            _bufferedInput = true;

        AttackStep step = ActiveSteps[_activeStep];
        Tick();

        // 몸이 보는 방향을 총알이 나가는 쪽(락온 타겟, 없으면 십자선)으로 계속 맞춘다.
        // 실제 회전은 PlayerARotation이 이동 제어(Facing, TurnSpeed)대로 한다: 제자리 타는 부드럽게, 이동/공중 타는 즉시
        if (TryGetBodyFacing(step, out Vector3 followDir))
            PlayerMove.SetFacing(followDir);

        // 공격 중에 누른 이동 입력도 따라가게: 진행 중인 추가 이동(타겟 주위 돌기 포함)의 방향을 입력 쪽으로 틀어 준다
        if (_moveFollowsInput && step.UseAddForce && PlayerMove.HasMoveInput)
            Motor.SteerImpulse(PlayerMove.InputDirection, _inputSteerSpeed * PlayerTime.DeltaTime);

        // 게임필 큐: 진행도가 지난 것을 한 번씩 낸다 (콤보로 이어지거나 끝나는 판정보다 먼저 확인한다)
        FeelCue.PlayDue(step.Cues, ref _cuesFiredMask, ActiveDuration > 0f ? Elapsed / ActiveDuration : 1f, PlayerState, _feelTargetProvider);

        bool isLast = _activeStep == ActiveSteps.Length - 1;
        bool finished = HasPassed(1f);

        if (_bufferedInput)
        {
            // 마지막 타는 LoopStart 이후부터 처음(0콤보)으로 돌아갈 수 있다 (기본 1 = 끝난 뒤).
            // 공중 콤보는 마지막 타 뒤에 처음으로 돌아가지 않는다 (공중 정지를 무한히 반복하지 못하게)
            bool canChain = isLast
                ? HasPassed(step.LoopStart) && _activeSet != ComboSet.Air
                : HasPassed(step.NextInputStart);

            if (canChain)
            {
                // 한 바퀴를 돌아 처음으로 돌아갈 때는 세트를 지금 입력으로 다시 정한다
                // (이동 콤보는 처음 한 번만 적용되고, 이동 입력이 없으면 기본 콤보로 돌아온다)
                if (isLast)
                    StartStep(0, ResolveSetAtLoop());
                else
                    StartStep(_activeStep + 1, _activeSet);

                return;
            }
        }

        // 후반 구간: 이동 입력이 있으면 끝까지 기다리지 않고 바로 이동으로 이어간다
        bool moveCancel = CheckRecovery(step.MoveCancelStart);

        if (finished || moveCancel)
            EndAttack();
    }

    // 몸이 봐야 할 수평 방향(총알이 나가는 쪽)에 이 타의 방향 오프셋을 더한 값. 구하지 못하면 false
    private bool TryGetBodyFacing(AttackStep step, out Vector3 direction)
    {
        direction = Vector3.zero;

        if (_playerAim == null || !_playerAim.TryGetFacingDirection(Motor.Position, out Vector3 aimDirection))
            return false;

        direction = ApplyFacingOffset(aimDirection, step);
        return true;
    }

    private static Vector3 ApplyFacingOffset(Vector3 direction, AttackStep step)
    {
        return Mathf.Approximately(step.FacingOffset, 0f)
            ? direction
            : Quaternion.AngleAxis(step.FacingOffset, Vector3.up) * direction;
    }

    // 콤보 한 바퀴가 끝나고 처음부터 다시 시작할 때 쓸 세트.
    // 땅에서는 지금 이동 입력이 있으면 이동 콤보, 없으면 기본 콤보. 공중이면 그대로
    private ComboSet ResolveSetAtLoop()
    {
        if (!Motor.IsGrounded)
            return _activeSet;

        return HasMoveSet && PlayerMove.HasMoveInput ? ComboSet.Move : ComboSet.Normal;
    }

    private void StartStep(int index, ComboSet set)
    {
        // 소유권을 못 얻으면(대시 중 등) 아무것도 바꾸지 않고 입력을 버린다
        if (!TryAcquire())
            return;

        _activeSet = set;
        _comboSet = set;
        _keepSetOnResume = false;
        _activeStep = index;
        _comboIndex = index;
        _bufferedInput = false;
        _cuesFiredMask = 0;

        // 입력 방향으로 몸을 돌리고(없으면 지금 방향), 수평 이동은 루트모션이 맡는다.
        // 공중에서 멈춰 치는 타(applyGravity 꺼짐)는 그동안 수직을 묶는다
        AttackStep step = ActiveSteps[index];
        bool hold = set == ComboSet.Air && !step.ApplyGravity;
        // 이동/밀기 방향. 락온/자동 타겟팅/카메라 우선 규칙은 PlayerAAim이 정한다 (없으면 입력 방향, 입력이 없으면 정면)
        Vector3 direction = _playerAim != null
            ? _playerAim.GetAttackDirection(Motor.Forward)
            : PlayerMove.GetActionDirection(Motor.Forward);

        var vmode = hold ? PlayerAMoveControl.VerticalMode.Hold : PlayerAMoveControl.VerticalMode.Gravity;
        // 멈춰서 치는 기본 콤보(땅)는 애니메이션 루트모션이 있어도 제자리에 서서 쏜다 (몸만 공격 방향으로 돌린다)
        bool standStill = set == ComboSet.Normal && Motor.IsGrounded;
        _standStill = standStill;

        // 몸이 보는 방향 = 총알이 나가는 쪽(락온 타겟, 없으면 십자선). direction은 락온이 없으면 이동 입력 방향이라
        // 몸 방향으로 쓰면 입력 반대편 적을 등지고 쏜다
        Vector3 faceDir = TryGetBodyFacing(step, out Vector3 aimFacing) ? aimFacing : ApplyFacingOffset(direction, step);

        if (standStill)
        {
            // 제자리 타는 이후 타겟/카메라가 움직일 때 부드럽게 따라간다 (PlayerARotation이 TurnSpeed로). 이동 속도는 0
            Run(PlayerAMoveControl.Code(faceDir, rotateBody: true, vertical: vmode, turnSpeed: StandTurnSpeed));
            PlayerMove.SetControlSpeed(0f);
        }
        else
            Run(PlayerAMoveControl.RootMotion(faceDir, rotateBody: true, vertical: vmode));

        // 첫 발이 나가기 전에(클릭에서 0.12초 만에 쏘는 타도 있다) 몸이 이미 그쪽을 보고 있어야 한다. 이후는 UpdateAttacking이 따라간다.
        // 이 컴포넌트는 몸의 자식(Combat)에 붙어 있으므로 transform이 아니라 Motor로 돌린다
        Motor.FaceSnap(faceDir);

        PlayerMove.SetSteerRootMotion(_moveFollowsInput && !standStill);
        ApplyAddForce(ActiveSteps[index], direction);

        PlayerState.NotifyCombatAction();

        // 애니메이션이 이 안에서 SetAnimationLength로 실제 길이를 알려 준다
        AttackStarted?.Invoke(index);
        ResolveAnimationLength($"공격 '{ActiveSteps[index].StateName}'");
    }

    // 타가 시작될 때 한 번만 밀어 준다. 방향은 공격 방향(direction)을 기준으로 한 로컬 값이다
    private void ApplyAddForce(AttackStep step, Vector3 direction)
    {
        if (!step.UseAddForce)
            return;

        // 이동 입력이 있으면 각 타의 정해진 방향 대신 입력 방향으로 민다 (공격 방향 기준 로컬로 바꿔서 넘긴다. 곡선과 궤도 이동은 쓰지 않는다)
        if (_moveFollowsInput && PlayerMove.HasMoveInput)
        {
            Vector3 forward = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            Vector3 input = Vector3.ProjectOnPlane(PlayerMove.InputDirection, Vector3.up).normalized;

            if (forward.sqrMagnitude > 0.0001f && input.sqrMagnitude > 0.0001f)
            {
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                PushImpulse(direction, new Vector2(Vector3.Dot(input, right), Vector3.Dot(input, forward)), step.AddForceStrength, 0f);
                return;
            }
        }

        bool orbit = step.AddForceOrbitTarget && _playerAim != null && _playerAim.TryGetOrbitCenter(out _);

        PushImpulse(direction, step.AddForceDirection, step.AddForceStrength, step.AddForceCurveAngle,
            orbit ? _orbitCenterProvider : null);
    }

    private void EndAttack()
    {
        _comboIndex = _activeStep + 1 >= ActiveSteps.Length ? 0 : _activeStep + 1;
        _comboResetTimer = PlayerAStat.Combat.ComboResetTime;

        _activeStep = -1;
        _bufferedInput = false;

        Finish();
        AttackEnded?.Invoke();
    }

    // 더 높은 우선순위의 행동(대시 등)이 공격을 끊고 소유권을 가져갔을 때
    protected override void OnInterrupted()
    {
        Motor.ClearImpulse();

        // 끊긴 타의 다음 타부터 이어 가도록 일정 시간 유지한다 (마지막 타였으면 처음부터)
        int next = _activeStep + 1;

        if (_activeStep >= 0 && next < ActiveSteps.Length)
        {
            _comboIndex = next;
            _comboResetTimer = PlayerAStat.Combat.ComboKeepAfterInterrupt;
            _keepSetOnResume = true;
        }
        else
        {
            _comboIndex = 0;
        }

        _activeStep = -1;
        _bufferedInput = false;
    }
}
