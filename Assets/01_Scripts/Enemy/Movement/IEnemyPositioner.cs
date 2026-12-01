namespace Enemy
{
    /// <summary>
    /// 추적 상태에서 상태 머신이 켜고 끄는 위치 잡기 컴포넌트의 최소 계약이다.
    /// 켜지면 위치 잡기를 시작하고, 꺼지면 멈춘다.
    /// </summary>
    public interface IEnemyPositioner
    {
        // MonoBehaviour.enabled를 인터페이스로 받기 위해 Unity의 소문자 이름을 그대로 쓴다
#pragma warning disable IDE1006
        bool enabled { get; set; }
#pragma warning restore IDE1006

        /// <summary>지금 공격을 시작해도 되는 위치인지 나타낸다.</summary>
        bool IsInAttackRange { get; }
    }
}
