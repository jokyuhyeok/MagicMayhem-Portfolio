using UnityEngine;
using UnityEngine.AI;

namespace UI
{
    // 튜토리얼 엘리트(다람쥐)가 체력이 일정 아래로 떨어지면 쓰러지지 않고 뒤로 뛰어 도망간다.
    // 공격·추적·감지(상태 머신)를 끄고 도망칠 쪽으로 직접 달린다. 런타임 내비메시가 웨이브 구역 위주라 길찾기 대신 땅을 따라 곧장 옮긴다.
    // 애니메이션은 기존 속도 연동 코드를 잠깐 끄고 Speed 값을 직접 넣어 달리는 모션을 보인다.
    // 정해진 시간 동안 달린 뒤 오브젝트를 끄고 TutorialFlow.Report(ReportKey)로 알린다. 그 뒤 진짜 엘리트 웨이브로 이어진다.
    public class TutorialEliteFlee : MonoBehaviour
    {
        private static readonly int s_speed = Animator.StringToHash("Speed");

        [Tooltip("도망칠 쪽. 비워 두면 지금 보는 방향의 반대쪽(뒤)")]
        [SerializeField] private Transform _fleeTarget;
        [Tooltip("체력이 이 비율 아래로 떨어지면 도망간다")]
        [SerializeField, Range(0.05f, 0.95f)] private float _fleeAtHealthRatio = 0.5f;
        [SerializeField, Min(1f)] private float _fleeSpeed = 8f;
        [SerializeField, Min(90f)] private float _turnSpeed = 540f; // 초당 회전 각도
        [Tooltip("달리는 시간(초). 끝나면 사라진다")]
        [SerializeField, Min(0.5f)] private float _fleeSeconds = 3f;
        [SerializeField] private string _reportKey = "TutorialEliteFled";
        [Tooltip("속성 과부하 연습 단계의 키. 이 단계에서는 맞을 수 있다")]
        [SerializeField] private string _overloadKey = "ElementOverload";

        private Enemy.EnemyHealth _health;
        private Enemy.EnemyGroggyGauge _groggy;
        private TutorialFlow _flow;
        private bool _previousInvulnerability;
        private float _previousMinimumHealth;
        private Animator _animator;
        private Vector3 _direction;
        private float _fleeUntil;
        private bool _fleeing;

        public bool IsFleeing => _fleeing;

        private void Awake()
        {
            _health = GetComponent<Enemy.EnemyHealth>();
            _groggy = GetComponent<Enemy.EnemyGroggyGauge>();
            _flow = FindFirstObjectByType<TutorialFlow>();
            _animator = GetComponentInChildren<Animator>();
        }

        private void OnEnable()
        {
            _fleeing = false;
            if (_health == null) return;

            _previousInvulnerability = _health.IsInvulnerable;
            _previousMinimumHealth = _health.MinimumHealth;
            _health.MinimumHealth = Mathf.Max(_previousMinimumHealth, _health.MaxHealth * _fleeAtHealthRatio);
            _health.SetInvulnerable(true);
            _health.OnHealthChanged += OnHealthChanged;
        }

        private void OnDisable()
        {
            if (_health == null) return;

            _health.OnHealthChanged -= OnHealthChanged;
            _health.SetInvulnerable(_previousInvulnerability);
            _health.MinimumHealth = _previousMinimumHealth;
        }

        private void OnHealthChanged(float ratio)
        {
            if (!_fleeing && CanTakeDamage() && _health.CurrentHealth <= _health.MinimumHealth)
            {
                StartFlee();
            }
        }

        // 다른 단계에서 바로 도망치게 할 때도 쓴다
        public void StartFlee()
        {
            if (_fleeing) return;
            _fleeing = true;
            if (_health != null) _health.SetInvulnerable(true);

            // 공격·추적·감지와 속도 연동 애니메이션 코드를 끈다 (상태 머신이 멈춰 세우거나 걷기 속도를 덮어쓰지 않게)
            foreach (MonoBehaviour behaviour in GetComponents<MonoBehaviour>())
            {
                if (behaviour == this || behaviour is Enemy.EnemyHealth) continue;
                string typeName = behaviour.GetType().Name;
                if (typeName.Contains("StateMachine") || typeName.Contains("Chase") || typeName.Contains("Attack") || typeName.Contains("Detector")
                    || typeName.Contains("Positioner") || behaviour is Enemy.EnemyAnimationController)
                {
                    behaviour.enabled = false;
                }
            }

            if (TryGetComponent(out NavMeshAgent agent)) agent.enabled = false;

            Vector3 target = _fleeTarget != null ? _fleeTarget.position : transform.position - transform.forward * 30f;
            _direction = Vector3.ProjectOnPlane(target - transform.position, Vector3.up).normalized;
            if (_direction.sqrMagnitude < 0.01f) _direction = -transform.forward;

            if (_animator != null) _animator.SetFloat(s_speed, _fleeSpeed);
            _fleeUntil = Time.time + _fleeSeconds;
        }

        private bool CanTakeDamage() =>
            _flow != null && _flow.IsWaitingFor(_reportKey) && _groggy != null && _groggy.IsDraining;

        // 속성 과부하 연습 단계에서는 맞아야 속성이 쌓이고 폭발하므로 무적을 푼다 (체력은 MinimumHealth 아래로 내려가지 않고, 도망은 하지 않는다)
        private bool CanTakeOverloadHits() => _flow != null && _flow.IsWaitingFor(_overloadKey);

        private void Update()
        {
            if (!_fleeing)
            {
                if (_health != null) _health.SetInvulnerable(!CanTakeDamage() && !CanTakeOverloadHits());
                return;
            }

            Quaternion look = Quaternion.LookRotation(_direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, look, _turnSpeed * Time.deltaTime);

            // 몸을 어느 정도 돌린 뒤부터 달린다. 땅 높이를 따라 붙인다
            if (Quaternion.Angle(transform.rotation, look) < 60f)
            {
                Vector3 next = transform.position + _direction * (_fleeSpeed * Time.deltaTime);
                if (Physics.Raycast(next + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform))
                {
                    next.y = hit.point.y;
                }
                transform.position = next;
            }

            if (_animator != null) _animator.SetFloat(s_speed, _fleeSpeed);
            if (Time.time < _fleeUntil) return;

            if (_flow != null) _flow.Report(_reportKey);
            gameObject.SetActive(false);
        }
    }
}
