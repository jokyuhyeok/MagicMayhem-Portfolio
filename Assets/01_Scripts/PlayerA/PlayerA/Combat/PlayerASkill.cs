using System;
using System.Collections.Generic;
using UnityEngine;

// 스킬. 한 번 시전하면 SkillData의 단계(애니메이션)가 순서대로 끝까지 재생되고, 도중에는 어떤 입력으로도 끊기지 않는다.
// 소유권, 이동 제어, 길이, 경과 시간은 PlayerAAction이 맡는다.
//
//   끊기지 않음:  우선순위가 가장 높고, 후반 취소 구간(CheckRecovery)을 열지 않는다. 시전 중 눌린 입력은 모두 버린다
//   시전 방향:    시전하는 순간 한 번 정한다 (PlayerAAim. 락온/자동 타겟팅/카메라 우선 규칙은 거기서 정한다).
//                 이후 단계는 카메라와 입력을 다시 읽지 않고 이 방향을 쓴다 (캐릭터 교체 등으로 입력 주인이 바뀌어도 같다)
//   쿨타임:       스킬이 끝난 뒤부터 센다
[DefaultExecutionOrder(PlayerAExecutionOrder.Skill)]
public class PlayerASkill : PlayerAAction
{
    [Header("Skill Data")]
    [Tooltip("처음에 쓰는 스킬 (필수). 새로 만들려면 Create > PlayerA > Skill Data. 콤보나 장비로 스킬이 바뀌면 SetSkill로 갈아 끼운다")]
    [SerializeField] private PlayerASkillData _skill;
    [Tooltip("E 다음 스킬 키에 장착할 스킬 (1키, 2키, 3키 순서). 비어 있는 칸은 그 키를 눌러도 아무 일도 없다")]
    [SerializeField] private PlayerASkillData[] _slotSkills;
    [Tooltip("콤보나 장비로 바뀔 수 있는 다른 스킬들. 여기 넣어 두면 Animator에 상태가 있는지 시작할 때 같이 검사한다")]
    [SerializeField] private PlayerASkillData[] _otherSkills;
    [Tooltip("시전 방향을 정해 주는 곳. 비어 있으면 이동 입력 방향(없으면 정면)으로 나간다")]
    [SerializeField] private PlayerAAim _playerAim;

    // 시전이 시작될 때 (첫 단계 이벤트 직전)
    public event Action SkillStarted;
    public event Action<int> SlotSkillStarted;
    // 단계가 시작될 때 (단계 인덱스). 애니메이션이 구독해서 모션을 재생하고 길이를 알려 준다
    public event Action<int> StepStarted;
    // 마지막 단계까지 끝났을 때. 캐릭터 교체 등이 "스킬이 끝났다"를 기다릴 때 쓴다
    public event Action SkillEnded;
    // 이펙트가 카메라 샷을 바꿔 달라고 요청할 때. 스킬 샷 카메라가 구독한다
    public event Action<SkillShot> ShotRequested;

    // 교체돼 빠질 때 슬로우가 풀리는 복귀 시간(초). 셰이더 등 눈에 보이는 연출이 꺼지는 시간과 같다
    private const float FeelLostSlowBlendOut = GameFeel.SourceLostBlendOut;

    private int _activeStep = -1;
    private SkillContext _context;
    private ulong _cuesFiredMask;
    private ulong _effectsFiredMask;
    private float _clock;   // 스킬 쿨타임 전용 시계 (Update마다 흐른다)
    private readonly Dictionary<PlayerASkillData, float> _readyAt = new Dictionary<PlayerASkillData, float>();
    private int _requestedSlot = -1; // 이번 프레임에 눌린 스킬 키 슬롯 (없으면 -1)
    private PlayerASkillData _defaultSkill; // E 슬롯의 스킬. _skill은 방금 시전한(또는 시전 중인) 스킬이라 슬롯과 따로 둔다

