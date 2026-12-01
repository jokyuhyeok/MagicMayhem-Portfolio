using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

// ---------------------------------------
// 입력을 막는다
// 같은 이유로 여러 번 잠글 수 있다
// 예시: UI 창이 2개 열리면 UI가 두 번 잠김 -> 2번 다 풀려야 풀린다

public enum PlayerBLockReason
{
    Action, // 공격,스킬,회피,피격 중 - 이동,점프만 막는다
    UI, // 증강, 스킬창 열림 - 전부 막는다
    Switch // A와 교체 - 교체 키만 막는다
}

// -------------------------------------------------
// 키보드, 마우스 입력을 읽어서 다른 B 스크립트에 전달한다
// 
// 하는 일
// 1. 입력 읽기 : 이동(WASD), 시점(마우스) 값은 매 프레임 읽는다
// 버튼이 눌린 순간 이벤트로 알린다
//
// 2. 입력 막기 : 잠금(Lock)이 걸려 있으면 값은 0으로, 버튼 이벤트는 안 보낸다
//
// 다른 스크립트는 여기서 MoveInput을 읽거나 AttackPresseed를 구독해라
// ex) PlayerBMove: _inputHandler.MoveInput을 읽어서 이동 방향을 정한다
// ex) PlayerBAttack: InputHandler.AttackPressed += 내 함수 (구독) -> 좌클릭시 함수 호출
// ------------------------------------------------
[DefaultExecutionOrder(PlayerBExecutionOrder.Input)]
public class PlayerBInputHandler : MonoBehaviour
{
    // InputActionReference = Input Actions 파일 (PlayerBInput.inputactions)의 행동 하나를 가리키는 칸
    [Header("Movement")]
    [SerializeField] private InputActionReference _moveAction; // WASD
    [SerializeField] private InputActionReference _lookAction; // 마우스 이동
    [SerializeField] private InputActionReference _jumpAction; // Space

    [Header("Combat")]
    [SerializeField] private InputActionReference _attackAction; // 좌클릭
    [SerializeField] private InputActionReference _dodgeAction; // 우클릭
    [SerializeField] private InputActionReference _skillAction; // E

    [Tooltip("두 번째 스킬 (임시 Q = 입력 에셋의 Ultimate 액션). 비우면 두 번째 스킬 입력이 꺼진다")]
    [SerializeField] private InputActionReference _secondSkillAction;

    [Tooltip("세 번째 스킬 (임시 R = 입력 에셋의 ThirdSkill 액션). 비우면 세 번째 스킬 입력이 꺼진다")]
    [SerializeField] private InputActionReference _thirdSkillAction;

    [FormerlySerializedAs("_targetAction")] // 예전 이름. 프리팹에 연결해 둔 값을 그대로 가져온다
    [SerializeField]
    private InputActionReference _lockOnAction; // 휠 클릭

    [Header("Party")]
    [SerializeField] private InputActionReference _switchAction; // C

    [Header("State")]
    [SerializeField] private bool _isControlled = true; // 현재 B를 조작 중인가 (교체 시스템이 바꿈)

    // 이유별 잠긴 횟수
    private int _actionLockCount;
    private int _uiLockCount;
    private int _switchLockCount;

    // 장치에서 읽은 그대로의 값
    private Vector2 _rawMove;
    private Vector2 _rawLook;

    // ------------------ 지금 할 수 있는지 ----------------
    public bool CanAct => _isControlled && _uiLockCount == 0; // 공격, 회피, 스킬, 락온 버튼 가능
    public bool CanMove => CanAct && _actionLockCount == 0; // 이동 가능
    public bool CanLook => CanAct; // 카메라 시점 조정 가능
    public bool CanJump => CanMove; // 점프 가능
    public bool CanSwitch => CanAct && _switchLockCount == 0; // 교체 가능
    public bool IsControlled => _isControlled;

    // -------------- 다른 스크립트가 읽는 값 ------------------

