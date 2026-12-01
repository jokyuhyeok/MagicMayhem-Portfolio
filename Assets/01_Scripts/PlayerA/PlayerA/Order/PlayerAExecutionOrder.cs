// 한 프레임 안에서 PlayerA 컴포넌트가 실행되는 순서를 한곳에 모아 둔다.
// 입력 -> 타겟 -> 카메라 -> 이동 의도 -> 행동(대시/패링/피격/공격/스킬) -> 실제 이동 -> 회전
// 순서가 필요한 스크립트는 [DefaultExecutionOrder(PlayerAExecutionOrder.XXX)]로 이 값을 쓴다.
public static class PlayerAExecutionOrder
{
    public const int Input = -100;
    public const int Target = -75;
    public const int Look = -50;
    public const int Move = 0;
    public const int Dodge = 50;
    public const int Parry = 52;
    public const int Hit = 55;
    public const int Attack = 60;
    public const int Skill = 65;
    public const int Transition = 70;
    public const int Motor = 100;
    public const int Rotation = 200;
}
