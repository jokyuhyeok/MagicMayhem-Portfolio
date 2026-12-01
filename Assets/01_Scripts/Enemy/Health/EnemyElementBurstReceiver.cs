using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 폭발 요청을 씬의 <see cref="ElementExplosionResolver"/>에 전달하고, 폭발 결과를 받아 HP 피해와 경직을 한 번씩 적용한다.
    /// Hit 모션은 HP 감소와 경직 진입에 각각 따라 걸리며 <see cref="EnemyAnimationController"/>가 프레임당 한 번으로 모은다.
    /// 게이지는 건드리지 않는다: 직접 대상의 소비는 폭발이 발동할 때 게이지에서 끝났고, 주변 적에게는 축적도 연쇄도 일어나지 않는다.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth), typeof(EnemyStateMachine))]
    public class EnemyElementBurstReceiver : MonoBehaviour, IElementBurstReceiver
    {
        [Header("Stagger")]
        [SerializeField, Min(0f)] private float _staggerDuration = 1f;
        [Tooltip("경직이 끝난 뒤 다시 공격을 시작하기까지 기다리는 시간(초)")]
        [SerializeField, Min(0f)] private float _attackDelayAfterStagger = 0.5f;

        private EnemyHealth _health;
        private EnemyStateMachine _stateMachine;
        // 엘리트·보스에만 있다
        private EnemyGroggyGauge _groggy;
        // 마지막으로 처리한 폭발 ID. 같은 폭발이 두 번 들어와도 한 번만 처리한다
        private int _lastBurstId;
        private bool _hasLastBurstId;

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
            _stateMachine = GetComponent<EnemyStateMachine>();
            TryGetComponent(out _groggy);
        }

        private void OnEnable()
        {
            _health.OnBurstRequested += OnBurstRequested;
        }

        private void OnDisable()
        {
            _health.OnBurstRequested -= OnBurstRequested;
        }

        private void OnBurstRequested(DamageInfo info)
        {
            ElementExplosionResolver resolver = ElementExplosionResolver.Instance;

            if (resolver == null)
            {
                Debug.LogError("ElementExplosionResolver가 없어 속성 폭발을 처리하지 못했습니다. Resources/Enemy/ElementExplosionData 에셋을 확인하세요.", this);
                return;
            }

            resolver.Request(info, this);
        }

        public void ReceiveBurst(ElementBurstInfo info)
        {
            // 무적(보스 페이즈 전환)이면 피해뿐 아니라 경직과 그로기 축적도 받지 않는다. 경직이 걸리면 연출이 끊긴다
            if (_health.IsDead || _health.IsInvulnerable)
                return;

            if (_hasLastBurstId && _lastBurstId == info.BurstId)
                return;

            _lastBurstId = info.BurstId;
            _hasLastBurstId = true;

            FloatingDamage.ShowBurst(info, transform, _groggy != null ? _groggy.DamageTakenMultiplier : 1f);
            _health.ApplyDamage(info.Amount);

            if (_health.IsDead)
                FloatingDamage.ShowKill(transform);

            // 죽었거나 Idle/Alert면 경직은 상태 머신이 무시한다 (HP가 남았다면 Hit은 HP 감소로 이미 걸렸다)
            _stateMachine.Stagger(_staggerDuration, _attackDelayAfterStagger);

            // 엘리트·보스만 그로기가 쌓인다. 직접 대상과 주변 적의 양이 다르다
            if (_groggy != null && !_health.IsDead)
                _groggy.AccumulateBurst(info.IsDirect);
        }
    }
}
