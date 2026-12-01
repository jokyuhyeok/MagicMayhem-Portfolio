using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// B의 파티 접점 (A의 PlayerAPartyMember와 같은 모양). 파티 매니저(PartyManager)는 B 내부를 모르고 여기만 부른다
// 조작을 켜고 끄는 건 입력(PlayerBInputHandler.SetControlled)과 카메라 우선순위뿐이다
//   행동·이동 컴포넌트는 그대로 두므로 진행 중인 공격은 끝까지 돌아간다 (입력이 0이 되어 이동으로 끊기지 않는다)
// 퇴장·등장 동작은 PlayerBPartyTransition에 맡긴다
//
// 매니저가 하는 일과 여기서 하는 일
//   교체 키: B 입력의 교체 키 → SwitchRequested로 매니저에게 알린다
//   하던 공격 마무리: 매니저가 IsBusy(행동 중)가 false가 될 때까지 기다렸다가 BeginExit을 부른다
//   퇴장 보호: 매니저가 교체 순간부터 퇴장이 끝날 때까지 SetInvincible(true)를 건다
//   사망: PlayerBDeath의 Died → 매니저가 살아 있는 캐릭터로 자동 교체하거나 전멸 처리
//   타겟 이어받기: 교체 순간 B가 노리던 적(고정 대상, 없으면 사거리 안 가장 가까운 적)을 넘기고, 들어올 때 받은 적을 고정한다
//   교체지원 패링 (등장 + 무적 + 받아치기, 그 뒤 공격 입력 시 지원 돌격)
//     떠날 때: 패링 구간(PlayerBParryWindow)이 열려 있으면 닫고 신호를 넘긴다 → 매니저가 패링 교체로 판단. B는 그 자리에서 바로 사라진다
//     들어올 때: 신호를 보낸 적 바로 앞으로 빠르게 들어와, 그 적을 고정하고 반격 스킬(_parryCounter)을 쓴다
//       반격 스킬: 받아치기(막고 밀림)는 자동, 그 뒤 좌클릭을 누르면 지원 돌격, 안 누르면 돌격 없이 끝 (데이터의 WaitForAttack 조각)
public class PlayerBPartyMember : MonoBehaviour, IPartyMember
{
    [Header("References (필수)")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [SerializeField] private PlayerBActionOwner _actionOwner;
    [SerializeField] private PlayerBLook _look;
    [SerializeField] private CinemachineCamera _camera; // B의 평소 카메라
    [SerializeField] private PlayerBPartyTransition _transition;

    [Header("References (선택: 비면 해당 기능이 빠진다)")]
    [Tooltip("죽은 순간을 매니저에게 알린다 (자동 교체, 전멸 처리). 비어 있으면 죽음을 알리지 못한다")]
    [SerializeField] private PlayerBDeath _death;
    [Tooltip("노리던 적을 넘기고 받은 적을 고정한다 (전투 교체). 비어 있으면 전투 교체가 나오지 않는다")]
    [SerializeField] private PlayerBLockOn _lockOn;
    [Tooltip("교체로 빠지는 동안 무적으로 만든다. 비어 있으면 그동안 공격을 받을 수 있다")]
    [SerializeField] private PlayerBHurtbox _hurtbox;
    [Tooltip("스킬 연출 카메라. 조작을 놓을 때 화면을 양보한다 (스킬 중에 교체해도 새 캐릭터의 카메라로 넘어간다)")]
    [SerializeField] private PlayerBSkillCameraFocus _skillCamera;
    [Tooltip("패링 구간을 읽는다. 비어 있으면 B가 떠날 때 패링 교체가 되지 않는다")]
    [SerializeField] private PlayerBParryWindow _parryWindow;
    [Tooltip("패링 등장 뒤 쓰는 반격 스킬 (Slot = None). 받아치기 뒤 공격 입력 시 지원 돌격. 비어 있으면 등장만 한다")]
    [SerializeField] private PlayerBSkill _parryCounter;

    [Header("Switch")]
    [Tooltip("고정 대상이 없을 때 이 거리(m) 안의 가장 가까운 적을 다음 캐릭터에게 넘긴다 (임시값)")]
    [SerializeField, Min(0f)] private float _targetHandOverRange = 6f;

    // 조작 중일 때 / 아닐 때 카메라 우선순위 (A와 같은 값). 스킬 연출 카메라보다 낮게 두자
    [Header("Camera")]
    [SerializeField] private int _controlledPriority = 10;
    [SerializeField] private int _idlePriority = 0;

    private bool _leavingByParry;      // 이번 교체가 패링 타이밍이었나 (퇴장을 바로 사라지기로)
    private ITargetable _parryEnemy;   // 패링 등장 때 받아칠 적 (신호를 보낸 적)

    public event Action SwitchRequested;
    public event Action Exited;
    public event Action Died;

    public Transform Transform => transform;
    public bool IsDead => _death != null && _death.IsDead;
    public bool IsBusy => _actionOwner != null && _actionOwner.CurrentAction != PlayerBActionType.None;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_actionOwner == null) _actionOwner = GetComponent<PlayerBActionOwner>();
        if (_look == null) _look = GetComponent<PlayerBLook>();
        if (_transition == null) _transition = GetComponent<PlayerBPartyTransition>();
        if (_death == null) _death = GetComponent<PlayerBDeath>();
        if (_lockOn == null) _lockOn = GetComponent<PlayerBLockOn>();
        if (_hurtbox == null) _hurtbox = GetComponent<PlayerBHurtbox>();
        if (_skillCamera == null) _skillCamera = GetComponent<PlayerBSkillCameraFocus>();
        if (_parryWindow == null) _parryWindow = GetComponent<PlayerBParryWindow>();

