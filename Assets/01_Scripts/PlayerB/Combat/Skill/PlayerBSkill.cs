using System;
using System.Collections.Generic;
using UnityEngine;

// 스킬 하나의 진행을 지휘한다: 키 입력을 받아 시전하고, 조각을 순서대로 재생하고, 끝나거나 끊기면 정리한다
// 스킬마다 이 컴포넌트를 하나씩 붙이고 Slot으로 키를 고른다 (E = First, Q = Second, R = Third, None = 다른 코드가 CastNow)
// 사용권·잠금·시간·끊김 규칙은 PlayerBAction. 실제 일은 도우미가 하나씩 맡는다
//   쓸 수 있나 PlayerBSkillCharges / 몇 번째 콤보·예약 PlayerBSkillCombo / 조각 재생·판정 PlayerBPiecePlayer
//   타겟 기준 움직임 PlayerBSkillMove / 조각의 정한 시점 연출·범위 타격 PlayerBSkillCuePlayer / 돌진 후속 피해 PlayerBSkillFollowUps / 돌진 길 이펙트 PlayerBSkillPathEffects
//   납도 칼 잡기 PlayerBSwordGrip / E 폭발 PlayerBSkillExplosion / R 컷씬 PlayerBSkillCutscenePlayer / 공중 시전 PlayerBSkillAirStart / 슬로우 PlayerBSkillSlow
// 흐름: 시전 → (공중이면 내리꽂기) → 중심점 → (컷씬. 덮고 있는 동안 카메라를 끝 구도로) → 이번 콤보 묶음의 조각들 → 끝 (예약이 있으면 바로 다음 묶음)
[DefaultExecutionOrder(PlayerBExecutionOrder.Skill)]
public partial class PlayerBSkill : PlayerBAction
{
    // 이 스킬이 반응할 키 (데이터에 번호로 저장되므로 번호를 바꾸지 않는다)
    public enum SkillSlot
    {
        First = 0,  // E
        Second = 1, // Q (입력 에셋의 Ultimate 액션)
        Third = 2,  // R (입력 에셋의 ThirdSkill 액션)
        None = 4    // 키 없음. 다른 코드가 CastNow로 시작한다 (3은 지운 T 스킬 자리)
    }

    private const float ReturnBlendTime = 0.15f;      // 스킬이 끝나고 이동 모션으로 돌아갈 때 섞는 시간(초)
    private const float CastTargetRange = 50f;        // CastNow로 정해 준 대상은 이 거리까지 사거리와 상관없이 노린다

    [Header("Skill")]
    [SerializeField] private SkillSlot _slot = SkillSlot.First; // 어느 키로 쓰는 스킬인가
    [SerializeField] private PlayerBSkillData _skill;
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBAnimator _animator;
    [SerializeField] private PlayerBSwordHitbox _hitbox;        // 칼 판정. 비어 있으면 베기 피해가 없다
    [SerializeField] private PlayerBSkillCameraFocus _cameraFocus; // 스킬 카메라. 비어 있으면 같은 오브젝트에서 찾고, 없으면 평소 카메라 그대로
    [SerializeField] private PlayerBLockOn _lockOn;             // 휠 고정. 고정 대상이 사거리 안이면 그 적이 중심
    [SerializeField] private PlayerBSwordGrip _swordGrip;       // 조각의 SheatheGrip(납도 칼 잡기). 비어 있으면 같은 오브젝트에서 찾고, 없으면 그대로

    [Tooltip("켜면 시전하는 동안 무적 (교체지원 패링의 반격처럼 연출이 끊기면 안 되는 스킬)")]
    [SerializeField] private bool _invincibleWhileCasting = false;
    [SerializeField] private PlayerBHurtbox _hurtbox;           // 무적에 쓴다. 비어 있으면 같은 오브젝트에서 찾는다

    [Tooltip("스킬창에서 고른 강화 (월요일 스킬창 연결 전까지는 여기서 바꿔 시험한다)")]
    [SerializeField] private PlayerBSkillEnhanceSide _enhance = PlayerBSkillEnhanceSide.None;

    // 도우미 (Awake에서 만든다)
    private PlayerBSkillCharges _charges;
    private PlayerBSkillCombo _combo;
    private PlayerBPiecePlayer _pieces;
    private PlayerBSkillMove _move;
    private PlayerBSkillCuePlayer _cues;
    private PlayerBSkillFollowUps _followUps;
    private PlayerBSkillPathEffects _pathEffects;
    private PlayerBSkillExplosion _explosion;
    private PlayerBSkillMirrorClones _mirrorClones; // 강화 E 분신
    private PlayerBSkillAirStart _airStart;
    private readonly PlayerBSkillCutscenePlayer _cutscene = new PlayerBSkillCutscenePlayer();
    private readonly PlayerBSkillSlow _slow = new PlayerBSkillSlow();
    private readonly List<Vector3> _cutsceneHits = new List<Vector3>(); // 컷씬 피해에 맞은 적의 몸 가운데 (재사용)
    private float _endCameraRelease = -1f; // 컷씬 끝 고정 구도를 풀 실제 시간 (피해 연출이 다 끝나는 때. -1 = 없음)

