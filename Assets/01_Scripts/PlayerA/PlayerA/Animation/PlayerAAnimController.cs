using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Serialization;

// 기본 레이어(전신)를 맡는다: 이동 파라미터 갱신, 일반/전투 이동 모션 전환,
// 행동(공격, 대시, 더블점프) 모션 재생과 그 길이를 행동에 알려 주기.
// 상체 레이어는 PlayerAAimLayer(조준), PlayerACombatExitLayer(전투 종료)가 따로 맡는다.
// 상태/파라미터 이름은 PlayerAAnimNames에 모여 있고, 시작할 때 Controller와 대조해 빠진 것을 경고한다.
[RequireComponent(typeof(Animator))]
public class PlayerAAnimController : MonoBehaviour
{
    [FormerlySerializedAs("movement")]
    [Header("References")]
    [SerializeField] private PlayerAMotor _motor;
    [SerializeField] private PlayerAMove _playerMove;
    [SerializeField] private PlayerAState _playerState;
    [SerializeField] private PlayerADodge _dodge;
    [SerializeField] private PlayerAAttack _attack;
    [SerializeField] private PlayerASkill _skill;
    [SerializeField] private PlayerAJump _jump;
    [Tooltip("피격 모션을 재생하려면 연결한다. 비어 있으면 피격 모션이 재생되지 않는다")]
    [SerializeField] private PlayerAHitReaction _hitReaction;
    [Tooltip("기절(결계) 모션을 재생하려면 연결한다. 비어 있으면 기절 모션이 재생되지 않는다")]
    [SerializeField] private PlayerAStun _stun;
    [Tooltip("패링 모션을 재생하려면 연결한다. 비어 있으면 패링 모션이 재생되지 않는다")]
    [SerializeField] private PlayerAParry _parry;
    [Tooltip("캐릭터 교체의 퇴장/등장 모션을 재생하려면 연결한다. 비어 있으면 모션이 재생되지 않는다")]
    [SerializeField] private PlayerAPartyTransition _transition;
    [Tooltip("사망 모션을 재생하려면 연결한다. 비어 있으면 캐릭터 루트 아래에서 PlayerADeath를 찾는다")]
    [SerializeField] private PlayerADeath _death;

    [Header("Locomotion")]
    [SerializeField, Min(0f)] private float _speedDampTime = 0.1f;
    // 일반 <-> 전투 이동 모션이 바뀔 때 섞이는 시간
    [SerializeField, Min(0f)] private float _locomotionSwitchFadeTime = 0.2f;

    [Header("Action Fade")]
    // 공격이 끝나고 이동 모션으로 돌아가는 시간
    [SerializeField, Min(0f)] private float _attackEndFadeTime = 0.1f;
    // 스킬이 끝나고 이동 모션으로 돌아가는 시간
    [SerializeField, Min(0f)] private float _skillEndFadeTime = 0.1f;
    // 이동 입력으로 대시가 일찍 끊겼을 때 이동 모션으로 넘어가는 시간
    [SerializeField, Min(0f)] private float _dodgeCancelFadeTime = 0.1f;
    // 더블점프 모션으로 넘어가는 시간
    [SerializeField, Min(0f)] private float _doubleJumpFadeTime = 0.05f;
    // 사망 모션으로 넘어가는 시간
    [SerializeField, Min(0f)] private float _deathFadeTime = 0.1f;
    // 부활해서 이동 모션으로 돌아오는 시간
    [SerializeField, Min(0f)] private float _reviveFadeTime = 0.2f;

    private Animator _animator;
    private float _stunPlaybackSpeed = 1f;
    private AnimationLengthMeasurer _measurer;

    // 애니메이션 클립의 Animation Event가 호출 -> 게임플레이로 내보낸다
    public event Action AttackHit;
    // Animation Event OnFire(int)가 호출 -> 총구 번호를 지정해서 쏜다 (0 = 왼쪽, 1 = 오른쪽)
    public event Action<int> FireRequested;
    // Animation Event OnFeel(string)이 호출 -> 진행 중인 행동의 같은 이름 게임필 큐를 낸다 (PlayerAFeelEvents가 전달한다)
    public event Action<string> FeelEventRequested;

