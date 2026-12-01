using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// PlayerA의 파티 접점. 입력 핸들러와 카메라 소유권을 켜고 끄고, 퇴장/등장을 PlayerAPartyTransition에 맡긴다.
// 입력을 끄는 건 핸들러뿐이다: 행동 컴포넌트와 이동 컴포넌트는 그대로 두므로 진행 중인 행동은 끝까지 돌아간다
// (입력이 0이 되므로 이동으로 끊기지 않고, 길이만큼 진행한 뒤 스스로 끝난다).
// 패링 타이밍 교체: 이전 캐릭터의 패링 구간을 닫고(TakeSwitchSnapshot), 새 캐릭터가 패링 등장을 하고 도착하면 반격 공격을 한다.
// 전투/패링 교체: 이전 캐릭터가 공격하면 잡을 타겟을 새 캐릭터가 이어받아 락온한다.
public class PlayerAPartyMember : MonoBehaviour, IPartyMember, IPartySwitchGate
{
    [Header("References (필수)")]
    [SerializeField] private PlayerInputHandler _inputHandler;
    [SerializeField] private PlayerAState _playerState;
    [SerializeField] private PlayerALook _look;
    [SerializeField] private CinemachineCamera _camera;
    [SerializeField] private PlayerAPartyTransition _transition;
    [Tooltip("체크포인트 부활 때 부활 위치로 순간이동한다")]
    [SerializeField] private PlayerAMotor _motor;

    [Header("References (선택: 비면 해당 기능이 빠진다)")]
    [Tooltip("타겟을 잡았는지 읽고 이어준다 (전투 교체, 타겟 이어받기). 비어 있으면 전투 교체가 나오지 않는다")]
    [SerializeField] private PlayerATarget _target;
    [Tooltip("죽었는지 읽고 죽은 순간을 매니저에게 알린다 (자동 교체, 전멸 처리). 비어 있으면 죽음을 알리지 못한다")]
    [SerializeField] private PlayerAHealth _health;
    [Tooltip("부활을 맡는다 (체력, 스킬 쿨타임 초기화). 비워 두면 같은 오브젝트에서 찾는다. 없으면 되살릴 수 없다")]
    [SerializeField] private PlayerADeath _death;
    [Tooltip("스킬 연출 카메라. 조작을 놓을 때 화면을 양보한다 (스킬 중에 교체해도 새 캐릭터의 카메라로 넘어간다). 비어 있으면 스킬 카메라가 끝날 때까지 화면을 잡고 있는다")]
    [SerializeField] private SkillCameraFocus _skillCamera;
    [Tooltip("패링 구간을 읽는다. 비어 있으면 패링 타이밍 교체가 되지 않는다")]
    [SerializeField] private PlayerAParry _parry;
    [Tooltip("패링 등장 뒤 반격 공격을 한다. 비어 있으면 반격 없이 등장만 한다")]
    [SerializeField] private PlayerAAttack _attack;
    [Tooltip("교체로 빠지는 동안(하던 행동을 마치는 중부터 퇴장이 끝날 때까지) 무적으로 만든다. 비어 있으면 그동안 공격을 받을 수 있다")]
    [SerializeField] private PlayerAHurtbox _hurtbox;

    // 조작 중일 때 / 아닐 때 카메라 우선순위. 스킬 연출 카메라(SkillCameraFocus의 shotPriority, 기본 20)보다는 낮게 둔다.
    // CinemachineCamera의 Priority 항목이 켜져 있어야 값이 쓰인다
    [Header("Camera")]
    [SerializeField] private int _controlledPriority = 10;
    [SerializeField] private int _idlePriority = 0;

    public event Action SwitchRequested;
    public event Action Exited;
    public event Action Died;

    public Transform Transform => transform;
    public bool IsDead => _health != null && _health.IsDead;
    public bool IsBusy => _playerState != null && _playerState.IsActing;

    // 시전 중인 스킬이 교체를 막으면 교체 키가 먹히지 않는다
    public bool CanSwitchOut => _skill == null || !_skill.BlocksPartySwitch;

    private PlayerASkill _skill;
    private ParrySignal? _pendingParry;  // 패링 등장 중인 신호 (도착하면 이 신호로 패링 모션을 시작한다)