    private readonly SkillStepSequencer _sequence = new SkillStepSequencer();
    private float _stepSpeed = 1f;
    private bool _apexArmed;   // 이번 단계에서 위로 솟는 것을 확인했는지 (최고점 멈춤 판단용)
    private bool _apexHeld;    // 이번 단계에서 최고점 멈춤을 이미 걸었는지
    private GameFeelProfile _pendingLandFeel;   // 스킬이 공중에서 끝났을 때, 땅에 닿으면 낼 연출
    private PlayerAFire _fire;                  // 쏘는 효과가 쓰는 총 (시작할 때 한 번 찾는다)
    private PlayerAAugmentController _augments;   // 증강이 단계 시작 때 더 내는 효과 (시작할 때 한 번 찾는다. 없으면 null)

    // 이번 단계에서 받은 애니메이션 이벤트 이름들. 단계가 끝날 때 "기다리던 이벤트가 안 왔는지" 검사하는 데만 쓴다
    private readonly HashSet<string> _receivedEvents = new HashSet<string>();
    private readonly HashSet<string> _warnedMissedEvents = new HashSet<string>();

    public bool IsCasting => IsRunning;

    // 시전 중인 스킬이 캐릭터 교체를 막는지 (PlayerASkillData의 "스킬 중 교체 막기")
    public bool BlocksPartySwitch => IsRunning && _skill != null && _skill.BlockPartySwitch;

    // 지금 단계가 OnFire 총알로 쓰도록 정한 프리팹 (SkillStep.BulletPrefab). 시전 중이 아니거나 비워 두면 null: PlayerAFire의 기본 총알을 쓴다
    public PlayerAProjectile CurrentBulletPrefab
    {
        get
        {
            if (!IsRunning || _skill == null || _activeStep < 0)
                return null;

            return _skill.Steps[_activeStep].BulletPrefab;
        }
    }

    // 지금 단계의 게임필 큐 (탄이 맞을 때 발동하는 큐를 찾는 데 쓴다). 시전 중이 아니면 null
    public FeelCue[] CurrentCues
    {
        get
        {
            if (!IsRunning || _skill == null || _activeStep < 0)
                return null;

            return _skill.Steps[_activeStep].Cues;
        }
    }

    // 시전 중 총알(OnFire)의 조준점. 시전 때 정한 타겟이 살아 있으면 그 타겟의 조준 위치 근처 (스킬 효과, 카메라와 같은 기준).
    // 타겟이 없거나 시전 중이 아니면 false: 호출한 쪽(PlayerAFire)이 평소 규칙(카메라 조준점 등)으로 정한다.
    // 이렇게 해서 스킬 중에 락온이 바뀌거나 풀려도 총알, 스킬 효과, 카메라가 같은 타겟을 본다
    public bool TryGetSkillAim(out Vector3 point, out ITargetable target)
    {
        point = Vector3.zero;
        target = null;

        if (!IsRunning || _context == null || !_context.HasTarget)
            return false;

        target = _context.Target;
        point = _context.AnchorPosition + UnityEngine.Random.insideUnitSphere * PlayerAStat.Combat.FireSpreadAtTarget;
        return true;
    }

    // 지금 시전의 게임필 세기 배율 (반복 구간에서 뒤로 갈수록 커진다). 시전 중이 아니면 1
    public float CurrentFeelScale => IsRunning && _context != null ? _context.FeelScale : 1f;

    // 지금 시전의 기준점(타겟이 있으면 그 위치, 없으면 가상 지점). 시전 중이 아니면 false. 카메라 연출 등이 읽는다
    public bool TryGetFocusPoint(out Vector3 point)
    {
        point = Vector3.zero;

        if (!IsRunning || _context == null)
            return false;

        point = _context.AnchorPosition;
        return true;
    }

    // 지금 단계의 재생 속도 배율 (반복 구간 가속). 애니메이션이 Animator 속도로 반영한다
    public float StepSpeed => _stepSpeed;

    // 지금 장착된 스킬. 시전 중에는 시전하는 스킬이다 (카메라 연출 등이 샷 목록을 읽는다)
    public PlayerASkillData ActiveSkill => _skill;

    // 무적 스킬을 시전하는 중인지 (PlayerAHurtbox가 읽는다). 끝나거나 끊기면 바로 false
    public bool IsInvincible => IsRunning && _skill != null && _skill.Invincible;