    // 기본 레이어의 현재(또는 전환 중인 도착) 상태가 이동 상태인지. 상체 레이어들이 켤지 판단할 때 쓴다
    public bool IsInLocomotion
    {
        get
        {
            int hash = _animator.IsInTransition(0)
                ? _animator.GetNextAnimatorStateInfo(0).shortNameHash
                : _animator.GetCurrentAnimatorStateInfo(0).shortNameHash;

            return hash == PlayerAAnimNames.State.NormalLocomotion.Hash
                || hash == PlayerAAnimNames.State.CombatLocomotion.Hash;
        }
    }

    // 기본 레이어의 현재(또는 전환 중인 도착) 상태 이름이 stateName인지
    public bool IsPlayingState(string stateName)
    {
        int hash = _animator.IsInTransition(0)
            ? _animator.GetNextAnimatorStateInfo(0).shortNameHash
            : _animator.GetCurrentAnimatorStateInfo(0).shortNameHash;

        return hash == Animator.StringToHash(stateName);
    }

    // 지금 전투 여부에 맞는 이동 상태
    private int CurrentLocomotionHash =>
        _playerState != null && _playerState.InCombat
            ? PlayerAAnimNames.State.CombatLocomotion.Hash
            : PlayerAAnimNames.State.NormalLocomotion.Hash;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _measurer = new AnimationLengthMeasurer(_animator, this);

        if (_motor == null || _playerMove == null)
        {
            Debug.LogError("PlayerAAnimController에 PlayerAMotor, PlayerAMove가 연결되지 않았습니다.", this);
            enabled = false;
            return;
        }

        // PlayerADeath는 모델의 부모가 아니라 같은 캐릭터 루트 아래 다른 오브젝트에 있다
        if (_death == null)
            _death = transform.root.GetComponentInChildren<PlayerADeath>(true);

