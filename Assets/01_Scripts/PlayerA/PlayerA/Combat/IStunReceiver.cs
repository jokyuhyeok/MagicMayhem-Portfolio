// 결계 같은 환경 요소가 플레이어에게 "기절 모션을 재생하라"고 알리는 입구. 피해나 무적 판정은 하지 않고 모션과 경직만 처리한다.
// 부르는 쪽은 이 인터페이스만 안다 (PlayerAHurtbox가 구현하므로 피해와 같은 방식으로 콜라이더의 부모에서 찾는다):
//   other.GetComponentInParent<IStunReceiver>()?.ReceiveStun();
public interface IStunReceiver
{
    // duration초 동안 기절 모션(시작 + 끝)을 이어서 재생한다. 0 이하면 PlayerAStun의 기본 시간을 쓴다.
    // 재생을 시작했으면 true (이미 더 우선순위가 높은 행동 중이거나 죽었으면 false)
    bool ReceiveStun(float duration = 0f);
}
