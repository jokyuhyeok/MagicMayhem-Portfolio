using UnityEngine;

// 교체가 어떤 상황에서 일어났는지. 새 캐릭터는 이걸 보고 등장 연출을 고른다
public enum PartySwitchKind
{
    Normal,  // 일반 교체
    Combat,  // 타겟이 있는 상태에서의 교체
    Parry    // 패링 타이밍의 교체 (Combat보다 우선한다)
}

// 교체 키를 누른 순간 떠나는 캐릭터의 상태. 매니저가 교체 종류를 정하는 데 쓴다.
// 정보를 더 넘겨야 할 때는 인터페이스를 늘리지 않고 여기에 필드를 더한다
public readonly struct PartySwitchSnapshot
{
    // 패링 구간이 열려 있어 이번 교체가 소비했으면 막아 낸 신호, 아니면 null
    public readonly ParrySignal? Parry;

    // 지금 공격하면 잡을 타겟 (이미 락온 중이면 그 타겟, 사거리와 시야 안에 후보가 있으면 잡은 것). 없으면 null
    public readonly ITargetable Target;

    public PartySwitchSnapshot(ParrySignal? parry, ITargetable target)
    {
        Parry = parry;
        Target = target;
    }

    public bool Parried => Parry.HasValue;
    public bool Engaged => Target != null;
}

// 새 캐릭터에게 등장을 시킬 때 넘기는 값
public readonly struct PartyEntranceRequest
{
    // 도착 지점 (이전 캐릭터가 있던 자리)
    public readonly Vector3 Destination;

    // 카메라가 향한 수평 방향. 새 캐릭터는 도착 지점에서 이 방향 반대쪽으로 떨어진 곳에서 들어온다
    public readonly Vector3 Direction;

    public readonly PartySwitchKind Kind;

    // Kind가 Parry일 때 막아 낸 신호 (그 외에는 null)
    public readonly ParrySignal? Parry;

    // 이어받아 락온할 타겟 (없으면 null). 전투/패링 교체에서만 채워진다
    public readonly ITargetable Target;

    public PartyEntranceRequest(Vector3 destination, Vector3 direction, PartySwitchKind kind, ParrySignal? parry, ITargetable target)
    {
        Destination = destination;
        Direction = direction;
        Kind = kind;
        Parry = parry;
        Target = target;
    }
}