    // 시전 순간에 정한 수평 축 (플레이어 -> 기준점). 시전 중이 아니면 몸이 보는 방향
    public Vector3 CastAxis => _context != null ? _context.Axis : Motor.Forward;

    // 시전자의 발 위치. 카메라 연출처럼 "플레이어가 어디 서 있는지"가 필요한 곳은 이 값을 쓴다
    public Vector3 FeetPosition => Motor.FeetPosition;

    // 지금 장착된 스킬의 남은 쿨타임(초). 쿨타임은 스킬마다 따로 돈다 (스킬을 바꿔도 쿨타임이 사라지지 않는다)
    public float CooldownRemaining => GetCooldownRemaining(_skill);

    public float GetCooldownRemaining(PlayerASkillData skill)
    {
        return skill != null && _readyAt.TryGetValue(skill, out float readyAt)
            ? Mathf.Max(0f, readyAt - _clock)
            : 0f;
    }

    // 장착 스킬을 바꾼다 (콤보, 장비 변경 등). 시전 중이거나 쓸 수 없는 스킬이면 바꾸지 않고 false를 돌려준다
    public bool SetSkill(PlayerASkillData skill)
    {
        if (IsRunning || !IsUsable(skill))
            return false;

        _skill = skill;
        _defaultSkill = skill;
        return true;
    }

    // 슬롯에 장착된 스킬 (E = 0, 1키 = 1 ...). 비어 있으면 null. UI가 아이콘이나 쿨타임을 그릴 때 쓴다
    public PlayerASkillData GetSlotSkill(int slot)
    {
        if (slot == 0)
            return _defaultSkill;

        int index = slot - 1;

        return _slotSkills != null && index >= 0 && index < _slotSkills.Length ? _slotSkills[index] : null;
    }

    public float GetSlotCooldownRemaining(int slot) => GetCooldownRemaining(GetSlotSkill(slot));

    // 모든 스킬의 쿨타임을 한 번에 없앤다 (부활 등). 시전 중인 스킬은 건드리지 않는다: 끝날 때 쿨타임이 다시 시작된다
    public void ResetCooldowns()
    {
        _readyAt.Clear();
    }

    private static bool IsUsable(PlayerASkillData skill)
    {
        return skill != null && skill.Steps != null && skill.Steps.Length > 0;
    }

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Skill;
    // 길이는 시작 지점에서 끝 지점까지의 구간이다 (시작 지점이 0이면 끝 지점 그대로)
    protected override float EndNormalizedTime
    {
        get
        {
            SkillStep step = _skill.Steps[_activeStep];
            return Mathf.Max(0.05f, step.EndNormalizedTime - step.StartNormalizedTime);
        }
    }

    public string GetStateName(int stepIndex) => _skill.Steps[stepIndex].StateName;
    public float GetCrossFade(int stepIndex) => _skill.Steps[stepIndex].CrossFade;
    public float GetStartNormalizedTime(int stepIndex) => _skill.Steps[stepIndex].StartNormalizedTime;

    // 스킬에 쓰인 모든 상태 이름 (Animator Controller 검사용)
    public IEnumerable<string> GetAllStateNames()
    {
        foreach (string stateName in GetStateNames(_skill))
            yield return stateName;

        if (_slotSkills != null)
        {
            foreach (PlayerASkillData slotSkill in _slotSkills)
            {
                foreach (string stateName in GetStateNames(slotSkill))
                    yield return stateName;
            }
        }

        if (_otherSkills == null)
            yield break;

        foreach (PlayerASkillData other in _otherSkills)
        {
            foreach (string stateName in GetStateNames(other))
                yield return stateName;
        }
    }

    private static IEnumerable<string> GetStateNames(PlayerASkillData skill)
    {
        if (skill == null || skill.Steps == null)
            yield break;

        foreach (SkillStep step in skill.Steps)
            yield return step.StateName;
    }