    private void Awake()
    {
        if (_death == null)
            _death = GetComponent<PlayerADeath>();

        _skill = transform.root.GetComponentInChildren<PlayerASkill>(true);

        ReportWiring(false);
        DisableCameraCollision();
    }

    // 기본 장애물 피하기는 작은 소품에도 반응해 떨리므로 끈다. 건물 벽은 CameraBuildingClamp가, 그 외 가린 물체는 PlayerAOcclusionFade가 처리한다.
    // 프리팹의 Cinemachine 설정이 어떻든 평소 카메라의 장애물 피하기를 항상 꺼 둔다
    private void DisableCameraCollision()
    {
        if (_camera != null && _camera.TryGetComponent(out CinemachineThirdPersonFollow follow))
            follow.AvoidObstacles.Enabled = false;
    }

    // 연결 상태를 한 번에 알린다. 필수가 비면 에러(교체가 동작하지 않는다), 선택이 비면 어떤 기능이 빠지는지 경고한다.
    // 인스펙터 우클릭 > "연결 검사"로 플레이 없이도 볼 수 있다
    [ContextMenu("연결 검사")]
    private void CheckWiring() => ReportWiring(true);

    private void ReportWiring(bool logWhenOk)
    {
        List<string> required = new List<string>();
        List<string> optional = new List<string>();

        if (_inputHandler == null) required.Add("Input Handler");
        if (_playerState == null) required.Add("Player State");
        if (_look == null) required.Add("Look");
        if (_camera == null) required.Add("Camera");
        if (_transition == null) required.Add("Transition");
        if (_motor == null) required.Add("Motor");

        if (_target == null) optional.Add("Target(전투 교체, 타겟 이어받기)");
        if (_health == null) optional.Add("Health(사망 자동 교체, 전멸 처리)");
        if (_death == null) optional.Add("Death(부활)");
        if (_parry == null) optional.Add("Parry(패링 타이밍 교체)");
        if (_attack == null) optional.Add("Attack(패링 반격)");
        if (_hurtbox == null) optional.Add("Hurtbox(교체로 빠지는 동안 무적)");
        if (_skillCamera == null) optional.Add("Skill Camera(스킬 중 교체 시 화면 양보)");

        if (required.Count > 0)
            Debug.LogError($"PlayerAPartyMember 필수 연결이 비어 있습니다: {string.Join(", ", required)}", this);

        if (optional.Count > 0)
            Debug.LogWarning($"PlayerAPartyMember 선택 연결이 비어 있어 해당 기능이 빠집니다: {string.Join(", ", optional)}", this);

        if (logWhenOk && required.Count == 0 && optional.Count == 0)
            Debug.Log("PlayerAPartyMember 연결이 모두 정상입니다.", this);
    }

    private void OnEnable()
    {
        if (_inputHandler != null)
            _inputHandler.SwitchPressed += HandleSwitchPressed;

        if (_health != null)
            _health.Died += HandleDied;

        if (_transition != null)
        {
            _transition.TransitionEnded += HandleTransitionEnded;
            _transition.TransitionInterrupted += HandleTransitionInterrupted;
        }

        if (_parry != null)
            _parry.AssistParryEnded += HandleAssistParryEnded;
    }

    private void OnDisable()
    {
        if (_inputHandler != null)
            _inputHandler.SwitchPressed -= HandleSwitchPressed;

        if (_health != null)
            _health.Died -= HandleDied;

        if (_transition != null)
        {
            _transition.TransitionEnded -= HandleTransitionEnded;
            _transition.TransitionInterrupted -= HandleTransitionInterrupted;
        }

        if (_parry != null)
            _parry.AssistParryEnded -= HandleAssistParryEnded;
    }

    private void HandleSwitchPressed() => SwitchRequested?.Invoke();

    private void HandleDied() => Died?.Invoke();

