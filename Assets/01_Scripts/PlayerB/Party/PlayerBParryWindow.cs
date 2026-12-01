using System;
using UnityEngine;

// 패링 구간 (A의 PlayerAParry가 신호를 받는 부분과 같은 규칙)
// 적이 패링 가능한 공격의 예고를 시작할 때 신호(ParrySignal)를 보내면, 공격이 부딪치는 순간 뒤 허용 시간까지 "패링 구간"이 열린다.
// 패링으로 받는 것은 부딪치는 순간 앞뒤 허용 시간 안의 입력뿐이고, 그보다 일찍 누르면 이번 공격은 패링하지 못한다
//   적은 맞힐 플레이어의 GetComponentInParent<IParryReceiver>()로 신호를 보낸다 → B 몸(PlayerB)에 붙인다
// 쓰는 곳 (먼저 쓴 쪽이 구간을 닫는다)
//   교체지원 패링: 교체 키 → 파티 접점이 구간을 닫고 신호를 매니저에게 넘긴다
//   일반 공격 패링: 좌클릭 → PlayerBParry가 구간을 닫고 그 적의 공격을 막는다
public class PlayerBParryWindow : MonoBehaviour, IParryReceiver
{
    private ParrySignal _signal;
    private float _windowTimer; // 0보다 크면 구간이 열려 있다

    public bool IsWindowOpen => _windowTimer > 0f;
    // 구간이 닫히기까지 남은 시간(초) = 적이 피해를 판정하는 순간까지 (부딪치는 순간 + 허용 시간)
    public float Remaining => _windowTimer > 0f ? _windowTimer : 0f;
    // 공격이 부딪치기까지 남은 시간(초). 부딪친 뒤에는 음수다
    public float TimeToHit => _windowTimer - _signal.AcceptAfter;
    // 지금 누르면 패링으로 받아 주는지 (부딪치는 순간 앞뒤 허용 시간 안)
    public bool IsInAcceptRange => IsWindowOpen && TimeToHit <= _signal.AcceptBefore;

    // 구간이 열렸을 때 / 닫혔을 때 (시간이 지났거나 교체에 쓰였을 때)
    public event Action<ParrySignal> WindowOpened;
    public event Action WindowClosed;

    // --------------------- Unity 함수 -------------------------------------------------

    private void OnDisable()
    {
        _windowTimer = 0f;
    }

    private void Update()
    {
        if (_windowTimer <= 0f) return;

        _windowTimer -= PlayerTime.DeltaTime;

        if (_windowTimer <= 0f) CloseWindow();
    }

    // --------------------- 다른 스크립트가 부르는 함수 --------------------------------

    // 적이 부른다. 이미 열려 있으면 새 신호로 바꾼다
    public void ReceiveParrySignal(ParrySignal signal)
    {
        if (!isActiveAndEnabled || signal.Duration <= 0f) return;

        _signal = signal;
        _windowTimer = signal.Duration + signal.AcceptAfter;
        WindowOpened?.Invoke(signal);
    }

    // 허용 시간 안이면 구간을 닫고 신호(부딪치기까지 남은 시간으로 바꾼)를 돌려준다 (교체 키: 새로 들어오는 캐릭터가 대신 패링한다).
    // 허용 시간보다 이르면 이번 공격은 패링하지 못하게 구간을 닫고 false를 돌려준다 (일반 교체가 된다)
    public bool TryConsumeWindow(out ParrySignal signal)
    {
        signal = _signal;

        if (!IsWindowOpen) return false;

        bool accepted = IsInAcceptRange;
        signal = _signal.WithDuration(Mathf.Max(0f, TimeToHit));
        CloseWindow();
        return accepted;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void CloseWindow()
    {
        bool wasOpen = _windowTimer > 0f;
        _windowTimer = 0f;

        if (wasOpen) WindowClosed?.Invoke();
    }

    // 적 없이 시험하는 용도: 컴포넌트 메뉴(⋮)에서 실행하면 신호가 들어온 것처럼 1초간 구간이 열린다
    [ContextMenu("테스트: 패링 신호 1초")]
    private void DebugSendSignal()
    {
        ReceiveParrySignal(new ParrySignal(1f, gameObject));
    }
}
