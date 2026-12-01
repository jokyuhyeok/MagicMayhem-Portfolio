using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// 입력 에셋(InputActionReference가 가리키는 에셋)을 캐릭터마다 복제해서 쓴다.
// 그래서 한 캐릭터의 핸들러를 끄거나 켜도 다른 캐릭터의 입력에 영향이 없다 (교체 순서에 기대지 않는다).
// 인스펙터에는 예전처럼 InputActionReference를 연결하고, 실제 읽는 동작은 복제본의 같은 동작(id 기준)이다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Input)]
public class PlayerInputHandler : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private InputActionReference _moveAction;
    [SerializeField] private InputActionReference _lookAction;
    [SerializeField] private InputActionReference _jumpAction;

    [Header("Combat")]
    [SerializeField] private InputActionReference _attackAction;
    [SerializeField] private InputActionReference _dodgeAction;
    [SerializeField] private InputActionReference _skillAction;
    // E 다음 스킬 키들 (1, 2, 3 순서). 슬롯 번호는 E = 0, 이 배열의 첫 칸 = 1. 비어 있는 칸은 건너뛴다
    [SerializeField] private InputActionReference[] _extraSkillActions;
    [SerializeField] private InputActionReference _ultimateAction;
    // 마우스 휠클릭: 타겟팅만 한다 (연결하지 않으면 타겟팅 입력이 꺼진다)
    [SerializeField] private InputActionReference _targetAction;

    [Header("Party")]
    [SerializeField] private InputActionReference _switchAction;

    // 이 캐릭터 전용 복제본. 에셋마다 한 번만 복제한다
    private readonly List<InputActionAsset> _clones = new List<InputActionAsset>();
    private InputAction _move;
    private InputAction _look;
    private InputAction _jump;
    private InputAction _attack;
    private InputAction _dodge;
    private InputAction _skill;
    private InputAction[] _extraSkills;
    private Action<InputAction.CallbackContext>[] _extraSkillHandlers;
    private InputAction _ultimate;
    private InputAction _target;
    private InputAction _switch;
    private bool _resolved;

    public Vector2 MoveInput { get; private set; }
    public Vector2 LookInput { get; private set; }
    public bool LookInputFromMouse =>
        _look?.activeControl?.device is Mouse;

    // 켜질 때 이미 누르고 있던 공격 버튼은 한 번 떼기 전까지 누름으로 보지 않는다 (캐릭터 교체 직후 자동 공격 방지)
    private bool _attackHeldBlocked;

    // 공격 버튼을 누르고 있는 동안 true (꾹 누르기 연속 공격용)
    public bool IsAttackHeld =>
        enabled && !_attackHeldBlocked && _attack != null && _attack.IsPressed();

    // 점프 버튼을 누르고 있는 동안 true (일찍 떼면 낮게 뛰는 가변 높이용)
    public bool IsJumpHeld => enabled && _jump != null && _jump.IsPressed();

    public event Action JumpPressed;
    public event Action AttackPressed;
    public event Action DodgePressed;
    // 어느 스킬 키든 눌렸을 때 (회전 등 키 종류와 상관없는 반응용)
    public event Action SkillPressed;
    // 스킬 키가 눌렸을 때 슬롯 번호와 함께 (E = 0, 1키 = 1, 2키 = 2 ...)
    public event Action<int> SkillSlotPressed;
    public event Action UltimatePressed;
    public event Action SwitchPressed;
    public event Action TargetPressed;

    private void Awake()
    {
        ResolveActions();
    }

    private void OnDestroy()
    {
        foreach (InputActionAsset clone in _clones)
        {
            if (clone != null)
                Destroy(clone);
        }

        _clones.Clear();
    }

    // 연결된 InputActionReference를 이 캐릭터 전용 복제본의 동작으로 바꿔 잡는다
    private void ResolveActions()
    {
        if (_resolved)
            return;

        _resolved = true;

        Dictionary<InputActionAsset, InputActionAsset> clones = new Dictionary<InputActionAsset, InputActionAsset>();

        _move = Resolve(_moveAction, clones);
        _look = Resolve(_lookAction, clones);
        _jump = Resolve(_jumpAction, clones);
        _attack = Resolve(_attackAction, clones);
        _dodge = Resolve(_dodgeAction, clones);
        _skill = Resolve(_skillAction, clones);

        int extraCount = _extraSkillActions != null ? _extraSkillActions.Length : 0;

        _extraSkills = new InputAction[extraCount];
        _extraSkillHandlers = new Action<InputAction.CallbackContext>[extraCount];

        for (int i = 0; i < extraCount; i++)
        {
            int slot = i + 1;

            _extraSkills[i] = Resolve(_extraSkillActions[i], clones);
            _extraSkillHandlers[i] = context => OnSkillSlot(slot);
        }
        _ultimate = Resolve(_ultimateAction, clones);
        _target = Resolve(_targetAction, clones);
        _switch = Resolve(_switchAction, clones);
    }

    private InputAction Resolve(InputActionReference reference, Dictionary<InputActionAsset, InputActionAsset> clones)
    {
        if (reference == null || reference.action == null)
            return null;

        InputActionAsset source = reference.asset;

        if (source == null)
            return reference.action;

        if (!clones.TryGetValue(source, out InputActionAsset clone))
        {
            clone = Instantiate(source);
            clones[source] = clone;
            _clones.Add(clone);
        }

        return clone.FindAction(reference.action.id.ToString()) ?? reference.action;
    }

    private void OnEnable()
    {
        ResolveActions();

        _attackHeldBlocked = true;

        _move.Enable();
        _look.Enable();
        _jump.Enable();

        _attack.Enable();
        _dodge.Enable();
        _skill.Enable();
        _ultimate.Enable();
        _switch.Enable();

        for (int i = 0; i < _extraSkills.Length; i++)
        {
            if (_extraSkills[i] == null)
                continue;

            _extraSkills[i].Enable();
            _extraSkills[i].performed += _extraSkillHandlers[i];
        }

        if (_target != null)
        {
            _target.Enable();
            _target.performed += OnTarget;
        }
        else
        {
            Debug.LogWarning("PlayerInputHandler에 targetAction이 연결되지 않아 타겟팅 입력(휠클릭)이 꺼져 있습니다.", this);
        }

        _jump.performed += OnJump;
        _attack.performed += OnAttack;
        _dodge.performed += OnDodge;
        _skill.performed += OnSkill;
        _ultimate.performed += OnUltimate;
        _switch.performed += OnSwitch;
    }

    private void OnDisable()
    {
        _jump.performed -= OnJump;
        _attack.performed -= OnAttack;
        _dodge.performed -= OnDodge;
        _skill.performed -= OnSkill;
        _ultimate.performed -= OnUltimate;
        _switch.performed -= OnSwitch;

        for (int i = 0; i < _extraSkills.Length; i++)
        {
            if (_extraSkills[i] == null)
                continue;

            _extraSkills[i].performed -= _extraSkillHandlers[i];
            _extraSkills[i].Disable();
        }

        if (_target != null)
        {
            _target.performed -= OnTarget;
            _target.Disable();
        }

        _move.Disable();
        _look.Disable();
        _jump.Disable();

        _attack.Disable();
        _dodge.Disable();
        _skill.Disable();
        _ultimate.Disable();
        _switch.Disable();

        MoveInput = Vector2.zero;
        LookInput = Vector2.zero;
    }

    private void Update()
    {
        if (_attackHeldBlocked && !_attack.IsPressed())
            _attackHeldBlocked = false;

        MoveInput = _move.ReadValue<Vector2>();
        LookInput = _look.ReadValue<Vector2>();
    }

    private void OnJump(InputAction.CallbackContext context) => JumpPressed?.Invoke();
    private void OnAttack(InputAction.CallbackContext context) => AttackPressed?.Invoke();
    private void OnDodge(InputAction.CallbackContext context) => DodgePressed?.Invoke();
    private void OnSkill(InputAction.CallbackContext context) => OnSkillSlot(0);
    private void OnSkillSlot(int slot)
    {
        if (!IsSkillSlotUnlocked(slot)) return;

        SkillSlotPressed?.Invoke(slot);
        SkillPressed?.Invoke();
    }

    // 슬롯 1·2·3은 Q·E·R 키다. 해금되기 전에는 눌러도 반응하지 않는다 (슬롯 0은 키가 없다)
    private static bool IsSkillSlotUnlocked(int slot) =>
        slot < 1 || slot > 3 || UI.Skill.SkillUnlocks.IsUnlocked((UI.Skill.SkillKey)(slot - 1));

    private void OnUltimate(InputAction.CallbackContext context) => UltimatePressed?.Invoke();
    private void OnSwitch(InputAction.CallbackContext context) => SwitchPressed?.Invoke();
    private void OnTarget(InputAction.CallbackContext context) => TargetPressed?.Invoke();
}
