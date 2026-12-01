using System.Collections.Generic;

namespace Enemy
{
    // 공격 모션 트리거를 언제 거는지
    public enum EnemyAttackMotionTiming
    {
        // 공격이 시작될 때(예고 단계 알림) 바로 건다. 모션 클립에 준비 동작이 들어 있는 공격이 쓴다
        AtStart,
        // EnemyAnimationController의 트리거 단계·지연 설정을 따른다 (기본 Attack 트리거와 같은 방식)
        ControllerPhase
    }

    /// <summary>
    /// 공격 컴포넌트가 이번 공격에 걸 애니메이터 트리거와 거는 시점을 알려 주는 선택 계약.
    /// 구현하지 않은 공격 컴포넌트는 EnemyAnimationController가 기본 Attack 트리거를 설정한 단계·지연으로 건다.
    /// </summary>
    public interface IEnemyAttackMotion
    {
        // 진행 중인 공격의 애니메이터 트리거 (Animator.StringToHash 값)
        int CurrentMotionTrigger { get; }

        EnemyAttackMotionTiming CurrentMotionTiming { get; }

        // 이 공격이 쓰는 모든 트리거. 경직·그로기·복원 때 남은 모션 요청을 지우는 데 쓴다
        IReadOnlyList<int> MotionTriggers { get; }
    }
}