    protected override void Awake()
    {
        base.Awake();

        if (!enabled)
            return;

        if (_skill == null || _skill.Steps == null || _skill.Steps.Length == 0)
        {
            Debug.LogError("PlayerASkill에 스킬 데이터(Skill)와 단계가 없습니다.", this);
            enabled = false;
            return;
        }

        _defaultSkill = _skill;

        if (_slotSkills != null)
        {
            for (int i = 0; i < _slotSkills.Length; i++)
            {
                if (_slotSkills[i] != null && !IsUsable(_slotSkills[i]))
                    Debug.LogWarning($"PlayerASkill의 슬롯 스킬 {i + 1}번에 단계가 없어 그 키는 쓸 수 없습니다.", this);
            }
        }

        if (_playerAim == null)
            Debug.LogWarning("PlayerASkill에 PlayerAAim이 연결되지 않아 타겟 방향 시전이 꺼집니다.", this);

        _fire = transform.root.GetComponentInChildren<PlayerAFire>(true);
        _augments = transform.root.GetComponentInChildren<PlayerAAugmentController>(true);

        WarnIfFeelEventsNotWired();
    }

    // 스킬에 애니메이션 이벤트로 발동하는 큐가 있는데 PlayerAFeelEvents가 없거나 스킬 칸이 비어 있으면, 그 큐는 영영 나오지 않는다.
    // 아무 일도 안 일어나서 원인을 찾기 어려우므로 시작할 때 미리 알려 준다
    private void WarnIfFeelEventsNotWired()
    {
        if (!UsesAnimationEvents(_skill) && !AnySkillUsesAnimationEvents(_slotSkills) && !AnySkillUsesAnimationEvents(_otherSkills))
            return;

        PlayerAFeelEvents feelEvents = transform.root.GetComponentInChildren<PlayerAFeelEvents>(true);

        if (feelEvents == null)
            Debug.LogWarning("스킬에 애니메이션 이벤트로 발동하는 큐가 있는데 PlayerAFeelEvents가 없습니다. 애니메이터와 같은 캐릭터에 붙여 주세요. 안 붙이면 그 큐(탄 발사 등)가 나오지 않습니다.", this);
        else if (!feelEvents.ForwardsToSkill)
            Debug.LogWarning("스킬에 애니메이션 이벤트로 발동하는 큐가 있는데 PlayerAFeelEvents의 Skill 칸이 비어 있습니다. 연결해 주세요.", feelEvents);
    }

    private static bool AnySkillUsesAnimationEvents(PlayerASkillData[] skills)
    {
        if (skills == null)
            return false;

        for (int i = 0; i < skills.Length; i++)
        {
            if (UsesAnimationEvents(skills[i]))
                return true;
        }

        return false;
    }

    private static bool UsesAnimationEvents(PlayerASkillData skill)
    {
        if (skill == null || skill.Steps == null)
            return false;

        foreach (SkillStep step in skill.Steps)
        {
            if (step == null)
                continue;

            if (step.Cues != null)
            {
                foreach (FeelCue cue in step.Cues)
                {
                    if (cue != null && cue.UseAnimationEvent)
                        return true;
                }
            }

            if (step.Effects != null)
            {
                foreach (SkillEffectCue cue in step.Effects)
                {
                    if (cue != null && cue.UseAnimationEvent)
                        return true;
                }
            }
        }

        return false;
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
            InputHandler.SkillSlotPressed += RequestSlot;

        if (PlayerState != null)
            PlayerState.ControlledChanged += HandleControlledChanged;
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
            InputHandler.SkillSlotPressed -= RequestSlot;

        if (PlayerState != null)
            PlayerState.ControlledChanged -= HandleControlledChanged;

        base.OnDisable();

        _activeStep = -1;
        ReleaseContext(true);
        _requestedSlot = -1;
        _pendingLandFeel = null;
    }

    private void RequestSlot(int slot) => _requestedSlot = slot;

    private void Update()
    {
        int requestedSlot = _requestedSlot;
        _requestedSlot = -1; // 입력 버퍼링 없음: 시전 중이거나 쿨타임이면 버린다

        _clock += Time.deltaTime;

        if (IsRunning)
        {
            UpdateCasting();
            return;
        }

        // 스킬이 공중에서 끝났으면 땅에 닿는 순간 착지 연출을 한 번 낸다
        if (_pendingLandFeel != null && Motor.IsGrounded)
        {
            GameFeel.Play(PlayerState, _pendingLandFeel);
            _pendingLandFeel = null;
        }

        if (requestedSlot >= 0)
            TryBeginSlot(requestedSlot);
    }