    private const float AttackBufferTime = 1f; // 일반 공격 중에 누른 스킬을 기억하는 시간(초). 공격이 후반 구간에 들어서거나 끝나면 그때 쓴다

    private bool _skillRequested;   // 이번 프레임에 이 스킬 키가 눌렸나
    private float _bufferedUntil = -1f; // 일반 공격 중에 눌러 둔 스킬을 이 시각까지 기억한다 (-1 = 없음)
    private bool _attackPressed;    // 이번 시전에서 공격(좌클릭)을 눌렀나 (입력 대기 조각이 읽는다)
    private int _pieceIndex = -1;   // 재생 중인 조각 번호 (-1 = 스킬 중 아님)
    private int _firstPiece;        // 이번 시전의 첫 조각 번호 (콤보 묶음의 처음)
    private int _lastPiece;         // 이번 시전의 마지막 조각 번호 (콤보 묶음의 끝)
    private float _damageScale = 1f; // 이번 시전의 강화 피해 배율
    private PlayerBSkillData _cast;  // 이번 시전에 쓰는 데이터 (강화 스킬 데이터가 있으면 그것, 없으면 _skill)
    private ITargetable _castTarget; // CastNow로 정해 준 이번 시전의 대상 (null이면 평소처럼 고정 대상·가까운 적)
    private bool _noTargetCast;     // 이번 시전이 적 없이 한 번으로 충전을 다 쓴 시전인가 (끝 자세를 기다리지 않는다)

    // HUD: 다시 쓸 수 있을 때까지 남은 시간, 쿨타임 전체 길이, 남은 충전 횟수
    public float CooldownRemaining => _charges != null ? _charges.Remaining : 0f;
    public float CooldownDuration => CurrentCooldown;
    public int Charges => _charges != null ? _charges.Charges : 0;

    public bool IsCasting => IsRunning;        // 극한 회피 강화 공격이 끝났는지 볼 때
    public PlayerBSkillData Data => _cast != null ? _cast : _skill; // 조각 길이로 맞는 시점을 계산할 때 (강화 중이면 강화 데이터)
    public SkillSlot Slot => _slot;
    public PlayerBSkillEnhanceSide Enhance => _enhance;

    // 조각의 범위 타격(AreaHits)을 친 순간 (극한 회피 강화 공격이 맞는 순간 슬로우를 푼다)
    public event Action AreaHitPlayed;
    public event Action<PlayerBSkill> SkillStarted;

    protected override PlayerBActionType OwnedAction => PlayerBActionType.Skill;

    private float CurrentCooldown => _skill != null ? _skill.GetCooldown(_enhance) : 0f;

    // ---------------- Unity 함수 ---------------------------------------------------

