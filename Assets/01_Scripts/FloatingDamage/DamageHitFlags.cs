using System;

// 한 번의 명중에 붙는 표시 조건. 플로팅 데미지가 색과 연출, 문구를 고르는 데 쓴다
[Flags]
public enum DamageHitFlags
{
    None = 0,
    Critical = 1,
    // 받는 피해가 늘어난 명중 (그로기 중 등)
    Weak = 2,
    // 받는 피해가 줄어든 명중
    Resist = 4,
    // 속성 폭발 피해
    Burst = 8,
    // 주변 전체 방사 피해 (일반 피해와 다른 색으로 보여 준다)
    Area = 16
}