    // 막혀 있으면 (0,0)을 돌려준다
    // 읽는 쪽은 잠금 신경 안 써도 된다
    public Vector2 MoveInput => CanMove ? _rawMove : Vector2.zero;
    public Vector2 LookInput => CanLook ? _rawLook : Vector2.zero;

    // 행동 방향을 정할 때 쓰는 이동 입력 (회피 방향 등)
    // 행동 잠금(공격 중 등)에도 읽힌다. UI가 열려 있으면 (0,0)
    public Vector2 ActionMoveInput => CanAct ? _rawMove : Vector2.zero;

    public bool IsLookFromMouse => _lookAction.action.activeControl?.device is Mouse;

    // -------------- 버튼이 눌린 순간 알려주는 이벤트 ----------------
    // 사용법 : _inputHandler.AttackPressed += 내함수;   (OnEnable에서)
    //         _inputHandler.AttackPressed -= 내함수;   (OnDisable에서, 꼭 짝으로)
    public event Action JumpPressed;
    public event Action AttackPressed;
    public event Action DodgePressed;
    public event Action SkillPressed;
    public event Action SecondSkillPressed;
    public event Action ThirdSkillPressed;
    public event Action SwitchPressed;
    public event Action LockOnPressed;

    // -------------- Unity 함수 ------------------

    // 입력을 켜고, 구독 중인 함수를 연결한다
    private void OnEnable()
    {
        _moveAction.action.Enable();
        _lookAction.action.Enable();
        _jumpAction.action.Enable();

        _attackAction.action.Enable();
        _dodgeAction.action.Enable();
        _skillAction.action.Enable();
        _switchAction.action.Enable();

        if (_lockOnAction != null)
        {
            _lockOnAction.action.Enable();
            _lockOnAction.action.performed += OnLockOn;
        }
        else
        {
            Debug.LogWarning("PlayerBInputHandler에 Lock On Action이 연결되지 않아 휠 클릭(적 고정)이 꺼져 있습니다.", this);
        }

        if (_secondSkillAction != null)
        {
            _secondSkillAction.action.Enable();
            _secondSkillAction.action.performed += OnSecondSkill;
        }

        if (_thirdSkillAction != null)
        {
            _thirdSkillAction.action.Enable();
            _thirdSkillAction.action.performed += OnThirdSkill;
        }

        // performed = 버튼이 "눌린 순간" 한 번 불린다
        _jumpAction.action.performed += OnJump;
        _attackAction.action.performed += OnAttack;
        _dodgeAction.action.performed += OnDodge;
        _skillAction.action.performed += OnSkill;
        _switchAction.action.performed += OnSwitch;
    }

    // 연결을 끊고, 입력을 끈다
    private void OnDisable()
    {
        _jumpAction.action.performed -= OnJump;
        _attackAction.action.performed -= OnAttack;
        _dodgeAction.action.performed -= OnDodge;
        _skillAction.action.performed -= OnSkill;
        _switchAction.action.performed -= OnSwitch;

        if (_lockOnAction != null)
        {
            _lockOnAction.action.performed -= OnLockOn;
            _lockOnAction.action.Disable();
        }

        if (_secondSkillAction != null)
        {
            _secondSkillAction.action.performed -= OnSecondSkill;
            _secondSkillAction.action.Disable();
        }

        if (_thirdSkillAction != null)
        {
            _thirdSkillAction.action.performed -= OnThirdSkill;
            _thirdSkillAction.action.Disable();
        }


        _moveAction.action.Disable();
        _lookAction.action.Disable();
        _jumpAction.action.Disable();

        _attackAction.action.Disable();
        _dodgeAction.action.Disable();
        _skillAction.action.Disable();
        _switchAction.action.Disable();

        // 꺼질 때 마지막 값이 남지 않게 비운다 (다시 켜졌을 때 혼자 걸어가는 것 방지)
        _rawMove = Vector2.zero;
        _rawLook = Vector2.zero;
    }

    // 매 프레임: 누르고 있는 값(WASD, 마우스)을 읽어 둔다
    private void Update()
    {
        _rawMove = _moveAction.action.ReadValue<Vector2>();
        _rawLook = _lookAction.action.ReadValue<Vector2>();
    }

