using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// 테스트 전용: 피격/패링/회피 점검을 키 재바인딩 없이 한 번에 하는 장치. 키가 서로 달라서 씬에 하나만 두면 되고,
// 화면 왼쪽 위에 키 안내와 판정 결과(패링/회피/피격/무시 횟수, 패링 구간 남은 시간)가 계속 보인다.
// 적 공격과 같은 입구(PlayerAHurtbox.TakeDamage, IParryReceiver)로 넣으므로 무적, 대시 회피, 패링, 피격 반응이 실제 전투와 똑같이 적용된다.
// 조작 중인 캐릭터(활성 Hurtbox)를 자동으로 따라가므로 교체해도 다시 연결할 필요가 없다. 점검이 끝나면 이 컴포넌트를 떼면 된다.
//   즉발 피격:       신호 없이 바로 피해 (피격 모션, 무적, 대시 회피 확인)
//   패링 공격:       패링 신호를 보내고 부딪치는 순간 뒤 허용 시간에 피해를 넣는다 (적 공격과 같은 순서. 패링 입력을 못 맞추면 맞는다)
//   패링 강제 성공: 입력과 타이밍 판정 없이 무조건 패링에 성공시키고, 그 공격의 피해가 막히는지 본다 (패링 모션/연출/차단 확인용)
//   교체 패링 강제 성공: B를 조작 중일 때 누른다. 입력과 타이밍 판정 없이 교체 패링에 성공시켜 A가 들어와 패링하고, 그 공격의 피해가 막히는지 본다
//   자동 반복:       패링 공격을 일정 간격으로 계속 보낸다 (손을 떼고 타이밍 연습)
//   회복/초기화:     체력을 채우고 횟수를 0으로 되돌린다
public class PlayerACombatTestRig : MonoBehaviour
{
    [Header("Keys")]
    [SerializeField] private Key _instantHitKey = Key.F5;
    [SerializeField] private Key _parryAttackKey = Key.F6;
    [SerializeField] private Key _forceParryKey = Key.F7;
    [SerializeField] private Key _swapParryKey = Key.F10;
    [SerializeField] private Key _autoLoopKey = Key.F8;
    [SerializeField] private Key _resetKey = Key.F9;

    [Header("Damage")]
    [SerializeField] private float _damage = 10f;
    [SerializeField] private DamageElement _element = DamageElement.None;

    [Tooltip("맞은 지점을 플레이어 앞쪽 몇 m에 둘지 (Hurtbox 오브젝트가 몸 중심 높이에 있다)")]
    [SerializeField] private float _hitPointForward = 0.6f;

    [Tooltip("즉발 피격 키를 누른 뒤 피해가 들어가기까지의 시간(초). 0이면 즉시. 대시를 먼저 눌러 두고 타격 순간이 무적 구간에 들어오는지 볼 때 쓴다")]
    [SerializeField, Min(0f)] private float _instantHitDelay = 0f;

    [Header("Parry")]
    [Tooltip("패링 신호를 보낸 뒤 공격이 부딪치기까지의 시간(초). 적 공격이 신호에 담아 보내는 값에 해당한다")]
    [SerializeField, Min(0.05f)] private float _parryLeadTime = 1f;

    [Tooltip("패링 성공 뒤 적에게 패링당했다고 알릴지, 막는 순간 알릴지. 켜면 입력 순간 알린다 (Elite 방식)")]
    [SerializeField] private bool _resolveOnInput = false;

    [Tooltip("신호를 보낸 적 역할. 패링 때 플레이어가 바라볼 방향과 흔들림 방향에 쓰인다. 비워 두면 이 오브젝트를 쓴다 (TargetDummy를 끌어 놓으면 편하다)")]
    [SerializeField] private Transform _signalSource;

