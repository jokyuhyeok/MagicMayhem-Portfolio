using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

namespace Enemy
{
    /// <summary>
    /// 적 상태 초기화·복원의 유일한 입구. 웨이브·체크포인트 쪽은 적의 개별 컴포넌트를 모르고 이 컴포넌트만 부른다.
    /// 각 컴포넌트가 자기 데이터를 초기화하고, 여기서는 순서만 정한다.
    /// 복구는 조용한 상태 설정이다: 사망·피격·경직·폭발 요청 알림을 내지 않으므로 복구로 새 처치·보상이 생기지 않는다.
    /// 남은 투사체 정리는 적 하나의 일이 아니라 전투 경계의 일이므로 <see cref="EnemyProjectile.DespawnAll"/>을 웨이브 쪽이 따로 부른다.
    /// </summary>
    [RequireComponent(typeof(EnemyHealth), typeof(EnemyStateMachine), typeof(EnemyPlayerDetector))]
    public class EnemyRestorer : MonoBehaviour
    {
        private EnemyHealth _health;
        private EnemyStateMachine _stateMachine;
        private EnemyPlayerDetector _detector;
        private IEnemyAttack _attack;
        // 아래는 없는 적도 있다 (테스트용 적, 속성 미적용 적 등)
        private EnemyElementGauge _gauge;
        private EnemyAnimationController _animation;
        private NavMeshAgent _agent;
        private bool _initialized;

        private void Awake()
        {
            Initialize();
        }

        // 한 번도 켜지지 않은 풀 오브젝트에서 Capture가 불릴 수 있어 처음 쓸 때 참조를 잡는다.
        // 다른 컴포넌트의 참조는 각자의 Awake가 잡으므로, 상태를 바꾸는 입구는 EnsureActive로 먼저 켠 뒤 적용한다
        private void Initialize()
        {
            if (_initialized)
                return;

            _health = GetComponent<EnemyHealth>();
            _stateMachine = GetComponent<EnemyStateMachine>();
            _detector = GetComponent<EnemyPlayerDetector>();
            _attack = GetComponent<IEnemyAttack>();
            TryGetComponent(out _gauge);
            TryGetComponent(out _animation);
            TryGetComponent(out _agent);
            _initialized = true;
        }

        /// <summary>
        /// 새 전투 재등장용. 웨이브 쪽이 풀에서 꺼내 위치를 잡은 뒤 부른다.
        /// HP·생존·발견·공격·속성을 초기값으로 되돌리고, 현재 위치에 이동 에이전트를 맞춘다.
        /// </summary>
        [Button]
        public void ResetToInitial()
        {
            Initialize();
            EnsureActive();
            Apply(true, _health.MaxHealth, 0f, false, 0f, false);
            Place(transform.position, transform.rotation);
        }

        /// <summary>
        /// 체크포인트 복귀용. 저장 담당이 전달한 값으로 복원한다. 살아 있으면 활성·조준 대상이 되고, 죽었으면 비활성이 된다.
        /// 값이 잘못되었으면 아무것도 바꾸지 않고 false를 돌려준다.
        /// </summary>
        public bool Restore(EnemyRestoreData data)
        {
            Initialize();

            if (!IsValid(data))
            {
                Debug.LogError($"[Enemy] {name}의 복원 값이 잘못되어 복원하지 않았습니다. (생존 {data.IsAlive}, HP {data.Health})", this);
                return false;
            }

            EnsureActive();

            float health = data.IsAlive ? data.Health : 0f;
            Apply(data.IsAlive, health, data.LightningAmount, data.LightningReady, data.FireAmount, data.FireReady);
            Place(data.Position, data.Rotation);

            // 죽은 적은 비활성으로 둔다. 꺼지면서 조준 목록에서도 빠진다. 풀 반납이 필요하면 웨이브 쪽이 알림 없이 반납한다
            if (!data.IsAlive)
                gameObject.SetActive(false);

            return true;
        }

        /// <summary>저장 담당이 저장할 때 쓰는 현재 상태.</summary>
        public EnemyRestoreData Capture()
        {
            Initialize();

            return new EnemyRestoreData
            {
                IsAlive = !_health.IsDead,
                Health = _health.CurrentHealth,
                Position = transform.position,
                Rotation = transform.rotation,
                LightningAmount = _gauge != null ? _gauge.GetAmount(DamageElement.Lightning) : 0f,
                LightningReady = _gauge != null && _gauge.IsReady(DamageElement.Lightning),
                FireAmount = _gauge != null ? _gauge.GetAmount(DamageElement.Fire) : 0f,
                FireReady = _gauge != null && _gauge.IsReady(DamageElement.Fire)
            };
        }

        // 꺼진 오브젝트를 켠다. 켜야 다른 컴포넌트의 Awake가 실행되어 참조가 잡히고, 코루틴 정리·Animator 초기화도 동작한다.
        // 켜질 때 OnEnable이 따라잡은 이전 상태는 Apply가 덮어쓴다. 부모가 꺼져 있으면 켜지지 않으므로 부모(풀 루트)는 켜져 있어야 한다
        private void EnsureActive()
        {
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        // 하던 일을 먼저 끊고(공격·발견), 값을 설정한 뒤(HP·속성), 상태를 정하고, 표시를 맞춘다
        private void Apply(bool isAlive, float health, float lightningAmount, bool lightningReady, float fireAmount, bool fireReady)
        {
            _attack.ResetAttack();
            _detector.ResetDetection();
            _health.Restore(health);

            if (_gauge != null)
            {
                if (isAlive)
                    _gauge.Restore(lightningAmount, lightningReady, fireAmount, fireReady);
                else
                    _gauge.ResetAll();
            }

            _stateMachine.ResetState(!isAlive);

            if (_animation != null)
                _animation.ResetForRestore();
        }

        // 에이전트가 켜져 있으면 Warp로 옮겨 이전 경로와 내부 위치가 남지 않게 한다
        private void Place(Vector3 position, Quaternion rotation)
        {
            if (_agent != null && _agent.isActiveAndEnabled)
                _agent.Warp(position);
            else
                transform.position = position;

            transform.rotation = rotation;
        }

        private bool IsValid(EnemyRestoreData data)
        {
            if (!IsFinite(data.Position) || !IsFinite(data.LightningAmount) || !IsFinite(data.FireAmount))
                return false;

            if (data.Rotation.x == 0f && data.Rotation.y == 0f && data.Rotation.z == 0f && data.Rotation.w == 0f)
                return false;

            return !data.IsAlive || (IsFinite(data.Health) && data.Health > 0f && data.Health <= _health.MaxHealth);
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
