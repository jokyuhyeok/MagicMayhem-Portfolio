using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Enemy
{
    // 엘리트·보스의 그로기 축적값. 0에서 시작해 명중·패링·폭발로 오르고, 상한에서 멈춘다.
    // 일반 잡몹에는 붙이지 않는다 (없으면 호출하는 쪽이 건너뛴다).
    // 상한에 처음 닿으면 가득 참을 한 번 알린다. 그로기 진입은 상태 머신이 맡고, 진입이 받아들여지면 소모를 시작시킨다.
    // 소모 중에는 지속시간에 걸쳐 0까지 줄어들고 새 축적은 무시한다. 소모를 끝내는 것(비움)도 상태 머신이 한다.
    public class EnemyGroggyGauge : MonoBehaviour
    {
        [SerializeField, Required, AssetsOnly] private EnemyGroggyData _data;

        private float _amount;
        private bool _isDraining;
        private float _drainRate;  // 초당 줄어드는 양
        private float _lockedUntil;  // 이 시각(게임 시간)까지는 새 축적을 무시한다 (그로기가 끝난 직후)

        public float Amount => _amount;
        // 데이터가 없으면 아무것도 쌓지 않고 0으로 읽힌다 (전투 로직에 예외를 내지 않는다)
        public float Ratio => _data == null ? 0f : _amount / _data.MaxGroggy;
        public bool IsFull => _data != null && _amount >= _data.MaxGroggy;
        // 그로기 소모 중 (바를 회색으로 표시하는 구간)
        public bool IsDraining => _isDraining;
        // 그로기가 끝난 뒤 재축적이 제한되는 중
        public bool IsRegainLocked => Time.time < _lockedUntil;
        public float GroggyDuration => _data == null ? 0f : _data.GroggyDuration;
        public float AttackDelayAfterGroggy => _data == null ? 0f : _data.AttackDelayAfterGroggy;
        // 지금 받는 피해에 곱할 배율. 그로기(소모) 중이면 데이터의 배율, 아니면 1
        public float DamageTakenMultiplier => _isDraining && _data != null ? _data.DamageTakenMultiplier : 1f;

        // 축적 비율(0~1)이 바뀔 때
        public event Action<float> OnGroggyChanged;
        // 비어 있다가 처음 상한에 닿았을 때 (그 뒤 비우기 전까지 다시 알리지 않는다)
        public event Action OnFull;
        // 소모 상태가 시작되거나 끝날 때 (true: 시작)
        public event Action<bool> OnDrainingChanged;

        private void Awake()
        {
            if (_data == null)
                Debug.LogError("EnemyGroggyGauge에 EnemyGroggyData를 연결해주세요. 연결하기 전에는 그로기가 쌓이지 않습니다.", this);
        }

        private void Update()
        {
            if (!_isDraining || _amount <= 0f)
                return;

            _amount = Mathf.Max(0f, _amount - _drainRate * Time.deltaTime);
            OnGroggyChanged?.Invoke(Ratio);
        }

        // 속성 폭발이 아닌 일반 명중
        public void AccumulateHit()
        {
            if (_data != null)
                Accumulate(_data.HitAmount);
        }

        public void AccumulateParry()
        {
            if (_data != null)
                Accumulate(_data.ParryAmount);
        }

        // 속성 폭발 결과. 직접 대상과 주변 적의 양이 다르다
        public void AccumulateBurst(bool isDirect)
        {
            if (_data != null)
                Accumulate(isDirect ? _data.DirectBurstAmount : _data.SplashBurstAmount);
        }

        public void Accumulate(float amount)
        {
            if (_data == null || amount <= 0f || IsFull || _isDraining || IsRegainLocked)
                return;

            _amount = Mathf.Min(_data.MaxGroggy, _amount + amount);
            OnGroggyChanged?.Invoke(Ratio);

            if (IsFull)
                OnFull?.Invoke();
        }

        // 그로기 진입이 받아들여졌을 때 상태 머신이 부른다. 지금 값에서 duration초에 걸쳐 0까지 줄인다
        public void BeginDrain(float duration)
        {
            if (_data == null || _isDraining)
                return;

            _isDraining = true;
            _drainRate = _amount / Mathf.Max(duration, 0.01f);
            OnDrainingChanged?.Invoke(true);
        }

        // 그로기가 끝나 추적으로 복귀할 때 상태 머신이 부른다. 소모를 끝내고 0으로 비운 뒤 재축적 제한을 시작한다
        public void EndGroggy()
        {
            ResetGroggy();

            if (_data != null)
                _lockedUntil = Time.time + _data.RegainLockDuration;
        }

        // 0으로 되돌린다 (진입 거절, 사망, 재등장, 복귀). 소모 중이었다면 소모도 끝내고 재축적 제한도 초기화한다.
        // 재축적 제한을 시작하지 않는다 (그로기가 끝났을 때는 EndGroggy를 쓴다)
        public void ResetGroggy()
        {
            _lockedUntil = 0f;

            if (_isDraining)
            {
                _isDraining = false;
                OnDrainingChanged?.Invoke(false);
            }

            if (_amount <= 0f)
                return;

            _amount = 0f;
            OnGroggyChanged?.Invoke(0f);
        }
    }
}
