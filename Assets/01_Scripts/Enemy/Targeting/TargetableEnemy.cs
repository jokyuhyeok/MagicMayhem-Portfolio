using UnityEngine;

namespace Enemy
{
    [RequireComponent(typeof(EnemyHealth))]
    public class TargetableEnemy : MonoBehaviour, ITargetable, IAutoAimTarget, IHideableTarget
    {
        [Header("Settings")]
        [Tooltip("락온·조준이 바라볼 기준(가슴 뼈 등). 비워 두면 루트 위치 + 오프셋을 쓴다. 뼈를 쓰면 크기와 애니메이션을 그대로 따라간다")]
        [SerializeField] private Transform _aimPoint;
        [Tooltip("기준 위치에서 더할 월드 오프셋(미터). 기준 뼈가 없을 때 주로 쓴다")]
        [SerializeField] private Vector3 _aimOffset = new Vector3(0f, 1f, 0f);

        private EnemyHealth _health;
        private bool _autoAimExcluded;

        public Vector3 AimPosition => (_aimPoint != null ? _aimPoint.position : transform.position) + _aimOffset;
        public bool IsTargetable => isActiveAndEnabled && !_health.IsDead && !IsHidden;
        public bool CanAutoAim => !_autoAimExcluded;
        public bool IsHidden { get; private set; }

        // 잠깐 숨긴다 (Lusif 사라졌다 찌르기). 숨은 동안은 타겟이 될 수 없어 락온이 풀리지만 목록에는 남아 있어서,
        // 락온 쪽이 숨어서 풀린 것을 알아보고 나타날 때 다시 잡을 수 있다
        public void SetHidden(bool hidden)
        {
            IsHidden = hidden;
        }

        // 자동 조준에서 잠시 뺀다 (Lusif 페이즈 전환 중 무적일 때). 락온은 그대로 된다
        public void SetAutoAimExcluded(bool excluded)
        {
            _autoAimExcluded = excluded;
        }

        private void Awake()
        {
            _health = GetComponent<EnemyHealth>();
        }

        private void OnEnable()
        {
            TargetRegistry.Register(this);
        }

        private void OnDisable()
        {
            TargetRegistry.Unregister(this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(AimPosition, 0.2f);
        }
    }
}