    protected override void Awake()
    {
        base.Awake();

        if (!enabled) return;

        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();
        if (_hitbox == null) _hitbox = GetComponent<PlayerBSwordHitbox>();
        if (_lockOn == null) _lockOn = GetComponent<PlayerBLockOn>();
        if (_cameraFocus == null) _cameraFocus = GetComponent<PlayerBSkillCameraFocus>();
        if (_hurtbox == null) _hurtbox = GetComponent<PlayerBHurtbox>();
        if (_swordGrip == null) _swordGrip = GetComponent<PlayerBSwordGrip>();

        if (_cameraFocus == null)
        {
            Debug.LogWarning("PlayerBSkill에 스킬 카메라(PlayerBSkillCameraFocus)가 없어 카메라 샷이 바뀌지 않습니다.", this);
        }

        if (_motor == null || _animator == null || _skill == null || !_skill.IsValid())
        {
            Debug.LogError("PlayerBSkill에 Motor, Animator, 스킬 데이터(조각 1개 이상, 조각마다 Clip, 콤보 묶음 합 = 조각 수)를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _cast = _skill;
        _charges = new PlayerBSkillCharges(_skill.MaxCharges);
        _combo = new PlayerBSkillCombo(_skill.ComboCount);
        _pieces = new PlayerBPiecePlayer(_motor, _animator, _hitbox);
        _move = new PlayerBSkillMove(transform, _motor);
        _cues = new PlayerBSkillCuePlayer(transform, _skill, _move, _cameraFocus, _slow);
        _followUps = new PlayerBSkillFollowUps(transform, _skill, _move);
        _pathEffects = new PlayerBSkillPathEffects(transform);
        _explosion = new PlayerBSkillExplosion(transform, _skill, _move, _cameraFocus);
        _mirrorClones = new PlayerBSkillMirrorClones(transform);
        _airStart = new PlayerBSkillAirStart(transform, _motor, _animator);

        // 컷씬 스킬(R)이면 영상을 미리 불러 둔다 (누르는 순간 검은 화면이 깜빡이지 않게)
        if (_skill.Cutscene.Use) _cutscene.Preload(_skill.Cutscene);
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
        {
            if (_slot == SkillSlot.First) InputHandler.SkillPressed += HandleSkillPressed;
            else if (_slot == SkillSlot.Second) InputHandler.SecondSkillPressed += HandleSkillPressed;
            else if (_slot == SkillSlot.Third) InputHandler.ThirdSkillPressed += HandleSkillPressed;

            InputHandler.AttackPressed += HandleAttackPressed;
            InputHandler.DodgePressed += HandleDodgePressed;
        }

        if (_hitbox != null) _hitbox.Hit += HandleHit;
        if (_cues != null) _cues.AreaHitPlayed += HandleAreaHitPlayed;

        _cutscene.DamageTime += HandleCutsceneDamage;
        _cutscene.Covered += HandleCutsceneCovered;
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
        {
            InputHandler.SkillPressed -= HandleSkillPressed;
            InputHandler.SecondSkillPressed -= HandleSkillPressed;
            InputHandler.ThirdSkillPressed -= HandleSkillPressed;
            InputHandler.AttackPressed -= HandleAttackPressed;
            InputHandler.DodgePressed -= HandleDodgePressed;
        }

        if (_hitbox != null) _hitbox.Hit -= HandleHit;
        if (_cues != null) _cues.AreaHitPlayed -= HandleAreaHitPlayed;

        _cutscene.DamageTime -= HandleCutsceneDamage;
        _cutscene.Covered -= HandleCutsceneCovered;

        bool wasRunning = IsRunning;
        base.OnDisable();

        _skillRequested = false;
        _bufferedUntil = -1f;
        _combo?.CancelQueue();
        _followUps?.Clear();
        _airStart?.Cancel();

        // 진행 중에 꺼졌으면 카메라가 스킬 샷으로 남지 않게 바로 정리한다
        if (wasRunning) StopCasting(0f);

        // 꺼지면 Update가 돌지 않으니 컷씬 끝 고정 구도를 바로 푼다
        if (_endCameraRelease >= 0f)
        {
            _endCameraRelease = -1f;

            if (_cameraFocus != null && _cameraFocus.IsHoldingPose) _cameraFocus.EndSkill();
        }
    }

    private void OnDestroy()
    {
        _cutscene.Destroy();
        _mirrorClones?.Destroy();
    }

    private void Update()
    {
        _slow.Update(Time.unscaledDeltaTime); // 슬로우는 실제 시간으로 바뀐다
        UpdateEndCamera();
        _charges.Tick(PlayerTime.DeltaTime, CurrentCooldown);
        _combo.Tick(PlayerTime.DeltaTime);
        _followUps.Tick(PlayerTime.DeltaTime); // 스킬이 끝나도 남은 후속 피해는 나간다

        bool request = _skillRequested;
        _skillRequested = false; // 스킬 중이 아닐 때 쓸 수 없으면 버린다

        if (IsRunning)
        {
            // 콤보 스킬: 진행 중에 누르면 다음 묶음 1개 예약, 이동하면 취소
            if (request) _combo.Queue();
            if (PlayerMove.HasMoveInput) _combo.CancelQueue();

            UpdateCasting();
            return;
        }

        // 콤보 대기 중에 이동하거나 다른 행동을 하면 콤보가 끊긴다 (다음은 1콤보)
        if (_combo.IsWaiting && (PlayerMove.HasMoveInput || ActionOwner.CurrentAction != PlayerBActionType.None))
        {
            _combo.Break();
        }

        // 일반 공격 중에 누르면 기억만 해 둔다. 공격 후반 구간에 들어서거나 공격이 끝나는 순간 그때 나간다 (A와 같은 조작감)
        bool attacking = ActionOwner.CurrentAction == PlayerBActionType.Attack || ActionOwner.CurrentAction == PlayerBActionType.AirAttack;
        if (request && attacking) _bufferedUntil = Time.time + AttackBufferTime;

        bool buffered = _bufferedUntil >= 0f && Time.time <= _bufferedUntil;
        if (!buffered) _bufferedUntil = -1f;

        // 공격 앞부분(후반 구간 전)에는 시전하지 않고 기다린다
        bool waitForAttack = attacking && !ActionOwner.IsInRecovery;

        if ((request || buffered) && !waitForAttack && _charges.CanCast)
        {
            BeginSkill();

            if (IsRunning) _bufferedUntil = -1f;
        }
    }

    // ---------------- 다른 스크립트가 부르는 함수 -------------------------------------------

    // 키 없이 지금 시전한다 (교체지원 패링: 등장이 끝나면 반격). 노릴 적은 시전하는 쪽이 먼저 고정해 둔다
    // target을 주면 이번 시전은 그 적을 사거리와 상관없이 노린다 (극한 회피 강화 공격: 방금 피한 공격의 주인)
    // 쓸 수 없거나 사용권을 못 얻으면 false
    public bool CastNow(ITargetable target = null)
    {
        if (IsRunning || !_charges.CanCast) return false;

        _castTarget = target;
        BeginSkill();

        if (!IsRunning) _castTarget = null;

        return IsRunning;
    }

    // 스킬창에서 강화 노드를 골랐을 때 (월요일 스킬창 연결). 다음 시전부터 적용된다
    public void SetEnhance(PlayerBSkillEnhanceSide side)
    {
        _enhance = side;
    }
}
