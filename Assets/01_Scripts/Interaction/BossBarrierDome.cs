using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.VFX;

// 보스 광장을 덮는 결계 돔. 열리기 전에는 단단한 구 충돌체로 플레이어를 막고, 부딪힌 순간을 알린다.
// Open()을 부르면 (설정하면 잠깐 하얗게 변한 뒤) 위에서 아래로 디졸브되며 사라지고, 충돌체도 함께 꺼진다.
// 연출 값은 VFX 노출 속성(Whiten, DissolveAmount, GlowFade)으로 넘긴다
public class BossBarrierDome : MonoBehaviour
{
    private static readonly int s_whiten = Shader.PropertyToID("Whiten");
    private static readonly int s_dissolveAmount = Shader.PropertyToID("DissolveAmount");
    private static readonly int s_glowFade = Shader.PropertyToID("GlowFade");

    [Header("References")]
    [SerializeField] private VisualEffect _vfx;
    // 플레이어를 막는 단단한 구. 돔이 사라지면 끈다
    [SerializeField] private Collider _blocker;
    // 플레이어 위치를 읽을 파티. 비워 두면 씬에서 찾는다
    [SerializeField] private PartyManager _party;

    [Header("Contact")]
    // 막는 구 표면에서 이만큼 안으로 들어오면 부딪힌 것으로 본다 (캐릭터 컨트롤러 반지름 + 여유)
    [SerializeField, Min(0f)] private float _contactMargin = 1f;
    // 한 번 부딪힌 뒤 다시 알리기까지 걸리는 시간(초)
    [SerializeField, Min(0f)] private float _contactCooldown = 0.6f;
    // 부딪힌 순간 플레이어(조작 중인 캐릭터)와 돔 바깥쪽 방향을 알린다. 피격 모션 연결은 플레이어 쪽 기능이 준비되면 붙인다
    [SerializeField] private UnityEvent<Transform, Vector3> _onPlayerBumped;

    [Header("Open")]
    // 하얗게 변하는 시간과 하얀 정도(0~1). 0이면 하얗게 변하지 않고 바로 디졸브한다
    [SerializeField, Min(0f)] private float _whitenDuration = 0f;
    [SerializeField, Range(0f, 1f)] private float _whitenAmount = 0f;
    // 하얗게 된 채로 머무는 시간
    [SerializeField, Min(0f)] private float _whitenHold = 0f;
    // 디졸브 시간과 끝 값. 지면 위 반구가 모두 사라지는 값까지만 진행한다
    [SerializeField, Min(0.01f)] private float _dissolveDuration = 3.6f;
    [SerializeField, Range(0f, 1f)] private float _dissolveEnd = 0.75f;

    private float _nextContactTime;
    private bool _inContact;
    private Coroutine _openRoutine;

    public bool IsOpen { get; private set; }
    public bool IsOpening => _openRoutine != null;

    // 부딪힌 순간 (플레이어, 돔 바깥쪽 방향)
    public event Action<Transform, Vector3> PlayerBumped;
    // 열리기 시작한 순간 (디졸브 시작)
    public event Action OpenStarted;
    // 디졸브가 끝나 돔이 완전히 사라졌을 때
    public event Action Opened;

    private void Awake()
    {
        if (_vfx == null)
            _vfx = GetComponent<VisualEffect>();

        if (_party == null)
            _party = FindFirstObjectByType<PartyManager>();
    }

    private void OnEnable()
    {
        ApplyLook(0f, 0f, 1f);
    }

    private void Update()
    {
        if (IsOpen || _blocker == null || !_blocker.enabled)
            return;

        DetectContact();
    }

    // 조작 중인 캐릭터가 막는 구 표면에 닿았는지 본다. 닿은 채로 있는 동안에는 다시 알리지 않는다
    private void DetectContact()
    {
        IPartyMember member = _party != null ? _party.Current : null;

        if (member == null || member.Transform == null)
            return;

        Transform player = member.Transform;
        Vector3 closest = _blocker.ClosestPoint(player.position);
        Vector3 center = _blocker.bounds.center;
        float surface = (closest - center).magnitude;
        float distance = (player.position - center).magnitude;
        bool touching = distance <= surface + _contactMargin;

        if (touching && !_inContact && Time.time >= _nextContactTime)
        {
            Vector3 outward = player.position - center;
            outward.y = 0f;
            outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : -player.forward;
            _nextContactTime = Time.time + _contactCooldown;
            PlayerBumped?.Invoke(player, outward);
            _onPlayerBumped?.Invoke(player, outward);
        }

        _inContact = touching;
    }

    // 하얗게 변함 → 위에서 아래로 디졸브 → 충돌체를 끄고 돔을 숨긴다. 이미 열렸거나 여는 중이면 무시한다
    public void Open()
    {
        if (IsOpen || _openRoutine != null)
            return;

        _openRoutine = StartCoroutine(OpenRoutine());
        OpenStarted?.Invoke();
    }

    // 보스전이 중단됐을 때(체크포인트 부활, 이탈) 열리기 전으로 되돌린다. 돔이 다시 보이고 충돌체가 다시 막는다 (BossWaveRegistration이 부른다).
    // 열기 지점(BossBarrierGate)은 클리어 기록으로 열 수 있는지 판단하므로 다시 상호작용해 열 수 있다
    public void ResetDome()
    {
        if (_openRoutine != null)
        {
            StopCoroutine(_openRoutine);
            _openRoutine = null;
        }

        IsOpen = false;
        _inContact = false;

        if (_blocker != null)
            _blocker.enabled = true;

        if (_vfx != null)
            _vfx.enabled = true;

        ApplyLook(0f, 0f, 1f);
    }

    private IEnumerator OpenRoutine()
    {
        for (float t = 0f; t < _whitenDuration; t += Time.deltaTime)
        {
            ApplyLook(Mathf.Lerp(0f, _whitenAmount, EaseOutCubic(t / _whitenDuration)), 0f, 1f);
            yield return null;
        }

        ApplyLook(_whitenAmount, 0f, 1f);

        if (_whitenHold > 0f)
            yield return new WaitForSeconds(_whitenHold);

        for (float t = 0f; t < _dissolveDuration; t += Time.deltaTime)
        {
            float progress = t / _dissolveDuration;
            ApplyLook(_whitenAmount, Mathf.Lerp(0f, _dissolveEnd, progress), 1f - progress);
            yield return null;
        }

        ApplyLook(_whitenAmount, _dissolveEnd, 0f);

        if (_blocker != null)
            _blocker.enabled = false;

        IsOpen = true;
        _openRoutine = null;
        Opened?.Invoke();

        if (_vfx != null)
            _vfx.enabled = false;
    }

    private void ApplyLook(float whiten, float dissolve, float glow)
    {
        if (_vfx == null)
            return;

        _vfx.SetFloat(s_whiten, whiten);
        _vfx.SetFloat(s_dissolveAmount, dissolve);
        _vfx.SetFloat(s_glowFade, glow);
    }

    // 처음에 빠르고 끝으로 갈수록 느려진다. f(x) = 1 - (1 - x)^3
    private static float EaseOutCubic(float x)
    {
        float inverse = 1f - Mathf.Clamp01(x);
        return 1f - inverse * inverse * inverse;
    }
}