    // ───────── 조작·잠금 ─────────

    // 교체 시스템이 "지금 이 캐릭터를 조작한다/안 한다"를 정한다
    // false여도 오브젝트는 켜져 있어서, 이미 시작한 공격은 끝까지 진행된다
    public void SetControlled(bool controlled)
    {
        _isControlled = controlled;
    }

    // 잠그기. 같은 이유로 여러 번 잠그면 그만큼 숫자가 쌓인다
    // 예: 공격이 시작될 때 Lock(PlayerBLockReason.Action) → 이동·점프가 막힌다
    public void Lock(PlayerBLockReason reason)
    {
        if (reason == PlayerBLockReason.Action)
        {
            _actionLockCount++;
        }
        else if (reason == PlayerBLockReason.UI)
        {
            _uiLockCount++;
        }
        else if (reason == PlayerBLockReason.Switch)
        {
            _switchLockCount++;
        }
    }

    // 풀기. 잠근 만큼 풀어야 완전히 풀린다 (Lock과 Unlock은 항상 짝으로)
    // 안 잠겨 있는데 부르면 경고만 남기고 무시한다 (숫자가 음수가 되지 않게)
    public void Unlock(PlayerBLockReason reason)
    {
        if (reason == PlayerBLockReason.Action)
        {
            if (_actionLockCount > 0)
                _actionLockCount--;
            else
                WarnUnlockWithoutLock(reason);
        }
        else if (reason == PlayerBLockReason.UI)
        {
            if (_uiLockCount > 0)
                _uiLockCount--;
            else
                WarnUnlockWithoutLock(reason);
        }
        else if (reason == PlayerBLockReason.Switch)
        {
            if (_switchLockCount > 0)
                _switchLockCount--;
            else
                WarnUnlockWithoutLock(reason);
        }
    }

    private void WarnUnlockWithoutLock(PlayerBLockReason reason)
    {
        Debug.LogWarning($"{reason} 잠금이 걸려 있지 않은데 Unlock이 호출됐습니다. Lock과 Unlock이 짝인지 확인하세요.", this);
    }

    // ───────── 버튼 → 이벤트 전달 ─────────
    // Input System이 버튼이 눌렸다고 알려 주면, 막혀 있지 않을 때만 B 스크립트들에게 다시 알린다
    // ?.Invoke() = 구독한 함수가 하나도 없으면 아무것도 안 한다 (에러 방지)

    private void OnJump(InputAction.CallbackContext context)
    {
        if (CanJump)
            JumpPressed?.Invoke();
    }

    private void OnAttack(InputAction.CallbackContext context)
    {
        if (CanAct)
            AttackPressed?.Invoke();
    }

    private void OnDodge(InputAction.CallbackContext context)
    {
        if (CanAct)
            DodgePressed?.Invoke();
    }

    // 해금되기 전의 스킬 키는 눌러도 반응하지 않는다 (E = 2층, Q = 1층, R = 3층)
    private void OnSkill(InputAction.CallbackContext context)
    {
        if (CanAct && UI.Skill.SkillUnlocks.IsUnlocked(UI.Skill.SkillKey.E))
            SkillPressed?.Invoke();
    }

    private void OnSecondSkill(InputAction.CallbackContext context)
    {
        if (CanAct && UI.Skill.SkillUnlocks.IsUnlocked(UI.Skill.SkillKey.Q))
            SecondSkillPressed?.Invoke();
    }

    private void OnThirdSkill(InputAction.CallbackContext context)
    {
        if (CanAct && UI.Skill.SkillUnlocks.IsUnlocked(UI.Skill.SkillKey.R))
            ThirdSkillPressed?.Invoke();
    }

    private void OnSwitch(InputAction.CallbackContext context)
    {
        if (CanSwitch)
            SwitchPressed?.Invoke();
    }

    private void OnLockOn(InputAction.CallbackContext context)
    {
        if (CanAct)
            LockOnPressed?.Invoke();
    }
}