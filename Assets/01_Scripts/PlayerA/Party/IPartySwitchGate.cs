// 캐릭터가 지금 교체돼 빠져도 되는지 알려 주는 선택 인터페이스. IPartyMember를 구현한 캐릭터가 같이 구현하면 PartyManager가 교체 키를 막는다.
// (사망 자동 교체는 막지 않는다)
public interface IPartySwitchGate
{
    bool CanSwitchOut { get; }
}
