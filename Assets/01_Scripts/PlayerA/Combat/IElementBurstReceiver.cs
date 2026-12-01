// 속성 폭발의 결과를 받는 쪽(적 등)이 구현한다. 폭발을 판정하는 쪽은 이 인터페이스만 안다.
// 폭발 피해는 IDamageable.TakeDamage가 아니라 여기로 보낸다: 속성 축적·폭발 판정을 다시 거치지 않고,
// 폭발 전용 반응(공격 준비 중단, 넉백)과 폭발 ID 중복 거르기를 받는 쪽이 할 수 있게 하기 위해서다
public interface IElementBurstReceiver
{
    void ReceiveBurst(ElementBurstInfo info);
}
