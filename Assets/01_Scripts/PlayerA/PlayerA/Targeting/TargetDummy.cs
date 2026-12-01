using UnityEngine;

// 타겟팅 테스트용 더미. 적 오브젝트(캡슐 등)에 붙이면 타겟 후보로 등록된다.
// 실제 적은 이 컴포넌트 대신 자기 스크립트에서 ITargetable을 구현하고 Register/Unregister만 부르면 된다.
public class TargetDummy : MonoBehaviour, ITargetable, IDamageable
{
    [SerializeField] private Vector3 _aimOffset = new Vector3(0f, 1f, 0f);
    [SerializeField] private bool _targetable = true;
    [SerializeField, Min(1f)] private float _maxHealth = 100f;
    [Tooltip("체력이 0이 되면 타겟팅 불가가 된다 (끄면 계속 맞는 샌드백)")]
    [SerializeField] private bool _becomeUntargetableOnDeath = false;

    public float Health { get; private set; }

    public Vector3 AimPosition => transform.position + _aimOffset;
    public bool IsTargetable => isActiveAndEnabled && _targetable && (!_becomeUntargetableOnDeath || Health > 0f);

    private void Awake() => Health = _maxHealth;

    private void OnEnable() => TargetRegistry.Register(this);
    private void OnDisable() => TargetRegistry.Unregister(this);

    public void TakeDamage(DamageInfo info)
    {
        bool wasAlive = Health > 0f;

        FloatingDamage.Show(info, transform);
        Health = Mathf.Max(0f, Health - info.Amount);

        if (wasAlive && Health <= 0f)
            FloatingDamage.ShowKill(transform);

        Debug.Log($"{name} 피해 {info.Amount} (남은 체력 {Health}/{_maxHealth})", this);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(AimPosition, 0.2f);
    }
}
