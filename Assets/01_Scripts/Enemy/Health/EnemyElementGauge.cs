using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    // 적 하나의 번개·불 축적값과 준비 상태를 가진다. 피해 적용·폭발 범위·이펙트는 모르고, 명중을 처리한 결과만 돌려준다.
    // 준비 상태는 폭발 또는 ResetAll로만 풀린다 (시간으로 풀리지 않는다).
    public class EnemyElementGauge : MonoBehaviour
    {
        public const float MaxAmount = 100f;
        // float 오차로 100에 아주 조금 모자라도 다 찬 것으로 본다 (배율이 곱해진 누적치는 딱 떨어지지 않는다)
        private const float ReadyTolerance = 0.01f;

        // 인덱스 0 = 번개, 1 = 불
        private const int ElementCount = 2;

        [SerializeField, Required, AssetsOnly] private ElementGaugeData _data;

        private readonly float[] _amounts = new float[ElementCount];
        private readonly bool[] _ready = new bool[ElementCount];
        private readonly float[] _lastAccumulateTime = new float[ElementCount];

        // 100에 도달해 준비 상태가 된 속성 (명중당 한 번)
        public event Action<DamageElement> OnElementReady;
        // 준비 상태가 풀린 속성 (폭발로 소비되거나 초기화될 때 풀린 속성마다 한 번)
        public event Action<DamageElement> OnElementCleared;

        public float GetAmount(DamageElement element)
        {
            int index = ToIndex(element);
            return index < 0 ? 0f : _amounts[index];
        }

        public bool IsReady(DamageElement element)
        {
            int index = ToIndex(element);
            return index >= 0 && _ready[index];
        }

        // 명중 하나를 처리해 결과를 돌려준다. 원래 피해를 적용할지는 호출하는 쪽이 결과를 보고 정한다
        public ElementHitResult Process(DamageInfo info)
        {
            int index = ToIndex(info.Element);

            // 임시 보정: 플레이어가 축적량을 채우지 않고 Element만 보낸 명중은 기본 축적량을 쓰고 폭발도 허용한다.
            // 플레이어가 ElementAmount를 채우면(CanTriggerBurst 포함) 그 값을 그대로 쓰므로 이 보정은 그때 지운다
            if (index >= 0 && info.ElementAmount <= 0f)
            {
                info.ElementAmount = _data.FallbackHitAmount;
                info.CanTriggerBurst = true;
            }

            // 속성 누적치 증강은 기본값을 고른 뒤에 곱한다 (A는 누적치를 비워 보내므로 보내는 쪽에서 곱하면 효과가 없다)
            if (index >= 0)
                info.ElementAmount = CommonStatManager.Apply(CommonStat.ElementGain, info.ElementAmount);

            // 속성 없는 명중은 게이지에 영향을 주지 않는다
            if (index < 0)
                return ElementHitResult.Accumulated;

            int opposite = 1 - index;

            // 폭발 가능한 명중이 반대 속성 준비 상태를 맞히면 폭발 (같은 속성 재명중 판정보다 우선)
            if (info.CanTriggerBurst && _ready[opposite])
            {
                _ready[opposite] = false;
                _amounts[opposite] = 0f;
                OnElementCleared?.Invoke(ToElement(opposite));
                return ElementHitResult.BurstTriggered;
            }

            // 이미 준비 중인 속성은 변하지 않는다
            if (_ready[index])
                return ElementHitResult.SameElementHit;

            if (info.ElementAmount <= 0f)
                return ElementHitResult.Accumulated;

            _amounts[index] = Mathf.Min(MaxAmount, _amounts[index] + info.ElementAmount);
            _lastAccumulateTime[index] = Time.time;

            if (_amounts[index] < MaxAmount - ReadyTolerance)
                return ElementHitResult.Accumulated;

            _amounts[index] = MaxAmount;
            _ready[index] = true;
            OnElementReady?.Invoke(info.Element);
            return ElementHitResult.ReadyReached;
        }

        // 축적값과 준비 상태를 모두 초기화한다 (사망, 체크포인트 복귀 등 호출하는 쪽이 시점을 정한다)
        public void ResetAll()
        {
            for (int i = 0; i < ElementCount; i++)
                SetElement(i, 0f, false);
        }

        // 체크포인트 복귀용. 속성별 축적값과 준비 상태를 지정한 값으로 둔다. 준비 상태면 축적값은 최대치로 본다.
        // 바뀐 준비 상태는 준비·해제 알림으로 표시 쪽에 전달되고, 감소는 지금부터 대기 시간이 지난 뒤 시작된다
        public void Restore(float lightningAmount, bool lightningReady, float fireAmount, bool fireReady)
        {
            SetElement(0, lightningAmount, lightningReady);
            SetElement(1, fireAmount, fireReady);
        }

        private void SetElement(int index, float amount, bool ready)
        {
            bool wasReady = _ready[index];
            _amounts[index] = ready ? MaxAmount : Mathf.Clamp(amount, 0f, MaxAmount);
            _ready[index] = ready;
            _lastAccumulateTime[index] = Time.time;

            if (wasReady && !ready)
                OnElementCleared?.Invoke(ToElement(index));
            else if (!wasReady && ready)
                OnElementReady?.Invoke(ToElement(index));
        }

        private void Update()
        {
            for (int i = 0; i < ElementCount; i++)
            {
                // 준비 상태이거나 쌓인 게 없으면 줄지 않는다
                if (_ready[i] || _amounts[i] <= 0f)
                    continue;

                if (Time.time - _lastAccumulateTime[i] < _data.DecayDelay)
                    continue;

                _amounts[i] = Mathf.Max(0f, _amounts[i] - _data.DecayPerSecond * Time.deltaTime);
            }
        }

        private static int ToIndex(DamageElement element)
        {
            return element switch
            {
                DamageElement.Lightning => 0,
                DamageElement.Fire => 1,
                _ => -1
            };
        }

        private static DamageElement ToElement(int index)
        {
            return index == 0 ? DamageElement.Lightning : DamageElement.Fire;
        }
    }
}
