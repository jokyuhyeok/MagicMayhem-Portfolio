using UnityEngine;

namespace ElementObstacle
{
    public abstract class ElementChargeSource : MonoBehaviour
    {
        public abstract bool IsCharged { get; }
        // 충전량 0~1. 충전 이펙트 밀도에 쓴다
        public abstract float ChargeRatio { get; }
        public virtual DamageElement RequiredElement => DamageElement.Lightning;
        public abstract void ResetCharge();

        // 공격 한 번이 채우는 양: 공격에 실린 누적치(비어 있으면 기믹 기본값)에 속성 누적치 증강 배율을 곱한다
        protected static float ChargeAmount(DamageInfo info, float fallback)
        {
            return CommonStatManager.Apply(CommonStat.ElementGain, info.ElementAmount > 0f ? info.ElementAmount : fallback);
        }

        // 충전을 더한다. float 오차로 목표치에 아주 조금 모자라면 다 찬 것으로 본다
        protected static float AddCharge(float charge, float amount, float required)
        {
            float next = charge + amount;
            return next >= required - 0.01f ? required : next;
        }
    }
}