    [Header("Auto loop")]
    [Tooltip("자동 반복에서 한 번의 패링 공격이 끝난 뒤 다음 신호까지 쉬는 시간(초)")]
    [SerializeField, Min(0f)] private float _autoLoopGap = 1.5f;

    [Header("Overlay")]
    [SerializeField] private bool _showOverlay = true;

    private PlayerAHurtbox _hurtbox;
    private PlayerAParry _parry;
    private PlayerADodge _dodge;
    private PlayerAHealth _health;

    private int _damagedCount;
    private int _parriedCount;
    private int _evadedCount;
    private int _blockedCount;
    private int _parryStartedCount;
    private string _lastEvade = "-";

    private Coroutine _autoLoop;
    private GUIStyle _style;
    private readonly StringBuilder _builder = new StringBuilder();

    private void OnDisable()
    {
        StopAllCoroutines();
        _autoLoop = null;
        Unbind();
    }

    private void Update()
    {
        if (_hurtbox == null || !_hurtbox.isActiveAndEnabled)
            Bind(FindActiveHurtbox());

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        if (WasPressed(keyboard, _instantHitKey))
            StartCoroutine(HitAfter(_instantHitDelay));

        if (WasPressed(keyboard, _parryAttackKey))
            StartCoroutine(ParryAttack());

        if (WasPressed(keyboard, _forceParryKey))
            StartCoroutine(ForcedParryAttack());

        if (WasPressed(keyboard, _swapParryKey))
            StartCoroutine(ForcedSwapParry());

        if (WasPressed(keyboard, _autoLoopKey))
            ToggleAutoLoop();

        if (WasPressed(keyboard, _resetKey))
            ResetAll();
    }

    private static bool WasPressed(Keyboard keyboard, Key key)
    {
        return key != Key.None && keyboard[key].wasPressedThisFrame;
    }

    // 지금 조작 중인 캐릭터의 Hurtbox (교체로 꺼진 쪽은 건너뛴다)
    private static PlayerAHurtbox FindActiveHurtbox()
    {
        foreach (PlayerAHurtbox candidate in FindObjectsByType<PlayerAHurtbox>(FindObjectsSortMode.None))
        {
            if (candidate.isActiveAndEnabled)
                return candidate;
        }

        return null;
    }

    private void Bind(PlayerAHurtbox hurtbox)
    {
        if (hurtbox == _hurtbox)
            return;

        Unbind();
        _hurtbox = hurtbox;

        if (_hurtbox == null)
            return;

        Transform root = _hurtbox.transform.root;
        _parry = root.GetComponentInChildren<PlayerAParry>(true);
        _dodge = root.GetComponentInChildren<PlayerADodge>(true);
        _health = root.GetComponentInChildren<PlayerAHealth>(true);

        _hurtbox.Damaged += OnDamaged;
        _hurtbox.Parried += OnParried;
        _hurtbox.Evaded += OnEvaded;
        _hurtbox.Blocked += OnBlocked;

        if (_parry != null)
            _parry.ParryStarted += OnParryStarted;

        if (_dodge != null)
            _dodge.EvadeJudged += OnEvadeJudged;
    }

    private void Unbind()
    {
        if (_hurtbox != null)
        {
            _hurtbox.Damaged -= OnDamaged;
            _hurtbox.Parried -= OnParried;
            _hurtbox.Evaded -= OnEvaded;
            _hurtbox.Blocked -= OnBlocked;
        }

        if (_parry != null)
            _parry.ParryStarted -= OnParryStarted;

        if (_dodge != null)
            _dodge.EvadeJudged -= OnEvadeJudged;

        _hurtbox = null;
        _parry = null;
        _dodge = null;
        _health = null;
    }

    private IEnumerator HitAfter(float delay)
    {
        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        Hit();
    }

    // 적 공격과 같은 순서: 신호 -> (부딪치는 순간 + 허용 시간) 뒤 피해
    private IEnumerator ParryAttack()
    {
        SendParrySignal();

        yield return new WaitForSeconds(_parryLeadTime + ParrySignal.DefaultAcceptTime);

        Hit();
    }

