using System;

// 캐릭터 교체의 판단 규칙. 상태를 갖지 않는 순수 함수라 매니저와 따로 읽고 바꿀 수 있다.
// 매니저는 "무엇을 할지"를 여기서 정하고 "어떻게 할지"(오브젝트 켜기, 카메라 등)만 맡는다.
public static class PartySwitchRules
{
    // 교체 종류: 패링 > 전투(타겟이 있음) > 일반
    public static PartySwitchKind DecideKind(in PartySwitchSnapshot snapshot)
    {
        if (snapshot.Parried)
            return PartySwitchKind.Parry;

        return snapshot.Engaged ? PartySwitchKind.Combat : PartySwitchKind.Normal;
    }

    // 새 캐릭터가 이어받을 타겟. 전투/패링 교체만 이어받고 일반 교체는 이어받지 않는다.
    // 자동 조준에서 빠진 타겟(Lusif 페이즈 전환 중 무적 보스 등)은 넘기지 않는다. 교체 종류(등장 모션)는 그대로다
    public static ITargetable GetInheritedTarget(PartySwitchKind kind, in PartySwitchSnapshot snapshot)
    {
        if (kind == PartySwitchKind.Normal)
            return null;

        ITargetable target = snapshot.Target;

        if (target is IAutoAimTarget autoAimTarget && !autoAimTarget.CanAutoAim)
            return null;

        return target;
    }

    // current 다음부터 순서대로 보면서 canEnter가 처음 true인 번호. 없으면 -1
    public static int FindNext(int count, int current, Func<int, bool> canEnter)
    {
        for (int step = 1; step < count; step++)
        {
            int index = (current + step) % count;

            if (canEnter(index))
                return index;
        }

        return -1;
    }
}