    // 다른 행동(강화 공격 등)이 슬롯과 상관없이 스킬 하나를 바로 시전한다. 쿨타임은 보지 않는다 (부른 쪽이 조건을 정한다).
    // 시전하지 못하면(이미 시전 중, 더 높은 소유권 등) false
    public bool TryCast(PlayerASkillData skill)
    {
        if (!IsUsable(skill) || IsRunning)
            return false;

        PlayerASkillData previous = _skill;

        _skill = skill;

        if (BeginSkill())
            return true;

        _skill = previous;
        return false;
    }

    // 눌린 키에 장착된 스킬을 시전한다. 비어 있거나 그 스킬이 쿨타임이면 버린다 (쿨타임은 스킬마다 따로 돈다)
    private void TryBeginSlot(int slot)
    {
        PlayerASkillData skill = GetSlotSkill(slot);

        if (!IsUsable(skill) || GetCooldownRemaining(skill) > 0f)
            return;

        PlayerASkillData previous = _skill;

        _skill = skill;

        if (BeginSkill())
            SlotSkillStarted?.Invoke(slot);
        else
            _skill = previous;
    }

    // 소유권을 얻으면 시전한다 (소유권 획득이 마지막 조건: 성공하면 공격, 대시 같은 낮은 우선순위 행동이 끊긴다)
    private bool BeginSkill()
    {
        if (!TryAcquire())
            return false;

        // 시전 방향과 기준점(타겟 또는 가상 지점)은 이때 한 번만 정한다
        Vector3 direction = _playerAim != null
            ? _playerAim.GetAttackDirection(Motor.Forward)
            : PlayerMove.GetActionDirection(Motor.Forward);

        ITargetable target = null;
        Vector3 virtualPoint = Motor.Position + Vector3.up + direction * _skill.NoTargetDistance;

        if (_playerAim != null)
            _playerAim.GetSkillAnchor(_skill.NoTargetDistance, out target, out virtualPoint);

        _context = new SkillContext(transform, Motor, PlayerMove, target, virtualPoint, direction,
            shot => ShotRequested?.Invoke(shot));
        _context.FeelSource = PlayerState;
        _context.Aim = _playerAim;
        _context.Fire = _fire;
        _context.BeginMood(_skill.MoodFeel);

        // 타겟 기준 VFX는 타겟이 없을 때 총을 쏠 때와 같이 카메라 중앙이 가리키는 지점에 낸다
        if (_playerAim != null && _playerAim.TryGetCameraAimPoint(out Vector3 cameraAimPoint))
            _context.CameraAimPoint = cameraAimPoint;

        _sequence.Begin(_skill, _augments != null ? _augments.GetLoopCount(_skill) : 0);
        _pendingLandFeel = null;

        PlayerState.NotifyCombatAction();

        SkillStarted?.Invoke();
        StartStep(0);

        return true;
    }

    // 후반 취소 구간(CheckRecovery)은 기본으로 부르지 않는다: 어떤 입력으로도 끊기지 않는다.
    // 단계에 이동 입력으로 끊기 시작(MoveCancelStart)을 정해 둔 경우에만 그 단계에서 연다
    private void UpdateCasting()
    {
        // 컷신 영상이 게임을 멈춰 두는 동안은 단계를 그대로 세워 둔다. 안 그러면 다음 단계의 시작 연출(예: FinishCharge 번개)이
        // 멈춘 동안 나가서 실제 시간으로 흐르는 연출이 영상이 끝나기 전에 사라진다
        if (CutsceneVideoPlayer.IsPausingGame)
            return;

        SkillStep step = _skill.Steps[_activeStep];
        Tick();
        UpdateApexHold(step);

        // 게임필 큐: 진행도가 지난 것을 한 번씩 낸다 (단계가 넘어가기 전에 확인한다)
        float progress = ActiveDuration > 0f ? Elapsed / ActiveDuration : 1f;

        FeelCue.PlayDue(step.Cues, ref _cuesFiredMask, progress, PlayerState, _context.VfxTarget, _context.FeelScale, GetRecoilDirection());
        SkillEffectCue.PlayDue(step.Effects, ref _effectsFiredMask, progress, _context);

        // 마무리 모션(미끄러지는 롤 등)은 이 비율을 지나면 이동 입력으로 바로 끝낸다. 설정한 단계에서만 후반 취소를 연다 (기본은 어떤 입력으로도 끊기지 않는다)
        if (step.MoveCancelStart > 0f && CheckRecovery(step.MoveCancelStart))
        {
            WarnMissedEvents(step, _activeStep);
            EndSkill();
            return;
        }

        if (!HasPassed(1f))
            return;

        WarnMissedEvents(step, _activeStep);

        // 다음 단계는 순서 담당(반복 구간 포함)이 정한다. 더 없으면 스킬이 끝난다
        int next = _sequence.Advance(_activeStep);

        if (next >= 0)
            StartStep(next);
        else
            EndSkill();
    }

