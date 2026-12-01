using UnityEngine;

// 테스트용 공격 더미: 정한 간격마다 앞쪽 원 안의 플레이어에게 피해를 준다
// 실제 적 공격이 오기 전까지 B의 피격·무적·회피를 시험하는 용도 (계획표: "공격용 더미로 먼저 만든다")
//
// 적(ITargetable)과 자기 자신은 때리지 않는다 → 플레이어(PlayerBHurtbox, PlayerAHurtbox)만 맞는다
// 공격 직전 TelegraphTime 동안 색이 바뀌어 회피 타이밍을 볼 수 있다
// 되살리기(F5)는 PlayerBPartyTestHelper가 맡는다 (A·B 모두, 전멸이면 씬 다시 열기)
// SendParrySignal을 켜면 예고 색이 바뀌는 순간 원 안의 플레이어에게 패링 신호를 보낸다 (엘리트의 패링 가능 공격 흉내)
//   예고 시간 동안 패링 구간이 열린다 → 그때 교체(C)하면 교체지원 패링
// 적 대상(ITargetable)으로 등록된다 → 자동 조준·휠 고정·극한 회피 강화 공격이 이 더미를 노린다 (피해는 받지 않는다)
public class PlayerBAttackDummy : MonoBehaviour, ITargetable
{
    private const int BufferSize = 16;

    [SerializeField, Min(0.1f)] private float _interval = 1.5f;      // 공격 간격(초)
    [SerializeField, Min(0f)] private float _telegraphTime = 0.4f;    // 공격 전에 색이 바뀌는 시간(초)
    [SerializeField, Min(0f)] private float _damage = 10f;            // 한 번에 주는 피해
    [SerializeField, Min(0.1f)] private float _radius = 1.3f;         // 공격 원 반지름(m)
    [SerializeField] private float _forward = 1.2f;                   // 원 중심이 앞쪽으로 떨어진 거리(m)
    [SerializeField] private Renderer _renderer;                      // 예고 색을 바꿀 몸 (비우면 자기 것)
    [SerializeField] private Color _telegraphColor = new Color(1f, 0.3f, 0.1f);

    [Header("Parry Test")]
    [SerializeField] private bool _sendParrySignal = true;            // 예고 순간 패링 신호를 보낸다
    [SerializeField] private bool _targetable = true;                 // 적 대상으로 등록한다 (끄면 조준·고정·강화 공격 대상에서 빠진다)
    [SerializeField] private Vector3 _aimOffset = new Vector3(0f, 1f, 0f); // 조준 높이
    [SerializeField, Min(0f)] private float _parryWindowExtra = 0.1f; // 예고 시간보다 이만큼(초) 더 길게 연다 (공격 순간까지 여유)

    private readonly Collider[] _buffer = new Collider[BufferSize];
    private float _timer;
    private Color _baseColor;
    private MaterialPropertyBlock _block; // 재질을 복사하지 않고 색만 바꾼다
    private bool _telegraphing;           // 지금 예고 색인가 (바뀔 때만 색을 칠한다)

    private Vector3 Center => transform.position + transform.forward * _forward;

    // ITargetable: 조준 위치와 대상 여부
    public Vector3 AimPosition => transform.position + _aimOffset;
    public bool IsTargetable => isActiveAndEnabled && _targetable;

    // --------------------- Unity 함수 -------------------------------------------------

    private void OnEnable()
    {
        TargetRegistry.Register(this);
    }

    private void OnDisable()
    {
        TargetRegistry.Unregister(this);
    }

    private void Awake()
    {
        if (_renderer == null) _renderer = GetComponentInChildren<Renderer>();

        _block = new MaterialPropertyBlock();
        _baseColor = _renderer != null && _renderer.sharedMaterial != null ? _renderer.sharedMaterial.color : Color.white;
        _timer = _interval;
    }

    private void Update()
    {
        _timer -= Time.deltaTime;

        bool telegraphing = _timer <= _telegraphTime;

        if (telegraphing != _telegraphing)
        {
            _telegraphing = telegraphing;
            SetColor(telegraphing ? _telegraphColor : _baseColor);

            if (telegraphing && _sendParrySignal) SendParrySignal();
        }

        if (_timer > 0f) return;

        _timer = _interval;
        Attack();
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void Attack()
    {
        int count = Physics.OverlapSphereNonAlloc(Center, _radius, _buffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider other = _buffer[i];

            if (CombatHit.IsOwn(other, transform)) continue;
            if (other.GetComponentInParent<ITargetable>() != null) continue; // 적은 때리지 않는다

            IDamageable target = other.GetComponentInParent<IDamageable>();

            if (target == null) continue;

            Vector3 direction = other.transform.position - transform.position;
            direction.y = 0f;

            target.TakeDamage(new DamageInfo
            {
                Amount = _damage,
                Point = PlayerBHitRule.ClosestPoint(other, Center),
                Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward,
                Source = gameObject
            });
        }
    }

    // 원 안의 플레이어(IParryReceiver)에게 "곧 때린다, 지금 패링할 수 있다" 신호를 보낸다
    private void SendParrySignal()
    {
        int count = Physics.OverlapSphereNonAlloc(Center, _radius, _buffer, ~0, QueryTriggerInteraction.Ignore);
        ParrySignal signal = new ParrySignal(_telegraphTime + _parryWindowExtra, gameObject);

        for (int i = 0; i < count; i++)
        {
            Collider other = _buffer[i];

            if (CombatHit.IsOwn(other, transform)) continue;

            // B는 몸(PlayerB)에, A는 자식(Controller/Parry)에 받는 쪽이 있다 → 위로 먼저 찾고 없으면 아래로 찾는다
            IParryReceiver receiver = other.GetComponentInParent<IParryReceiver>() ?? other.GetComponentInChildren<IParryReceiver>();

            if (receiver != null) receiver.ReceiveParrySignal(signal);
        }
    }

    private void SetColor(Color color)
    {
        if (_renderer == null) return;

        _block.SetColor("_BaseColor", color);
        _block.SetColor("_Color", color);
        _renderer.SetPropertyBlock(_block);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(Center, _radius);
    }
}
