using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 체크포인트 복귀 때 적 하나에 다시 적용할 값. 적 쪽이 정의하고, 저장·직렬화·적 식별 키는 저장 담당이 정한다.
    /// 발견·공격 상태는 담지 않는다 (복귀 때 초기값으로 둔다).
    /// </summary>
    [Serializable]
    public struct EnemyRestoreData
    {
        public bool IsAlive;
        // IsAlive일 때만 쓰인다. 0보다 크고 최대 HP 이하여야 한다
        public float Health;
        public Vector3 Position;
        public Quaternion Rotation;
        public float LightningAmount;
        public bool LightningReady;
        public float FireAmount;
        public bool FireReady;
    }
}
