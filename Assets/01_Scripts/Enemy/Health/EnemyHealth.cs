using System;
using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    public class EnemyHealth : MonoBehaviour, IDamageable
    {
        [Header("Settings")]
        [SerializeField, Min(1f)] private float _maxHealth = 100f;

        private float _currentHealth;
        // HP가 한 번이라도 정해졌는가(Awake 또는 Restore). 한 번도 켜지지 않은 풀 오브젝트는 아직 false다
        private bool _hasHealth;
        // 같은 오브젝트에 없을 수 있다 (없으면 속성 연동 없이 기존대로 동작)
        private EnemyElementGauge _gauge;
        // 엘리트·보스에만 있다 (없으면 그로기 축적 없이 기존대로 동작)
        private EnemyGroggyGauge _groggy;
        // 속성 기믹 몬스터에만 있다 (없으면 모든 속성의 피해를 받는다)
        private ElementDamageFilter _filter;
        // 몸을 막는 콜라이더(트리거 제외). 죽으면 꺼서 시체가 공격·투사체를 막지 않게 하고, 살아서 복구되면 다시 켠다
        private Collider[] _bodyColliders;
        private readonly List<Collider> _disabledByDeath = new();

        public bool IsDead { get; private set; }
        // 켜져 있는 동안 모든 피해 입구를 무시한다 (속성·그로기 축적, HP 감소, 체력 알림 없음). 보스 페이즈 전환 연출이 쓴다
        public bool IsInvulnerable { get; private set; }
        public float MaxHealth => _maxHealth;
        // Awake 전에는 시작 HP(최대 HP)로 읽어, 켜지기 전에 저장해도 유효한 값이 나오게 한다
        public float CurrentHealth => _hasHealth ? _currentHealth : _maxHealth;
        public float HealthRatio => CurrentHealth / _maxHealth;
        internal float MinimumHealth { get; set; }

        public event Action<float> OnHealthChanged;
        // 재등장·체크포인트 복귀로 HP가 설정됐을 때. 피해가 아니므로 피격 반응 없이 표시만 맞춘다
        public event Action<float> OnHealthRestored;
        public event Action<EnemyHealth> OnDied;
        // 속성 폭발이 발동한 명중. 원래 피해는 적용하지 않았으니 폭발 판정 쪽이 받아 폭발 피해를 IElementBurstReceiver로 보낸다
        public event Action<DamageInfo> OnBurstRequested;

        private void Awake()
        {
            _currentHealth = _maxHealth;
            _hasHealth = true;
            TryGetComponent(out _gauge);
            TryGetComponent(out _groggy);
            TryGetComponent(out _filter);

            List<Collider> bodies = new();
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {
                if (!collider.isTrigger)
                    bodies.Add(collider);
            }

            _bodyColliders = bodies.ToArray();
        }

        public void SetInvulnerable(bool isInvulnerable)
        {
            IsInvulnerable = isInvulnerable;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (IsDead || IsInvulnerable)
                return;

            // 약점 속성이 아닌 명중은 속성 축적·그로기·HP 모두 무시한다
            if (_filter != null && !_filter.Accepts(info))
            {
                FloatingDamage.ShowImmune(info, transform);
                return;
            }

            if (_gauge != null && _gauge.Process(info) == ElementHitResult.BurstTriggered)
            {
                OnBurstRequested?.Invoke(info);
                return;
            }

            // 폭발이 발동한 명중은 위에서 끝났다 (그로기는 폭발 결과로만 쌓인다)
            if (_groggy != null)
                _groggy.AccumulateHit();

            FloatingDamage.Show(info, transform, _groggy != null ? _groggy.DamageTakenMultiplier : 1f);
            ApplyDamage(info.Amount);

            if (IsDead)
                FloatingDamage.ShowKill(transform);
        }

        // HP를 지정한 값으로 바로 설정한다. 0 이하면 사망 상태가 되지만 사망 알림은 내지 않는다(복구로 새 처치가 생기지 않게).
        // 값의 검증은 호출하는 쪽(EnemyRestorer)이 한다
        public void Restore(float health)
        {
            _currentHealth = Mathf.Clamp(health, 0f, _maxHealth);
            _hasHealth = true;
            IsDead = _currentHealth <= 0f;

            if (_groggy != null)
                _groggy.ResetGroggy();

            SetBodyCollidersForDeath(IsDead);
            OnHealthRestored?.Invoke(HealthRatio);
        }

        // 속성 게이지를 거치지 않는 HP 피해 입구. 폭발 피해처럼 이미 속성 판정이 끝난 피해가 쓴다
        public void ApplyDamage(float amount)
        {
            if (IsDead || IsInvulnerable)
                return;

            // 그로기(무방비) 중이면 받는 피해가 늘어난다. 일반 명중과 속성 폭발 피해가 모두 이 입구를 지난다
            if (_groggy != null)
                amount *= _groggy.DamageTakenMultiplier;

            float healthFloor = Mathf.Min(_currentHealth, MinimumHealth);
            _currentHealth = Mathf.Max(healthFloor, _currentHealth - amount);
            OnHealthChanged?.Invoke(_currentHealth / _maxHealth);

            if (_currentHealth > 0f)
                return;

            IsDead = true;

            if (_gauge != null)
                _gauge.ResetAll();

            if (_groggy != null)
                _groggy.ResetGroggy();

            SetBodyCollidersForDeath(true);
            OnDied?.Invoke(this);
        }

        // dead면 켜져 있던 몸 콜라이더만 끄고 기억해 둔다. 살아나면 그때 끈 것만 다시 켜서, 다른 컴포넌트가 따로 꺼 둔 콜라이더는 건드리지 않는다
        private void SetBodyCollidersForDeath(bool dead)
        {
            if (_bodyColliders == null)
                return;

            if (dead)
            {
                foreach (Collider collider in _bodyColliders)
                {
                    if (collider != null && collider.enabled)
                    {
                        collider.enabled = false;
                        _disabledByDeath.Add(collider);
                    }
                }

                return;
            }

            foreach (Collider collider in _disabledByDeath)
            {
                if (collider != null)
                    collider.enabled = true;
            }

            _disabledByDeath.Clear();
        }
    }
}
