using UnityEngine;

// 타겟이 될 수 있는 것(적 등)이 구현한다. 타겟팅 쪽은 이 인터페이스만 안다.
public interface ITargetable
{
    // 락온과 카메라가 바라볼 월드 위치 (보통 가슴 높이)
    Vector3 AimPosition { get; }

    // false면 후보에서 빠지고, 이미 락온 중이면 풀린다 (죽음, 무적, 숨김 등)
    bool IsTargetable { get; }
}

// 잠깐 숨었다가 다시 나타나는 타겟(Lusif 사라졌다 찌르기 등)이 함께 구현한다.
// 숨은 동안은 IsTargetable이 false라 락온이 풀리고, 락온 쪽은 숨어서 풀린 대상을 기억했다가 나타나면 다시 잡는다
public interface IHideableTarget
{
    bool IsHidden { get; }
}

// 자동 조준(가까운 적으로 저절로 몸을 돌리는 것)에서 잠시 빠질 수 있는 타겟이 함께 구현한다.
// 구현하지 않은 타겟은 항상 자동 조준 대상이다. 락온처럼 플레이어가 직접 고른 대상에는 쓰지 않는다
public interface IAutoAimTarget
{
    // false면 자동 조준 후보에서 빠진다 (보스 페이즈 전환 중 무적 등)
    bool CanAutoAim { get; }
}