    // 신호를 보내자마자 패링에 성공시키고, 패링이 막는 구간이 끝날 때쯤 피해를 넣는다 (막히면 Parried로 센다)
    private IEnumerator ForcedParryAttack()
    {
        if (_parry == null)
        {
            Debug.LogWarning("[테스트 장치] 활성 PlayerAParry를 찾지 못해 패링을 시키지 못했습니다.", this);
            yield break;
        }

        ParrySignal signal = CreateSignal();

        if (!_parry.ForceParry(signal))
            Debug.LogWarning("[테스트 장치] 패링을 시작하지 못했습니다 (스킬 등 다른 행동 중일 수 있습니다).", this);

        yield return new WaitForSeconds(Mathf.Min(signal.Duration, signal.AcceptBefore) + signal.AcceptAfter);

        Hit();
    }

    // B를 조작 중일 때: 신호를 열자마자 교체해서 교체 패링을 성립시키고(구간을 허용 범위 안으로 당겨 연다), 등장한 A가 막는 구간이 끝날 때쯤 피해를 넣는다.
    // 피해는 교체로 새로 조작하게 된 A의 Hurtbox로 간다 (Hit이 그때 다시 찾는다)
    private IEnumerator ForcedSwapParry()
    {
        PlayerBParryWindow window = FindActiveBParryWindow();
        PartyManager party = FindFirstObjectByType<PartyManager>();

        if (window == null || party == null)
        {
            Debug.LogWarning("[테스트 장치] 교체 패링은 PlayerB를 조작 중일 때만 쓸 수 있습니다 (활성 PlayerBParryWindow 또는 PartyManager 없음).", this);
            yield break;
        }

        ParrySignal signal = CreateSignal();
        signal = signal.WithDuration(Mathf.Min(signal.Duration, signal.AcceptBefore * 0.5f));

        window.ReceiveParrySignal(signal);

        if (!party.TrySwitchToNext())
        {
            Debug.LogWarning("[테스트 장치] 교체하지 못했습니다 (교체 쿨타임이거나 스킬 중일 수 있습니다).", this);
            yield break;
        }

        yield return new WaitForSeconds(signal.Duration + signal.AcceptAfter);

        Hit();
    }

    private static PlayerBParryWindow FindActiveBParryWindow()
    {
        foreach (PlayerBParryWindow candidate in FindObjectsByType<PlayerBParryWindow>(FindObjectsSortMode.None))
        {
            if (candidate.isActiveAndEnabled)
                return candidate;
        }

        return null;
    }

    private void SendParrySignal()
    {
        if (_parry == null)
        {
            Debug.LogWarning("[테스트 장치] 활성 PlayerAParry를 찾지 못해 패링 신호를 보내지 못했습니다.", this);
            return;
        }

        _parry.ReceiveParrySignal(CreateSignal());
    }

    private ParrySignal CreateSignal()
    {
        GameObject source = _signalSource != null ? _signalSource.gameObject : gameObject;

        return new ParrySignal(_parryLeadTime, source, resolveOnInput: _resolveOnInput);
    }

    private void Hit()
    {
        // 교체 직후처럼 조작 캐릭터가 바뀐 뒤에는 Update가 다시 연결하기 전이라 여기서도 확인한다
        if (_hurtbox == null || !_hurtbox.isActiveAndEnabled)
            Bind(FindActiveHurtbox());

        if (_hurtbox == null)
        {
            Debug.LogWarning("[테스트 장치] 활성 PlayerAHurtbox를 찾지 못해 피해를 넣지 못했습니다.", this);
            return;
        }

        Transform target = _hurtbox.transform;

        // 피해가 앞에서 날아온 것처럼 맞은 지점을 플레이어 바로 앞(몸 중심 높이)에 둔다. 이펙트가 그 지점에 나온다
        Vector3 hitPoint = target.position + target.forward * _hitPointForward;
        GameObject source = _signalSource != null ? _signalSource.gameObject : gameObject;

        _hurtbox.TakeDamage(new DamageInfo
        {
            Amount = _damage,
            Element = _element,
            Point = hitPoint,
            Direction = -target.forward,
            Source = source,
        });
    }