        ReportWiring(false);
    }

    private void OnEnable()
    {
        if (_inputHandler != null) _inputHandler.SwitchPressed += HandleSwitchPressed;
        if (_death != null) _death.Died += HandleDied;

        if (_transition != null)
        {
            _transition.TransitionEnded += HandleTransitionEnded;
            _transition.TransitionInterrupted += HandleTransitionInterrupted;
        }
    }

    private void OnDisable()
    {
        if (_inputHandler != null) _inputHandler.SwitchPressed -= HandleSwitchPressed;
        if (_death != null) _death.Died -= HandleDied;

        if (_transition != null)
        {
            _transition.TransitionEnded -= HandleTransitionEnded;
            _transition.TransitionInterrupted -= HandleTransitionInterrupted;
        }
    }

    // --------------------- 매니저가 부르는 함수 (IPartyMember) ----------------------------------

    // 매니저는 이전 캐릭터를 먼저 false로 만든 뒤 새 캐릭터를 true로 만든다
    public void SetControlled(bool controlled)
    {
        if (_inputHandler != null) _inputHandler.SetControlled(controlled);

        // 스킬 연출 카메라는 우선순위가 높아서 가만두면 새 캐릭터의 카메라보다 먼저 화면을 잡는다
        if (!controlled && _skillCamera != null) _skillCamera.Yield();

        if (_camera == null) return;

        PrioritySettings priority = _camera.Priority;
        priority.Value = controlled ? _controlledPriority : _idlePriority;
        _camera.Priority = priority;
    }

    public void GetView(out float yaw, out float pitch)
    {
        yaw = _look != null ? _look.Yaw : transform.eulerAngles.y;
        pitch = _look != null ? _look.Pitch : 0f;
    }

    public void SetView(float yaw, float pitch)
    {
        if (_look != null) _look.SetView(yaw, pitch);
    }

    // 교체 키를 누른 순간 한 번: 열린 패링 구간은 닫으면서 신호를, 그리고 노리던 적을 돌려준다
    public PartySwitchSnapshot TakeSwitchSnapshot()
    {
        ParrySignal? parry = null;

        if (_parryWindow != null && _parryWindow.TryConsumeWindow(out ParrySignal signal)) parry = signal;

        _leavingByParry = parry.HasValue;

        ITargetable target = null;

        if (_lockOn != null && _lockOn.HasTarget) target = _lockOn.Current;
        else target = PlayerBTargetFinder.FindNearest(transform.position, _targetHandOverRange);

        return new PartySwitchSnapshot(parry, target);
    }

    public void BeginExit(Vector3 direction)
    {
        bool parried = _leavingByParry;
        _leavingByParry = false;

        // 시작하지 못하면(죽었거나 다른 행동 중) 매니저가 기다리지 않도록 바로 끝났다고 알린다
        if (_transition == null || !_transition.BeginExit(direction, parried)) Exited?.Invoke();
    }

    public void BeginEntrance(PartyEntranceRequest request)
    {
        // 패링 교체: 신호를 보낸 적 (적이 아니거나 사라졌으면 null → 일반 등장)
        Transform parrySource = null;
        _parryEnemy = null;

        if (request.Kind == PartySwitchKind.Parry && request.Parry.HasValue && request.Parry.Value.Source != null)
        {
            _parryEnemy = request.Parry.Value.Source.GetComponentInParent<ITargetable>();
            parrySource = request.Parry.Value.Source.transform;
        }

        if (_transition == null || !_transition.BeginEntrance(request.Destination, request.Direction, request.Kind, parrySource))
        {
            Debug.LogWarning("PlayerB가 등장을 시작하지 못했습니다 (죽었거나 다른 행동 중). 위치를 옮기지 않습니다.", this);
            _parryEnemy = null;
            return;
        }

        // 교체 지원 패링: 그 적의 공격을 막고 적에게 알린다
        if (request.Kind == PartySwitchKind.Parry && request.Parry.HasValue && _hurtbox != null)
            _hurtbox.RegisterAssistParry(request.Parry.Value);

        // 고정: 받아칠 적이 우선, 없으면 이어받은 적
        ITargetable lockTarget = _parryEnemy ?? request.Target;

        if (lockTarget != null && _lockOn != null) _lockOn.Lock(lockTarget);
    }

    // 죽어 있으면 되살린다 (체력 가득)
    public void Revive()
    {
        if (_death != null) _death.Revive();
    }

    public void SetInvincible(bool invincible)
    {
        if (_hurtbox != null) _hurtbox.SetInvincibleHold(invincible);
    }

    // --------------------- 체크포인트 부활 위치 (IPartyMember) -----------------------------
    // 임시 구현: A(PlayerAPartyMember)와 같은 방식. B 담당이 정식으로 정리할 때 바꾼다

    // 발이 position에 오도록 순간이동하고, 몸과 시점을 yaw 방향으로 돌린다
    public void PlaceAt(Vector3 position, float yaw)
    {
        if (TryGetComponent(out PlayerBMotor motor)) motor.TeleportFeet(position);

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        SetView(yaw, 0f);
    }

    // --------------------- 이벤트 ---------------------------------------------------------

    private void HandleSwitchPressed()
    {
        SwitchRequested?.Invoke();
    }

    private void HandleDied()
    {
        Died?.Invoke();
    }

    // 퇴장이 끝났으면 매니저에게 알린다
    // 패링 등장이 끝까지 갔으면 받아칠 적을 다시 고정하고 반격 스킬(받아치기 → 입력 시 지원 돌격)을 쓴다
    private void HandleTransitionEnded(bool entering)
    {
        if (!entering)
        {
            Exited?.Invoke();
            return;
        }

        if (!_transition.IsParryEntrance || _parryCounter == null) return;

        if (_parryEnemy != null && _lockOn != null) _lockOn.Lock(_parryEnemy);

        _parryCounter.CastNow();
        _parryEnemy = null;
    }

    // 퇴장이 끊겨도 매니저가 기다리지 않도록 알린다
    private void HandleTransitionInterrupted(bool entering)
    {
        if (!entering) Exited?.Invoke();
    }

    // --------------------- 연결 검사 ---------------------------------------------------

    // 인스펙터 우클릭 > "연결 검사"로 플레이 없이도 볼 수 있다
    [ContextMenu("연결 검사")]
    private void CheckWiring()
    {
        ReportWiring(true);
    }

    // 필수가 비면 에러(교체가 동작하지 않는다), 선택이 비면 어떤 기능이 빠지는지 경고한다
    private void ReportWiring(bool logWhenOk)
    {
        List<string> required = new List<string>();
        List<string> optional = new List<string>();

        if (_inputHandler == null) required.Add("Input Handler");
        if (_actionOwner == null) required.Add("Action Owner");
        if (_look == null) required.Add("Look");
        if (_camera == null) required.Add("Camera");
        if (_transition == null) required.Add("Transition");

        if (_death == null) optional.Add("Death(사망 자동 교체, 전멸 처리)");
        if (_lockOn == null) optional.Add("Lock On(전투 교체, 타겟 이어받기)");
        if (_hurtbox == null) optional.Add("Hurtbox(교체로 빠지는 동안 무적)");
        if (_skillCamera == null) optional.Add("Skill Camera(스킬 중 교체 시 화면 양보)");
        if (_parryWindow == null) optional.Add("Parry Window(B가 떠날 때 패링 교체)");
        if (_parryCounter == null) optional.Add("Parry Counter(패링 등장 뒤 반격)");

        if (required.Count > 0)
        {
            Debug.LogError($"PlayerBPartyMember 필수 연결이 비어 있습니다: {string.Join(", ", required)}", this);
        }

        if (optional.Count > 0)
        {
            Debug.LogWarning($"PlayerBPartyMember 선택 연결이 비어 있어 해당 기능이 빠집니다: {string.Join(", ", optional)}", this);
        }

        if (logWhenOk && required.Count == 0 && optional.Count == 0)
        {
            Debug.Log("PlayerBPartyMember 연결이 모두 정상입니다.", this);
        }
    }
}
