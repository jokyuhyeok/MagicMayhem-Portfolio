using System;

namespace Enemy
{
    public interface IEnemyAttack
    {
        // MonoBehaviour.enabled를 인터페이스로 받기 위해 Unity의 소문자 이름을 그대로 쓴다
#pragma warning disable IDE1006
        bool enabled { get; set; }
#pragma warning restore IDE1006
        bool CanAttack { get; }

        // 재등장·체크포인트 복귀용. 진행 중인 공격을 끊고 쿨다운을 비운다
        void ResetAttack();

        event Action<EnemyAttackPhase> OnPhaseChanged;
        event Action OnFinished;
    }
}