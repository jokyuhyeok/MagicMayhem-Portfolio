using System;
using UnityEngine;

public class PlayerAState : MonoBehaviour, IFeelSource
{
    public enum CombatState
    {
        Peace,
        Combat
    }

    // 지금 캐릭터를 점유하고 있는 행동. 이동을 강제하는 행동(공격, 대시, 이후 스킬)은
    // 시작 전에 TryBeginAction으로 소유권을 얻어야 하고, 우선순위가 높은 행동만 끊고 들어올 수 있다.
    public enum ActionState
    {
        None,
        Attack,
        Dodge,
        Parry,
        Hit,
        Stun,
        Skill,
        Transition  // 캐릭터 교체 때의 퇴장/등장
    }

    public CombatState Current { get; private set; } = CombatState.Peace;
    public bool InCombat => Current == CombatState.Combat;

    public ActionState CurrentAction { get; private set; } = ActionState.None;
    public bool IsActing => CurrentAction != ActionState.None;

    // 죽은 상태. 죽으면 진행 중인 행동을 끝내고, 이후 어떤 행동도 시작하지 못한다 (Revive 전까지)
    public bool IsDead { get; private set; }

    // 소유자가 "후반 구간(이제 다른 행동으로 이어도 됨)"에 들어섰다고 알린 상태.
    // 이 동안에는 우선순위가 낮은 행동도 소유권을 가져갈 수 있다. 소유자가 바뀌면 자동으로 꺼진다
    public bool IsActionCancelable { get; private set; }

    // 파티에서 지금 조작 중인 캐릭터(본체)인지. 본체만 true이고 교체돼 빠지는 캐릭터는 false다. 파티 없이 혼자 쓰면 항상 true.
    // 게임필(화면 흔들림, 슬로우 등), 가린 물체 투명화처럼 "조작 중인 본체만 하는 일"의 기준이다
    public bool IsControlled { get; private set; } = true;

    [Header("Game Feel")]
    [Tooltip("VFX를 만들 기준 위치(보통 몸 중심 뼈대). 비워 두면 이 캐릭터의 Transform을 쓴다")]
    [SerializeField] private Transform _feelAnchor;
    [Tooltip("머티리얼 연출(피격 플래시 등)을 받을 대상. 비워 두면 머티리얼 연출은 건너뛴다")]
    [SerializeField] private FeelMaterialTarget _feelMaterials;

    public Transform FeelAnchor => _feelAnchor != null ? _feelAnchor : transform;
    public FeelMaterialTarget FeelMaterials => _feelMaterials;

    public event Action<bool> ControlledChanged;

    public void SetControlled(bool controlled)
    {
        if (IsControlled == controlled)
            return;

        IsControlled = controlled;

        // 교체돼 빠지면 월드 슬로우처럼 진행 중이던 눈에 보이는 연출(셰이더, 후처리 등)도 바로 줄여서 끈다
        if (!controlled)
            GameFeel.CancelVisuals(this);

        ControlledChanged?.Invoke(controlled);
    }

    public event Action<CombatState> CombatStateChanged;

    // (이전 행동, 새 행동). 소유권을 빼앗긴 쪽은 이걸 보고 자기 상태만 정리한다
    // (이동 상태는 새 소유자가 이미 바꿨으므로 건드리지 않는다)
    public event Action<ActionState, ActionState> ActionChanged;

    private float _combatTimer;

    // 공격, 피격, 적 감지 등이 이 메서드를 부르면 전투 상태가 유지/갱신된다
    public void NotifyCombatAction()
    {
        _combatTimer = PlayerAStat.Combat.CombatExitDelay;
        SetState(CombatState.Combat);
    }

    // 우선순위가 높을수록 낮은 행동을 끊을 수 있다. 같은 우선순위는 끊지 못한다.
    private static int GetPriority(ActionState action)
    {
        switch (action)
        {
            case ActionState.Attack: return 1;
            case ActionState.Dodge: return 2;
            case ActionState.Parry: return 3;  // 공격과 대시를 끊는다
            case ActionState.Hit: return 4;  // 패링과 공격, 대시를 끊는다 (스킬은 끊지 못한다: 슈퍼아머)
            case ActionState.Stun: return 5;  // 결계 기절. 피격까지 끊지만 스킬은 끊지 못한다
            case ActionState.Skill: return 5;  // 후반 취소 구간을 열지 않아 끊기지 않는다
            case ActionState.Transition: return 6;  // 가장 높다. 퇴장 중에는 아무것도 끊지 못하고, 등장은 후반 구간에서만 이동으로 끊긴다
            default: return 0;
        }
    }

    public bool CanBeginAction(ActionState next)
    {
        if (IsDead || next == ActionState.None)
            return false;

        return CurrentAction == next
            || CurrentAction == ActionState.None
            || IsActionCancelable
            || GetPriority(next) > GetPriority(CurrentAction);
    }

    // 죽는다: 진행 중인 행동을 끊고(소유자는 OnInterrupted로 자기 상태를 정리한다) 이후 행동 시작을 막는다.
    // 이동 제어는 호출하는 쪽(PlayerADeath)이 PlayerAMove.EndControl로 되돌린다
    public void Die()
    {
        if (IsDead)
            return;

        IsDead = true;
        SetAction(ActionState.None);
    }

    // 되살아난다: 다시 행동을 시작할 수 있다
    public void Revive()
    {
        IsDead = false;
    }

    // 소유자만 켜고 끌 수 있다. 소유권을 잃었으면 무시한다
    public void SetActionCancelable(ActionState owner, bool cancelable)
    {
        if (CurrentAction == owner)
            IsActionCancelable = cancelable;
    }

    // 소유권을 얻으면 true. 이미 같은 행동이면 이벤트 없이 true (콤보 이어치기 등)
    public bool TryBeginAction(ActionState next)
    {
        if (!CanBeginAction(next))
            return false;

        SetAction(next);
        return true;
    }

    // 소유자만 끝낼 수 있다. 이미 소유권을 잃었으면 false (아무것도 하지 않는다)
    public bool EndAction(ActionState owner)
    {
        if (CurrentAction != owner)
            return false;

        SetAction(ActionState.None);
        return true;
    }

    private void SetAction(ActionState next)
    {
        if (CurrentAction == next)
            return;

        ActionState previous = CurrentAction;
        CurrentAction = next;
        IsActionCancelable = false;
        ActionChanged?.Invoke(previous, next);
    }

    private void Update()
    {
        if (!InCombat)
            return;

        _combatTimer -= Time.deltaTime;

        if (_combatTimer <= 0f)
            SetState(CombatState.Peace);
    }

    private void SetState(CombatState next)
    {
        if (Current == next)
            return;

        Current = next;
        CombatStateChanged?.Invoke(next);
    }
}