    // "최고점에서 멈춤"인 단계: 솟구치다 위로 가는 속도가 0 이하가 되는 순간 중력을 꺼서 그 높이에 멈춘다
    private void UpdateApexHold(SkillStep step)
    {
        if (!step.HoldAtApex || _apexHeld)
            return;

        if (Motor.VerticalVelocity > 0.1f)
        {
            _apexArmed = true;
            return;
        }

        if (!_apexArmed)
            return;

        _apexHeld = true;
        _context.SetGravity(false);
    }

    // 애니메이션 이벤트 OnFeel(이름)이 오면 PlayerAFeelEvents가 부른다. 진행 중인 단계의 이벤트 큐 중 이름이 같은 것을 낸다
    public void PlayFeelEvent(string eventName)
    {
        if (!IsRunning || _context == null || _activeStep < 0)
            return;

        SkillStep step = _skill.Steps[_activeStep];

        _receivedEvents.Add(eventName);

        if (_augments != null)
            _augments.OnFeelEvent(eventName);

        FeelCue.PlayEvent(step.Cues, eventName, PlayerState, _context.VfxTarget, _context.FeelScale, GetRecoilDirection());

        // 같은 이름의 이벤트로 발동하는 스킬 효과(탄 발사, 반동 등)도 같은 순간에 낸다
        SkillEffectCue.PlayEvent(step.Effects, eventName, _context);
    }

