using UnityEngine;

// 적이 플레이어에게 보내는 "곧 패링할 수 있는 공격이 온다" 신호. 적은 이 신호를 보내기만 하고, 입력과 모션은 플레이어가 처리한다.
// 신호는 예고(두 원이 겹쳐지는 패링 예고 이펙트)를 시작할 때 보내고, 공격이 부딪치는 순간(원이 겹치는 순간) 앞뒤 허용 시간 안의 입력만 패링으로 받는다.
// 허용 시간보다 일찍 누르면 그 공격은 패링하지 못한다 (연타로 뚫지 못하게 한다).
// 적은 부딪치는 순간 뒤 허용 시간까지 패링을 받을 수 있도록, 패링 가능한 공격의 피해를 그만큼 늦게 판정한다.
public readonly struct ParrySignal
{
    // 부딪치는 순간 앞뒤로 패링을 받아 주는 기본 시간(초). 60fps 기준 앞뒤 12프레임씩, 총 24프레임
    public const float DefaultAcceptTime = 0.2f;

    // 신호를 보낸 때부터 공격이 부딪치는 순간(예고 원이 겹치는 순간)까지의 시간(초)
    public readonly float Duration;
    // 신호를 보낸 적 (패링 성공 뒤 반격, 연출 등에 쓴다)
    public readonly GameObject Source;
    // 공격이 부딪칠 지점 (월드). 적의 패링 예고 이펙트가 있는 곳이며, 패링 성공 연출도 여기에 생긴다. 없으면 받는 쪽이 정한다
    public readonly Vector3? Point;
    // 참이면 패링 입력이 성공한 순간 적에게 패링당했다고 알린다 (IParryable). 거짓이면 그 적의 공격을 막는 순간 알린다.
    // 패링에 성공하면 공격 자체를 취소하는 적(피해가 들어오지 않는 공격)이 켠다
    public readonly bool ResolveOnInput;
    // 부딪치는 순간보다 이만큼 앞에서부터 / 뒤까지 패링을 받는다(초)
    public readonly float AcceptBefore;
    public readonly float AcceptAfter;

    public ParrySignal(float duration, GameObject source, Vector3? point = null, bool resolveOnInput = false,
        float acceptBefore = DefaultAcceptTime, float acceptAfter = DefaultAcceptTime)
    {
        Duration = duration;
        Source = source;
        Point = point;
        ResolveOnInput = resolveOnInput;
        AcceptBefore = acceptBefore;
        AcceptAfter = acceptAfter;
    }

    // 같은 신호를 부딪치기까지 남은 시간만 바꿔 다시 만든다 (교체 지원 패링이 남은 시간을 넘길 때)
    public ParrySignal WithDuration(float duration)
    {
        return new ParrySignal(duration, Source, Point, ResolveOnInput, AcceptBefore, AcceptAfter);
    }
}

// 패링 신호를 받는 쪽(플레이어)이 구현한다. 적은 공격 대상에서 이 인터페이스만 찾아서 신호를 보낸다:
//   target.GetComponentInParent<IParryReceiver>()?.ReceiveParrySignal(new ParrySignal(0.4f, gameObject));
public interface IParryReceiver
{
    void ReceiveParrySignal(ParrySignal signal);
}

// 패링당했을 때 반응하는 쪽(적)이 구현한다. 플레이어는 신호를 보낸 적(ParrySignal.Source)의 공격을 막은 순간
// (ResolveOnInput 신호면 패링 입력이 성공한 순간) 이것을 찾아 한 번 부른다:
//   signal.Source.GetComponentInParent<IParryable>()?.OnParried(gameObject);
// 구현하지 않은 적은 공격만 막히고 아무 반응도 하지 않는다
public interface IParryable
{
    void OnParried(GameObject parrier);
}
