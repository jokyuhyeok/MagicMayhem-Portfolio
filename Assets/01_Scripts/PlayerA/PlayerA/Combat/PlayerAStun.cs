using System;
using UnityEngine;

// 기절: 결계 등에 닿았을 때 기절 모션(시작 -> 끝)을 이어서 정해진 시간 안에 재생하고 그동안 제자리에 세운다.
// 피해, 무적, 넉백은 하지 않는다 (모션과 경직만). 부르는 쪽은 IStunReceiver(PlayerAHurtbox)나 Play()를 쓴다.
// 시작/끝 두 모션은 Animator에서 StunStart -> StunEnd로 이어져 있고, 전체가 duration에 끝나도록 PlayerAAnimController가 재생 속도를 맞춘다.
// 소유권, 이동 제어, 길이, 경과 시간은 PlayerAAction이 맡는다. 피격보다 우선해서 기절 중에는 피격 모션이 끼어들지 않는다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Hit)]
public class PlayerAStun : PlayerAAction, IStunReceiver
{
    [Tooltip("기절 모션 전체(시작 + 끝)를 재생하는 시간(초). 두 모션이 이 시간에 끝나도록 빠르게 재생한다")]
    [SerializeField, Min(0.1f)] private float _duration = 1.5f;

    [Header("Animation")]
    [Tooltip("Animator 기본 레이어의 기절 시작 모션 상태 이름. 이 상태가 끝나면 Animator가 끝 모션 상태로 이어 간다")]
    [SerializeField] private string _startStateName = "StunStart";
    [Tooltip("기절 끝 모션 상태 이름")]
    [SerializeField] private string _endStateName = "StunEnd";
    [Tooltip("재생 속도를 맞출 때 길이를 읽는 클립 이름 (각 상태가 쓰는 클립)")]
    [SerializeField] private string _startClipName = "stun_start";
    [SerializeField] private string _endClipName = "stun_end";
    [Tooltip("현재 모션에서 기절 시작 모션으로 섞이는 시간(초)")]
    [SerializeField, Min(0f)] private float _crossFade = 0.05f;

    // 기절이 시작될 때 (애니메이션이 모션을 재생한다) / 끝났을 때 (이동 모션으로 돌려보낸다. 다른 행동이 가져간 경우는 불리지 않는다)
    public event Action StunStarted;
    public event Action StunEnded;

    public bool IsStunned => IsRunning;
    public string StartStateName => _startStateName;
    public string EndStateName => _endStateName;
    public string StartClipName => _startClipName;
    public string EndClipName => _endClipName;
    public float CrossFade => _crossFade;
    // 이번 기절의 전체 시간(초)
    public float ActiveStunDuration => ActiveDuration;

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Stun;
    protected override float EndNormalizedTime => 1f;

    // 기절을 시작한다. duration이 0 이하면 기본 시간을 쓴다. 시작했으면 true
    public bool Play(float duration = 0f)
    {
        if (!isActiveAndEnabled || !TryAcquire())
            return false;

        Motor.ClearImpulse();
        Run(PlayerAMoveControl.Code(Motor.Forward, rotateBody: false));
        SetAnimationLength(duration > 0f ? duration : _duration);
        PlayerState.NotifyCombatAction();

        StunStarted?.Invoke();
        ResolveAnimationLength("기절");
        return true;
    }

    public bool ReceiveStun(float duration = 0f) => Play(duration);

    private void Update()
    {
        if (!IsRunning)
            return;

        if (HasPassed(1f))
        {
            Finish();
            StunEnded?.Invoke();
            return;
        }

        Tick();
    }

    protected override void OnInterrupted()
    {
        Motor.ClearImpulse();
    }
}
