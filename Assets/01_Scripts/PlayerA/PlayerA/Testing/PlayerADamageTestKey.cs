using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// 테스트 전용: 테스트 키(L)를 누르면 (지연 시간 뒤에) A가 피해를 받는다. 적 공격과 같은 입구(PlayerAHurtbox.TakeDamage)로 넣으므로
// 무적, 대시 회피, 피격 반응이 실제 전투와 똑같이 적용된다. 점검이 끝나면 이 컴포넌트를 떼면 된다.
public class PlayerADamageTestKey : MonoBehaviour
{
    [SerializeField] private InputActionReference _testKey;
    [SerializeField] private PlayerAHurtbox _hurtbox;
    [SerializeField] private float _damage = 10f;
    [SerializeField] private DamageElement _element = DamageElement.None;

    [Tooltip("맞은 지점을 플레이어 앞쪽 몇 m에 둘지 (Hurtbox 오브젝트가 몸 중심 높이에 있다). 실제 공격은 자기 착탄 지점을 넘긴다")]
    [SerializeField] private float _hitPointForward = 0.6f;

    [Tooltip("키를 누른 뒤 피해가 들어가기까지의 시간(초). 0이면 즉시. 회피 키를 먼저 눌러 두고 타격 순간이 무적 구간에 들어오는지 확인할 때 쓴다 (적 공격처럼 월드 시간을 따른다)")]
    [SerializeField, Min(0f)] private float _delay = 0.5f;

    private PlayerADodge _dodge;

    private void OnEnable()
    {
        if (_testKey == null || _hurtbox == null)
        {
            Debug.LogWarning("PlayerADamageTestKey에 Test Key 또는 Hurtbox가 연결되지 않았습니다.", this);

            return;
        }

        _testKey.action.performed += OnTestKey;
        _testKey.action.Enable();
        _hurtbox.Damaged += OnDamaged;
        _hurtbox.Blocked += OnBlocked;
        _hurtbox.Evaded += OnEvaded;

        _dodge = _hurtbox.transform.root.GetComponentInChildren<PlayerADodge>(true);

        if (_dodge != null)
            _dodge.EvadeJudged += OnEvadeJudged;
    }

    private void OnDisable()
    {
        StopAllCoroutines();

        if (_dodge != null)
            _dodge.EvadeJudged -= OnEvadeJudged;

        if (_testKey != null)
        {
            _testKey.action.performed -= OnTestKey;
            _testKey.action.Disable();
        }

        if (_hurtbox != null)
        {
            _hurtbox.Damaged -= OnDamaged;
            _hurtbox.Blocked -= OnBlocked;
            _hurtbox.Evaded -= OnEvaded;
        }
    }

    private void OnTestKey(InputAction.CallbackContext context)
    {
        if (_delay <= 0f)
        {
            Hit();
            return;
        }

        Debug.Log($"[테스트 키] {_delay}초 뒤 타격 예정", this);
        StartCoroutine(HitAfterDelay());
    }

    private IEnumerator HitAfterDelay()
    {
        yield return new WaitForSeconds(_delay);

        Hit();
    }

    private void Hit()
    {
        Transform target = _hurtbox.transform;

        // 피해가 앞에서 날아온 것처럼 맞은 지점을 플레이어 바로 앞(몸 중심 높이)에 둔다. 이펙트가 그 지점에 나온다
        Vector3 hitPoint = target.position + target.forward * _hitPointForward;

        _hurtbox.TakeDamage(new DamageInfo
        {
            Amount = _damage,
            Element = _element,
            Point = hitPoint,
            Direction = -target.forward,
            Source = gameObject,
        });
    }

    private void OnDamaged(DamageInfo info)
    {
        Debug.Log($"[테스트 키] A 피해 {info.Amount} 받음", this);
    }

    private void OnBlocked(DamageInfo info)
    {
        Debug.Log("[테스트 키] 피격 후 무적 시간이라 무시됨", this);
    }

    private void OnEvadeJudged(float elapsed, bool perfect)
    {
        Debug.Log(perfect
            ? $"[테스트 키] 타이밍 대시 성공 (대시 시작 후 {elapsed:F3}초)"
            : $"[테스트 키] 일반 회피 (대시 시작 후 {elapsed:F3}초, 판정 시간 초과)", this);
    }

    private void OnEvaded(DamageInfo info)
    {
        Debug.Log("[테스트 키] 대시 무적으로 회피함", this);
    }
}