        if (_jump == null)
            Debug.LogWarning("PlayerAAnimController가 PlayerAJump를 찾지 못했습니다. 더블점프 애니메이션이 재생되지 않습니다.", this);
    }

    // 모든 Awake가 끝난 뒤 Controller에 필요한 이름이 다 있는지 한 번 확인한다
    private void Start()
    {
        ValidateController();
    }

    private void OnEnable()
    {
        if (_dodge != null)
        {
            _dodge.DodgeStarted += OnDodgeStarted;
            _dodge.EvadeJudged += OnEvadeJudged;
            _dodge.DodgeCanceledByMove += OnDodgeCanceledByMove;
            _dodge.PerfectDodgeStarted += OnPerfectDodgeStarted;
            _dodge.PerfectDodgeEnded += OnPerfectDodgeEnded;
        }

        if (_attack != null)
        {
            _attack.AttackStarted += OnAttackStarted;
            _attack.AttackEnded += OnAttackEnded;
        }

        if (_skill != null)
        {
            _skill.StepStarted += OnSkillStepStarted;
            _skill.SkillEnded += OnSkillEnded;
        }

        if (_hitReaction != null)
        {
            _hitReaction.HitStarted += OnHitStarted;
            _hitReaction.HitEnded += OnHitEnded;
        }

        if (_stun != null)
        {
            _stun.StunStarted += OnStunStarted;
            _stun.StunEnded += OnStunEnded;
        }

        if (_parry != null)
        {
            _parry.ParryStarted += OnParryStarted;
            _parry.ParryEnded += OnParryEnded;
        }

        if (_transition != null)
        {
            _transition.TransitionStarted += OnTransitionStarted;
            _transition.TransitionEnded += OnTransitionEnded;
        }

        if (_death != null)
        {
            _death.Died += OnDied;
            _death.Revived += OnRevived;
        }

        if (_jump != null)
            _jump.AirJumped += OnAirJumped;

        if (_playerState != null)
        {
            _playerState.CombatStateChanged += OnCombatStateChanged;
            _animator.SetBool(PlayerAAnimNames.Param.InCombat.Hash, _playerState.InCombat); // 초기값 동기화
        }
    }

    private void OnDisable()
    {
        if (_dodge != null)
        {
            _dodge.DodgeStarted -= OnDodgeStarted;
            _dodge.EvadeJudged -= OnEvadeJudged;
            _dodge.DodgeCanceledByMove -= OnDodgeCanceledByMove;
            _dodge.PerfectDodgeStarted -= OnPerfectDodgeStarted;
            _dodge.PerfectDodgeEnded -= OnPerfectDodgeEnded;
        }

        if (_attack != null)
        {
            _attack.AttackStarted -= OnAttackStarted;
            _attack.AttackEnded -= OnAttackEnded;
        }

        if (_skill != null)
        {
            _skill.StepStarted -= OnSkillStepStarted;
            _skill.SkillEnded -= OnSkillEnded;
        }

        if (_stun != null)
        {
            _stun.StunStarted -= OnStunStarted;
            _stun.StunEnded -= OnStunEnded;
        }

        if (_hitReaction != null)
        {
            _hitReaction.HitStarted -= OnHitStarted;
            _hitReaction.HitEnded -= OnHitEnded;
        }

        if (_parry != null)
        {
            _parry.ParryStarted -= OnParryStarted;
            _parry.ParryEnded -= OnParryEnded;
        }

        if (_transition != null)
        {
            _transition.TransitionStarted -= OnTransitionStarted;
            _transition.TransitionEnded -= OnTransitionEnded;
        }

        if (_death != null)
        {
            _death.Died -= OnDied;
            _death.Revived -= OnRevived;
        }

        if (_jump != null)
            _jump.AirJumped -= OnAirJumped;

        if (_playerState != null)
            _playerState.CombatStateChanged -= OnCombatStateChanged;
    }

    // 연속 값: 매 프레임 읽기(pull)
    private bool _perfectRollPending;
    private float _perfectRollDeadline;

    private void LateUpdate()
    {
        TryApplyPerfectRoll();

        // 루트모션 이동(공격, 전투 대시)은 이동 속도로 치지 않는다 (복귀할 때 달리기 모션이 섞이는 것 방지)
        float speed = _playerMove.IsRootMotionActive ? 0f : _motor.HorizontalSpeed;
        _animator.SetFloat(PlayerAAnimNames.Param.Speed.Hash, speed, _speedDampTime, PlayerTime.DeltaTime);

        // 스킬이 월드를 느리게 하는 동안 플레이어 애니메이션만 실제 시간으로 재생한다
        AnimatorUpdateMode mode = PlayerTime.IsExempt ? AnimatorUpdateMode.UnscaledTime : AnimatorUpdateMode.Normal;

        if (_animator.updateMode != mode)
            _animator.updateMode = mode;

        // 스킬 반복 구간의 가속은 Animator 속도로 반영한다 (스킬이 끝나거나 끊기면 1로 돌아간다)
        float playbackSpeed = _skill != null && _skill.IsCasting ? _skill.StepSpeed : 1f;

        // 패링 모션은 발사 시점 전까지 빠르게 재생한다
        if (_parry != null)
            playbackSpeed *= _parry.PlaybackSpeed;

        // 기절 모션(시작 + 끝)은 기절 시간 안에 끝나도록 빠르게 재생한다
        if (_stun != null && _stun.IsStunned)
            playbackSpeed *= _stunPlaybackSpeed;

        // 타이밍 회피 강화 공격이 한 발마다 플레이어를 잠깐 느리게 할 때 애니메이션도 같이 느려진다
        if (PlayerTime.IsExempt)
            playbackSpeed *= PlayerTime.Scale;

        if (!Mathf.Approximately(_animator.speed, playbackSpeed))
            _animator.speed = playbackSpeed;

        _animator.SetBool(PlayerAAnimNames.Param.Grounded.Hash, _motor.IsGroundedStable);
        _animator.SetFloat(PlayerAAnimNames.Param.VerticalSpeed.Hash, _motor.VerticalVelocity);
    }

    // 전투 중 타이밍 회피에 성공한 순간 구르기를 뒤돌아 구르는 모션으로 바꾼다 (평소 전투 회피는 앞구르기)
    private void OnEvadeJudged(float elapsed, bool success)
    {
        if (!success || !_dodge.IsCombatDodge)
            return;

        // 회피 트리거가 아직 소비되기 전이면 Any State 전환이 뒤늦게 앞구르기로 덮어쓴다 -> 트리거를 지우고, 상태가 확실히 바뀔 때까지 LateUpdate에서 확인한다
        _perfectRollPending = true;
        _perfectRollDeadline = Time.unscaledTime + 0.4f;
        TryApplyPerfectRoll();

        // 대시 길이를 뒤돌아 구르는 클립 길이로 다시 알려 준다 (앞구르기보다 길어서 중간에 끊기지 않게)
        _dodge.SetAnimationLength(_measurer.Measure(Animator.StringToHash("DodgePerfectRoll")));
    }

    private void TryApplyPerfectRoll()
    {
        if (!_perfectRollPending)
            return;

        if (Time.unscaledTime > _perfectRollDeadline)
        {
            _perfectRollPending = false;
            return;
        }

        int rollHash = Animator.StringToHash("DodgePerfectRoll");
        AnimatorStateInfo current = _animator.GetCurrentAnimatorStateInfo(0);

        if (current.shortNameHash == rollHash && !_animator.IsInTransition(0))
        {
            _perfectRollPending = false;
            return;
        }

        if (_animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).shortNameHash == rollHash)
            return;

        _animator.ResetTrigger(PlayerAAnimNames.Param.Dodge.Hash);
        _animator.CrossFadeInFixedTime(rollHash, 0.05f);
    }

    // 순간 이벤트: 구독으로 받기(push)
    private void OnDodgeStarted()
    {
        _perfectRollPending = false;
        // 블렌드 트리가 같은 프레임에 올바른 클립을 고르도록 트리거보다 먼저 값을 넣는다
        _animator.SetFloat(PlayerAAnimNames.Param.DodgeForward.Hash, _dodge.IsForwardDodge ? 1f : 0f);

        Vector2 local = _dodge.LocalDodgeDirection;
        _animator.SetFloat(PlayerAAnimNames.Param.DodgeX.Hash, local.x);
        _animator.SetFloat(PlayerAAnimNames.Param.DodgeY.Hash, local.y);
        // 회피 상태를 트리거 대신 바로 재생한다. 다른 모션으로 섞이는 중(이동 모션 전환, 공격이 끝나 돌아가는 중 등)이면 Any State 전환이 끼어들지 못해
        // 회피 모션이 늦게 시작하고, 길이도 섞이는 도착 상태(이동 모션 1.8초)로 잘못 재서 회피가 끝났는데도 한참 멈춰 있게 되기 때문이다
        int dodgeState = Animator.StringToHash(_dodge.IsCombatDodge ? "DodgeCombat" : "DodgePeace");

        _animator.ResetTrigger(PlayerAAnimNames.Param.Dodge.Hash);
        _animator.CrossFadeInFixedTime(dodgeState, 0f);   // 섞는 시간이 있으면 도착 상태의 클립 가중치가 0이라 길이를 못 잰다
        // 직전 회피 모션에서 빠져나가는 중에 다시 회피하면, 같은 상태를 다시 시작한 첫 갱신에는 클립 정보가 비어 있다.
        // 한 번 먼저 갱신해 두고 잰다
        _animator.Update(0.001f);

        // 행동의 길이는 애니메이션이 정한다: 재생될 상태의 실제 길이를 대시에 알려 준다
        _dodge.SetAnimationLength(_measurer.Measure(dodgeState));
    }

    // 대시 후반에 이동 입력으로 끊겼다 -> 남은 대시 모션을 기다리지 않고 이동 모션으로 복귀
    private void OnDodgeCanceledByMove()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _dodgeCancelFadeTime);
    }

    // 패링 성공: 현재 모션 위에 패링 모션을 상태 이름으로 직접 재생한다 (공격, 대시 모션을 끊는다)
    private void OnParryStarted(ParrySignal signal, ParryInput input)
    {
        PlayerAParryStatData.ParryProfile parry = _parry.ActiveProfile;
        int stateHash = Animator.StringToHash(parry.StateName);

        _animator.CrossFadeInFixedTime(stateHash, parry.CrossFade);
        _parry.SetAnimationLength(_measurer.Measure(stateHash));
    }

    // 패링 모션이 끝까지 갔거나 입력으로 끊겼다 -> 이동 모션으로 복귀
    private void OnParryEnded()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _dodgeCancelFadeTime);
    }

    // 퇴장/등장: 현재 모션 위에 해당 모션을 상태 이름으로 직접 재생한다
    private void OnTransitionStarted()
    {
        PlayerAPartyStatData.TransitionProfile profile = _transition.ActiveProfile;
        int stateHash = Animator.StringToHash(profile.StateName);

        _animator.CrossFadeInFixedTime(stateHash, profile.CrossFade);
        _transition.SetAnimationLength(_measurer.Measure(stateHash));
    }

    // 등장이 끝까지 갔거나 이동 입력으로 끊겼다 -> 이동 모션으로 복귀 (퇴장은 이어서 캐릭터가 사라지므로 복귀하지 않는다)
    private void OnTransitionEnded(bool entering)
    {
        if (entering)
            _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _dodgeCancelFadeTime);
    }

    // 피격: 현재 모션 위에 피격 모션을 상태 이름으로 직접 재생한다 (다른 행동 모션을 끊는다)
    private void OnHitStarted()
    {
        PlayerAHealthStatData.HitProfile hit = _hitReaction.ActiveProfile;
        int stateHash = Animator.StringToHash(_hitReaction.ActiveStateName);

        _animator.CrossFadeInFixedTime(stateHash, hit.CrossFade);
        _hitReaction.SetAnimationLength(_measurer.Measure(stateHash));
    }

    // 기절: 시작 모션을 재생하면 Animator가 끝 모션으로 이어 간다. 두 클립 길이의 합이 기절 시간이 되도록 재생 속도를 정한다
    private void OnStunStarted()
    {
        _animator.CrossFadeInFixedTime(Animator.StringToHash(_stun.StartStateName), _stun.CrossFade);

        float clipLength = GetClipLength(_stun.StartClipName) + GetClipLength(_stun.EndClipName);
        _stunPlaybackSpeed = clipLength > 0f ? clipLength / _stun.ActiveStunDuration : 1f;
    }

    private void OnStunEnded()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _dodgeCancelFadeTime);
    }

    private float GetClipLength(string clipName)
    {
        foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
        {
            if (clip.name == clipName)
                return clip.length;
        }

        Debug.LogWarning($"기절 클립 '{clipName}'을 Animator에서 찾지 못해 재생 속도를 맞추지 못합니다.", this);

        return 0f;
    }

    // 경직이 끝까지 갔거나 입력으로 끊겼다 -> 이동 모션으로 복귀
    private void OnHitEnded()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _dodgeCancelFadeTime);
    }

    // 사망: 진행 중이던 모션 위에 사망 모션을 재생한다. 끝나면 마지막 자세로 멈춰 있는다 (Dead 상태에서 나가는 전환이 없다)
    private void OnDied()
    {
        _animator.speed = 1f;
        _animator.CrossFadeInFixedTime(PlayerAAnimNames.State.Dead.Hash, _deathFadeTime);
    }

    // 부활: 이동 모션으로 돌아온다
    private void OnRevived()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _reviveFadeTime);
    }

    // 타이밍 대시 성공: 대시 모션 위에 추가 모션을 상태 이름으로 직접 재생한다
    private void OnPerfectDodgeStarted()
    {
        PlayerADodgeStatData.PerfectDodgeProfile perfect = _dodge.ActivePerfect;
        int stateHash = Animator.StringToHash(perfect.StateName);

        _animator.CrossFadeInFixedTime(stateHash, perfect.CrossFade);
        _dodge.SetAnimationLength(_measurer.Measure(stateHash));
    }

    // 추가 모션이 끝까지 재생됐거나 이동 입력으로 끊겼다 -> 이동 모션으로 복귀
    private void OnPerfectDodgeEnded()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _dodgeCancelFadeTime);
    }

    // 공격은 트리거/전환 대신 상태를 직접 재생한다 (Has Exit Time 지연이 없다)
    private void OnAttackStarted(int stepIndex)
    {
        int stateHash = Animator.StringToHash(_attack.GetStateName(stepIndex));

        _animator.CrossFadeInFixedTime(stateHash, _attack.GetCrossFade(stepIndex));
        _attack.SetAnimationLength(_measurer.Measure(stateHash));
    }

    // 콤보가 이어지지 않고 끝났을 때만 호출된다 -> 이동 모션으로 복귀
    private void OnAttackEnded()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _attackEndFadeTime);
    }

    // 스킬 단계도 공격처럼 상태를 직접 재생한다
    private void OnSkillStepStarted(int stepIndex)
    {
        int stateHash = Animator.StringToHash(_skill.GetStateName(stepIndex));

        float crossFade = _skill.GetCrossFade(stepIndex);

        _animator.speed = _skill.StepSpeed;
        _animator.CrossFadeInFixedTime(stateHash, crossFade);

        float length = _measurer.Measure(stateHash);

        _skill.SetAnimationLength(length);

        // 시작 지점이 있으면 (앞부분을 컷신이 보여 준 경우) 길이를 안 뒤에 그 지점부터 다시 재생한다.
        // 시작 시간(초)은 Animator 속도가 곱해져 적용되므로 속도로 나눠야 정확히 그 지점이 된다
        float start = _skill.GetStartNormalizedTime(stepIndex);

        if (start > 0f && length > 0f)
            _animator.CrossFadeInFixedTime(stateHash, crossFade, 0, start * length / Mathf.Max(0.0001f, _skill.StepSpeed));
    }

    // 마지막 단계까지 끝났을 때만 호출된다 -> 이동 모션으로 복귀
    private void OnSkillEnded()
    {
        _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _skillEndFadeTime);
    }

    // 공중 점프(더블점프): 상태를 직접 재생한다. 이동은 코드가 하므로 길이는 필요 없다
    private void OnAirJumped()
    {
        _animator.CrossFadeInFixedTime(PlayerAAnimNames.State.DoubleJump.Hash, _doubleJumpFadeTime);
    }

    // 이동 모션 중일 때만 일반/전투 이동 모션을 바꾼다
    // (공격, 대시, 점프 중이면 그 행동이 끝날 때 맞는 쪽으로 돌아간다)
    private void OnCombatStateChanged(PlayerAState.CombatState next)
    {
        _animator.SetBool(PlayerAAnimNames.Param.InCombat.Hash, next == PlayerAState.CombatState.Combat);

        if (IsInLocomotion)
            _animator.CrossFadeInFixedTime(CurrentLocomotionHash, _locomotionSwitchFadeTime);
    }

    // Animation Event용 (클립에서 이름으로 호출)
    public void OnAttackHit() => AttackHit?.Invoke();
    public void OnFire(int muzzleIndex) => FireRequested?.Invoke(muzzleIndex);
    public void OnFeel(string cueName) => FeelEventRequested?.Invoke(cueName);

    // 코드가 쓰는 파라미터와 상태가 Controller에 있는지 확인하고, 빠진 것을 한 번에 경고한다.
    // 레이어 자체가 없는 경우는 각 레이어 스크립트가 따로 경고하므로 여기서는 레이어 안의 상태만 본다
    private void ValidateController()
    {
        if (_animator.runtimeAnimatorController == null)
        {
            Debug.LogWarning("Animator에 Controller가 연결되지 않았습니다.", this);
            return;
        }

        var missing = new List<string>();

        var parameterHashes = new HashSet<int>();
        foreach (AnimatorControllerParameter parameter in _animator.parameters)
            parameterHashes.Add(parameter.nameHash);

        foreach (AnimatorName parameter in PlayerAAnimNames.Param.All)
        {
            if (!parameterHashes.Contains(parameter.Hash))
                missing.Add($"파라미터 '{parameter}'");
        }

        CheckState(0, PlayerAAnimNames.State.NormalLocomotion, missing);
        CheckState(0, PlayerAAnimNames.State.CombatLocomotion, missing);

        if (_jump != null)
            CheckState(0, PlayerAAnimNames.State.DoubleJump, missing);

        if (_death != null)
            CheckState(0, PlayerAAnimNames.State.Dead, missing);

        if (_dodge != null)
        {
            CheckPerfectDodgeState(PlayerAStat.Dodge.Peace.Perfect, missing);
            CheckPerfectDodgeState(PlayerAStat.Dodge.Combat.Perfect, missing);
        }

        if (_parry != null && !string.IsNullOrEmpty(PlayerAStat.Parry.AttackParry.StateName))
            CheckState(0, new AnimatorName(PlayerAStat.Parry.AttackParry.StateName), missing);

        if (_transition != null)
        {
            if (!string.IsNullOrEmpty(PlayerAStat.Party.Exit.StateName))
                CheckState(0, new AnimatorName(PlayerAStat.Party.Exit.StateName), missing);

            if (!string.IsNullOrEmpty(PlayerAStat.Party.Entrance.StateName))
                CheckState(0, new AnimatorName(PlayerAStat.Party.Entrance.StateName), missing);

            if (!string.IsNullOrEmpty(PlayerAStat.Party.CombatEntrance.StateName))
                CheckState(0, new AnimatorName(PlayerAStat.Party.CombatEntrance.StateName), missing);

            if (!string.IsNullOrEmpty(PlayerAStat.Party.ParryEntrance.StateName))
                CheckState(0, new AnimatorName(PlayerAStat.Party.ParryEntrance.StateName), missing);
        }

        if (_hitReaction != null && !string.IsNullOrEmpty(PlayerAStat.Health.Hit.StateName))
            CheckState(0, new AnimatorName(PlayerAStat.Health.Hit.StateName), missing);

        if (_hitReaction != null && PlayerAStat.Health.Hit.LightStateNames != null)
        {
            foreach (string stateName in PlayerAStat.Health.Hit.LightStateNames)
            {
                if (!string.IsNullOrEmpty(stateName))
                    CheckState(0, new AnimatorName(stateName), missing);
            }
        }

        if (_stun != null)
        {
            CheckState(0, new AnimatorName(_stun.StartStateName), missing);
            CheckState(0, new AnimatorName(_stun.EndStateName), missing);
        }

        if (_attack != null)
        {
            foreach (string stateName in _attack.GetAllStateNames())
                CheckState(0, new AnimatorName(stateName), missing);
        }

        if (_skill != null)
        {
            foreach (string stateName in _skill.GetAllStateNames())
                CheckState(0, new AnimatorName(stateName), missing);
        }

        int upperBody = _animator.GetLayerIndex(PlayerAAnimNames.Layer.UpperBody.Name);
        if (upperBody >= 0)
            CheckState(upperBody, PlayerAAnimNames.State.CombatExit, missing);

        if (missing.Count == 0)
            return;

        var message = new StringBuilder("Animator Controller에 코드가 쓰는 이름이 없습니다. PlayerAAnimNames 또는 Animator를 확인하세요:");
        foreach (string item in missing)
            message.Append("\n - ").Append(item);

        Debug.LogWarning(message.ToString(), this);
    }

    private void CheckPerfectDodgeState(PlayerADodgeStatData.PerfectDodgeProfile perfect, List<string> missing)
    {
        if (perfect != null && perfect.Enabled && !string.IsNullOrEmpty(perfect.StateName))
            CheckState(0, new AnimatorName(perfect.StateName), missing);
    }

    private void CheckState(int layer, AnimatorName state, List<string> missing)
    {
        string entry = $"상태 '{state}' (레이어 {_animator.GetLayerName(layer)})";

        if (!_animator.HasState(layer, state.Hash) && !missing.Contains(entry))
            missing.Add(entry);
    }
}