    // 퇴장이 끝났으면 매니저에게 알린다. 패링 등장이 끝까지 갔으면 반격 공격을 요청한다 (끊겼을 때는 하지 않는다)
    private void HandleTransitionEnded(bool entering)
    {
        if (!entering)
        {
            Exited?.Invoke();
            return;
        }

        if (!_transition.IsParryEntrance)
            return;

        // 도착한 자리에서 기본 패링 모션으로 막는다. 끝나면 HandleAssistParryEnded가 뒤로 빠지며 반격한다
        if (_parry != null && _attack != null && _pendingParry.HasValue && _parry.BeginAssistParry(_pendingParry.Value))
            return;

        if (_attack != null)
            _attack.RequestCounterAttack();
    }

    // 교체 패링 모션(막기)이 끝까지 갔으면 이어서 뒤로 빠지며 반격한다
    private void HandleAssistParryEnded()
    {
        if (_attack != null)
            _attack.RequestCounterAttack();
    }

    // 퇴장이 끊겨도 매니저가 기다리지 않도록 알린다
    private void HandleTransitionInterrupted(bool entering)
    {
        if (!entering)
            Exited?.Invoke();
    }

    // 소유권을 넘길 때는 호출하는 쪽(매니저)이 이전 캐릭터를 먼저 false로 만든 뒤 새 캐릭터를 true로 만든다
    public void SetControlled(bool controlled)
    {
        if (_inputHandler != null)
            _inputHandler.enabled = controlled;

        // 게임필은 조작 중인 본체만 낸다
        if (_playerState != null)
            _playerState.SetControlled(controlled);

        // 스킬 연출 카메라는 우선순위가 높아서 가만두면 새 캐릭터의 카메라보다 먼저 화면을 잡는다
        if (!controlled && _skillCamera != null)
            _skillCamera.Yield();

        if (_camera == null)
            return;

        PrioritySettings priority = _camera.Priority;
        priority.Value = controlled ? _controlledPriority : _idlePriority;
        _camera.Priority = priority;
    }

    public void GetView(out float yaw, out float pitch)
    {
        yaw = _look != null ? _look.Yaw : 0f;
        pitch = _look != null ? _look.Pitch : 0f;
    }

    public void SetView(float yaw, float pitch)
    {
        if (_look != null)
            _look.SetView(yaw, pitch);
    }

    // 열려 있는 패링 구간은 닫으면서 신호를 돌려주고, 지금 공격하면 잡을 타겟(락온 중이면 그 타겟)을 돌려준다.
    // 타겟이 없으면(후보도 없으면) 아무것도 잡지 않는다
    public PartySwitchSnapshot TakeSwitchSnapshot()
    {
        ParrySignal? parry = null;

        if (_parry != null && _parry.TryConsumeWindow(out ParrySignal signal))
            parry = signal;

        ITargetable target = _target != null && _target.TryAcquire() ? _target.Current : null;

        return new PartySwitchSnapshot(parry, target);
    }

    public void BeginExit(Vector3 direction)
    {
        // 시작하지 못하면(죽었거나 다른 행동 중) 기다리지 않도록 바로 끝났다고 알린다
        if (_transition == null || !_transition.BeginExit(direction))
            Exited?.Invoke();
    }

    public void BeginEntrance(PartyEntranceRequest request)
    {
        _pendingParry = request.Kind == PartySwitchKind.Parry ? request.Parry : null;

        if (_transition == null || !_transition.BeginEntrance(request.Destination, request.Direction, request.Kind, request.Parry))
        {
            Debug.LogWarning("등장을 시작하지 못했습니다 (죽었거나 다른 행동 중). 위치를 옮기지 않습니다.", this);
            return;
        }

        // 교체 지원 패링: 직접 패링처럼 그 적의 공격을 막고 적에게 알린다
        if (request.Kind == PartySwitchKind.Parry && request.Parry.HasValue && _parry != null)
            _parry.RegisterAssistParry(request.Parry.Value);

        if (request.Target != null && _target != null)
            _target.Lock(request.Target);
    }

    // 죽어 있으면 되살린다 (체력 가득, 스킬 쿨타임 초기화)
    public void Revive()
    {
        if (_death != null)
            _death.Revive();
    }

    public void SetInvincible(bool invincible)
    {
        if (_hurtbox != null)
            _hurtbox.SetInvincibleHold(invincible);
    }

    public void PlaceAt(Vector3 position, float yaw)
    {
        if (_motor != null)
            _motor.Teleport(position);

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        SetView(yaw, 0f);
    }
}