    // 단계가 끝날 때, 이 단계에서 기다리던 애니메이션 이벤트가 한 번도 안 왔으면 경고한다 (같은 스킬, 단계, 이름은 한 번만).
    // 흔한 원인: 클립의 이벤트 시간이 단계 종료 시점(EndNormalizedTime)보다 뒤에 있다 / 이벤트 이름이 다르다 / 클립에 이벤트가 없다.
    // 편집기와 개발 빌드에서만 검사한다
    [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void WarnMissedEvents(SkillStep step, int index)
    {
        if (step.Cues != null)
        {
            foreach (FeelCue cue in step.Cues)
            {
                if (cue != null)
                    WarnIfEventMissed(cue.UseAnimationEvent, cue.EventName, step, index);
            }
        }

        if (step.Effects != null)
        {
            foreach (SkillEffectCue cue in step.Effects)
            {
                if (cue != null)
                    WarnIfEventMissed(cue.UseAnimationEvent, cue.EventName, step, index);
            }
        }
    }

    private void WarnIfEventMissed(bool useAnimationEvent, string eventName, SkillStep step, int index)
    {
        if (!useAnimationEvent || string.IsNullOrEmpty(eventName) || _receivedEvents.Contains(eventName))
            return;

        if (!_warnedMissedEvents.Add($"{_skill.name}/{index}/{eventName}"))
            return;

        Debug.LogWarning(
            $"스킬 '{_skill.name}'의 {index}번 단계('{step.StateName}')가 끝날 때까지 애니메이션 이벤트 '{eventName}'가 오지 않았습니다. " +
            $"클립의 이벤트 이름이 같은지, 이벤트 시간이 이 단계의 종료 시점({step.EndNormalizedTime})보다 앞인지, PlayerAFeelEvents가 연결돼 있는지 확인하세요.", this);
    }

    // 반동 방향: 기준점(타겟)에서 시전자 쪽 = 쏘는 방향의 반대. 게임필 큐가 "흔들림을 반동 방향으로"를 켰을 때 쓴다
    private Vector3 GetRecoilDirection()
    {
        Vector3 toCaster = Motor.Position + Vector3.up - _context.AnchorPosition;

        return toCaster.sqrMagnitude > 0.0001f ? toCaster.normalized : -Motor.Forward;
    }

    private void StartStep(int index)
    {
        SkillStep step = _skill.Steps[index];

        _activeStep = index;
        _cuesFiredMask = 0;
        _effectsFiredMask = 0;
        _receivedEvents.Clear();
        _apexArmed = false;
        _apexHeld = false;

        _stepSpeed = _sequence.GetSpeed(index);
        _context.StepSpeed = _stepSpeed;
        _context.FeelScale = _sequence.GetFeelScale(index);

        PlayerAMoveControl.VerticalMode vertical = step.ApplyGravity
            ? PlayerAMoveControl.VerticalMode.Gravity
            : PlayerAMoveControl.VerticalMode.Hold;

        // Stationary는 코드 이동에 속도를 주지 않는 것으로 제자리를 만든다
        Run(step.Movement == SkillMovement.RootMotion
            ? PlayerAMoveControl.RootMotion(_context.Facing, step.RotateBody, vertical)
            : PlayerAMoveControl.Code(_context.Facing, step.RotateBody, vertical));

        // 애니메이션이 이 안에서 SetAnimationLength로 실제 길이를 알려 준다
        StepStarted?.Invoke(index);
        ScaleAnimationLength(_stepSpeed);
        ResolveAnimationLength($"스킬 '{step.StateName}'");

        // 시점이 0인 효과는 단계가 시작되는 순간 바로 낸다 (이동 제어가 정해진 뒤라 방향 변경이 반영된다)
        SkillEffectCue.PlayDue(step.Effects, ref _effectsFiredMask, 0f, _context);

        // 증강이 이 단계에 붙인 효과도 같은 시점에 낸다 (스킬 에셋은 그대로 두고 증강이 더하는 효과)
        if (_augments != null)
            _augments.OnStepStarted(_skill, index, _context);
    }

    // 교체돼 빠지면 걸려 있던 월드 슬로우를 풀고 이후 슬로우는 걸지 않는다 (스킬은 그대로 끝까지 간다)
    private void HandleControlledChanged(bool controlled)
    {
        if (_context == null)
            return;

        if (!controlled)
        {
            _context.EndMood();
            _context.EndSlow(FeelLostSlowBlendOut);
        }
    }

    // 시전 기록을 버린다. 이펙트가 등록해 둔 정리 작업을 실행하고, 풀지 않은 월드 슬로우도 같이 푼다
    // (스킬이 끊기거나 비활성화돼도 느린 채로 남지 않게). interrupted는 중간에 끊겼는지 여부
    private void ReleaseContext(bool interrupted)
    {
        if (_context == null)
            return;

        _context.End(interrupted);
        _context = null;
    }

    private void EndSkill()
    {
        // 공중에서 끝났으면 착지 연출을 예약한다
        _pendingLandFeel = Motor.IsGrounded ? null : _skill.LandFeel;

        _activeStep = -1;
        ReleaseContext(false);
        StartCooldown();

        Finish();
        SkillEnded?.Invoke();
    }

    // 스킬은 끊기지 않게 설계했으므로 보통 불리지 않는다 (소유권이 강제로 넘어간 비정상 상황의 안전망).
    // SkillEnded는 자연스럽게 끝났을 때만 보낸다 (애니메이션이 이동 모션으로 복귀시키므로, 끊긴 뒤에는 보내지 않는다)
    protected override void OnInterrupted()
    {
        Motor.ClearImpulse();
        _activeStep = -1;
        ReleaseContext(true);
        StartCooldown();
    }

    private void StartCooldown()
    {
        if (_skill != null)
            _readyAt[_skill] = _clock + _skill.Cooldown;
    }
}