    private void ToggleAutoLoop()
    {
        if (_autoLoop != null)
        {
            StopCoroutine(_autoLoop);
            _autoLoop = null;
            return;
        }

        _autoLoop = StartCoroutine(AutoLoop());
    }

    private IEnumerator AutoLoop()
    {
        while (true)
        {
            yield return ParryAttack();
            yield return new WaitForSeconds(_autoLoopGap);
        }
    }

    private void ResetAll()
    {
        _damagedCount = 0;
        _parriedCount = 0;
        _evadedCount = 0;
        _blockedCount = 0;
        _parryStartedCount = 0;
        _lastEvade = "-";

        if (_health != null)
            _health.RestoreFull();
    }

    private void OnDamaged(DamageInfo info) => _damagedCount++;
    private void OnParried(DamageInfo info) => _parriedCount++;
    private void OnEvaded(DamageInfo info) => _evadedCount++;
    private void OnBlocked(DamageInfo info) => _blockedCount++;
    private void OnParryStarted(ParrySignal signal, ParryInput input) => _parryStartedCount++;

    private void OnEvadeJudged(float elapsed, bool perfect)
    {
        _lastEvade = perfect ? $"타이밍 대시 성공 ({elapsed:F3}s)" : $"일반 회피 ({elapsed:F3}s)";
    }

    private void OnGUI()
    {
        if (!_showOverlay)
            return;

        if (_style == null)
        {
            _style = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14,
                richText = true,
                padding = new RectOffset(10, 10, 8, 8),
            };
        }

        _builder.Clear();
        _builder.AppendLine("<b>피격 / 패링 테스트</b>");
        _builder.AppendLine($"{_instantHitKey}  즉발 피격 ({_damage}, 지연 {_instantHitDelay:F1}s)");
        _builder.AppendLine($"{_parryAttackKey}  패링 공격 (신호 -> {_parryLeadTime:F1}s 뒤 타격)");
        _builder.AppendLine($"{_forceParryKey}  패링 강제 성공 (입력 없이)");
        _builder.AppendLine($"{_swapParryKey}  교체 패링 강제 성공 (B 조작 중)");
        _builder.AppendLine($"{_autoLoopKey}  자동 반복 [{(_autoLoop != null ? "켜짐" : "꺼짐")}]");
        _builder.AppendLine($"{_resetKey}  체력 회복 + 횟수 초기화");
        _builder.AppendLine();

        if (_hurtbox == null)
        {
            _builder.AppendLine("<color=#ff6666>활성 PlayerAHurtbox 없음 (B 조작 중이면 F10만 동작)</color>");
        }
        else
        {
            if (_health != null)
                _builder.AppendLine($"체력 {_health.Current:F0} / {_health.Max:F0}");

            _builder.AppendLine($"피격 {_damagedCount}  패링 {_parriedCount}  회피 {_evadedCount}  무시 {_blockedCount}");
            _builder.AppendLine($"패링 모션 시작 {_parryStartedCount}회");
            _builder.AppendLine($"마지막 회피: {_lastEvade}");

            if (_parry != null && _parry.IsWindowOpen)
            {
                string state = _parry.IsInAcceptRange ? "<color=#66ff66>지금 누르면 패링</color>" : "대기";
                _builder.AppendLine($"패링 구간: 타격까지 {_parry.TimeToHit:F2}s  {state}");
            }
        }

        GUI.Box(new Rect(10f, 10f, 400f, 240f), _builder.ToString(), _style);
    }
}
