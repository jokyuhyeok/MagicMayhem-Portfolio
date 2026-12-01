using UnityEngine;

// 극한 회피 흐름 (판정은 PlayerBDodge.TryEvade, 수치는 PlayerBDodgeData.Perfect)
// 1. 성공: 빛 터짐, 월드 슬로우, 화면 표시(채도·비네트). A처럼 B는 막은 순간부터 실제 시간 → 남은 회피를 정상 속도로 마치고 바로 움직인다
// 2. 유효 시간(막은 순간부터 WindowTime, 실제 시간): 좌클릭하면 강화 공격 (회피 중에 눌러도 회피 후반에 낸다)
// 3. 강화 공격: 방금 피한 공격의 주인에게 돌진해 벤다. 월드는 더 느리게, 맞는 순간 슬로우가 풀리고 끝나면 다음 좌클릭은 2타
// 4. 유효 시간이 끝날 때까지 좌클릭이 없으면 그냥 회피
// 화면 표시는 PlayerBPerfectDodgeScreen, 칼 빛은 PlayerBSwordGlow, 잔상은 PlayerBPerfectDodgeAfterimage(ShowAfterimage를 읽는다)
public class PlayerBPerfectDodge : MonoBehaviour
{
    private const int ComboStepAfterCounter = 1; // 강화 공격 뒤 다음 좌클릭은 2타 (0 = 1타)

    [SerializeField] private PlayerBDodge _dodge;          // 비어 있으면 같은 오브젝트에서 찾는다
    [SerializeField] private PlayerBAttack _attack;        // 강화 공격 뒤 2타로 잇는다. 비어 있으면 같은 오브젝트에서 찾는다
    [SerializeField] private PlayerBMove _move;            // 유효 시간 이동 속도. 비어 있으면 같은 오브젝트에서 찾는다
    [SerializeField] private PlayerBSwordHitbox _hitbox;   // 칼 빛을 붙일 칼날을 읽는다. 비어 있으면 같은 오브젝트에서 찾는다

    [Tooltip("강화 공격 스킬 (Slot = None인 PlayerBSkill, 데이터 Skill_PlayerB_PerfectDodgeCounter). 비우면 강화 공격 없이 슬로우만")]
    [SerializeField] private PlayerBSkill _counter;

    [Tooltip("막는 순간 연출(EvadeFeel)의 이펙트를 낼 기준 (몸 중심, 보통 Hips). 비우면 B 위치")]
    [SerializeField] private Transform _feelAnchor;

    // 막는 순간 연출을 B 기준으로 낸다 (A처럼: 연출 안의 캐릭터 기준 이펙트가 B 몸에 생긴다. 조작 중일 때만)
    private sealed class FeelSource : IFeelSource
    {
        private readonly PlayerBInputHandler _input;
        private readonly Transform _anchor;

        public FeelSource(PlayerBInputHandler input, Transform anchor)
        {
            _input = input;
            _anchor = anchor;
        }

        public bool IsControlled => _input == null || _input.IsControlled;
        public Transform FeelAnchor => _anchor;
        public FeelMaterialTarget FeelMaterials => null;
    }

    private FeelSource _feelSource;

    private int _slowId;             // 월드 슬로우 시간 요청 번호 (0이면 없음)
    private int _counterSlowId;      // 강화 공격 동안 더 느리게 하는 시간 요청 번호 (0이면 없음)
    private readonly PlayerBPerfectDodgeScreen _screen = new PlayerBPerfectDodgeScreen(); // 화면 채도·비네트
    private PlayerBSwordGlow _glow;  // 칼 빛 (Awake에서 칼 판정으로 만든다)
    private bool _counterHit;        // 강화 공격이 맞았다 (화면 표시 0)
    private bool _exempt;            // B만 실제 시간으로 움직이는 중 (회피 구간이 끝난 뒤)
    private float _windowTimer;      // 0보다 크면 강화 유효 시간 (막은 순간부터 실제 시간으로 줄어든다)
    private float _slowTimer;        // 월드 슬로우가 남은 시간 (막은 순간부터 실제 시간으로 줄어든다)
    private bool _counterRequested;  // 유효 시간 중 좌클릭이 들어왔다 (시전할 수 있을 때까지 기억)
    private bool _counterRunning;    // 강화 공격 중
    private ITargetable _counterTarget; // 강화 공격이 노릴 적 (방금 피한 공격의 주인)

    private PlayerBDodgeData.PerfectDodge Data => _dodge.PerfectData;

    // 극한 회피 중인가 (막은 순간부터 강화 유효 시간이 끝나거나 강화 공격이 끝날 때까지. 슬로우는 그 안에서 먼저 풀린다)
    public bool IsActive => _slowId != 0 || _counterRunning || _windowTimer > 0f;

    // 유효 시간인가 (이 동안 좌클릭 = 강화 공격). 회피 구간에 누른 좌클릭도 받는다
    public bool IsWindowOpen => _windowTimer > 0f;

    // 강화 공격 중인가
    public bool IsCounterRunning => _counterRunning;

    // 잔상을 낼 때인가 (회피 구간 + 유효 시간 + 강화 공격)
    public bool ShowAfterimage => IsActive;

    // 유효 시간의 남은 초 (회피 구간 동안은 아직 줄지 않아 전체 시간). 몸 빛 깜박임(PlayerBEmpowerLook)이 읽는다
    public float WindowRemaining => Mathf.Max(0f, _windowTimer);

    // 유효 시간 전체 길이(초)
    public float WindowTime => _dodge != null ? Data.WindowTime : 0f;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_dodge == null) _dodge = GetComponent<PlayerBDodge>();
        if (_attack == null) _attack = GetComponent<PlayerBAttack>();
        if (_move == null) _move = GetComponent<PlayerBMove>();
        if (_hitbox == null) _hitbox = GetComponent<PlayerBSwordHitbox>();

        _glow = new PlayerBSwordGlow(_hitbox);
        _feelSource = new FeelSource(GetComponent<PlayerBInputHandler>(), _feelAnchor != null ? _feelAnchor : transform);

        if (_dodge == null)
        {
            Debug.LogError("PlayerBPerfectDodge에 PlayerBDodge를 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (_counter == null)
        {
            Debug.LogWarning("PlayerBPerfectDodge에 강화 공격 스킬(_counter)이 없어 슬로우만 걸립니다.", this);
        }
    }

    private void OnEnable()
    {
        if (_dodge != null) _dodge.PerfectDodgeEvaded += HandleEvaded;
        if (_counter != null) _counter.AreaHitPlayed += HandleCounterHit;
    }

    private void OnDisable()
    {
        if (_dodge != null) _dodge.PerfectDodgeEvaded -= HandleEvaded;
        if (_counter != null) _counter.AreaHitPlayed -= HandleCounterHit;

        // 교체로 퇴장하는 등 꺼지면 슬로우·화면 표시가 남지 않게 바로 푼다
        EndPerfect(0f);
        _screen.Clear();
    }

    private void OnDestroy()
    {
        _screen.Destroy();
    }

    private void Update()
    {
        UpdateScreen(); // 끝난 뒤에도 남은 표시가 사라지도록 먼저

        if (!IsActive) return;

        _glow.Tick(Data.GlowColor, Data.GlowIntensity, Data.GlowRange);

        // 강화 공격 중: 끝나면 슬로우를 풀고 다음 좌클릭을 2타로
        if (_counterRunning)
        {
            if (_counter.IsCasting) return;

            EndPerfect(Data.ResumeTime);

            if (_attack != null) _attack.ContinueFrom(ComboStepAfterCounter);
            return;
        }

        // 좌클릭이 들어와 있으면 시전할 수 있을 때(회피 후반·끝) 바로 강화 공격
        if (_counterRequested && TryStartCounter()) return;

        // A처럼 막은 순간부터 실제 시간으로 센다: 슬로우(SlowDuration)가 먼저 풀리고, 강화 유효 시간(WindowTime)은 더 남는다
        float deltaTime = Time.unscaledDeltaTime;
        _windowTimer -= deltaTime;

        if (_slowId != 0)
        {
            _slowTimer -= deltaTime;

            if (_slowTimer <= 0f) ReleaseSlow(Data.ResumeTime);
        }

        // 유효 시간 끝: 좌클릭이 없었으면 그냥 회피로 끝
        if (_windowTimer <= 0f) EndPerfect(Data.ResumeTime);
    }

    // --------------------- 다른 스크립트가 부르는 함수 -------------------------------------------

    // 일반 공격이 좌클릭을 받았을 때 먼저 물어본다. 유효 시간이면 이 좌클릭을 강화 공격으로 가져가고 true
    public bool TryTakeAttack()
    {
        if (!IsWindowOpen || _counter == null || _counterRunning) return false;

        _counterRequested = true;
        TryStartCounter(); // 지금 시전할 수 있으면 바로 (회피 앞부분이면 Update가 다시 시도)
        return true;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 극한 회피 성공: 빛·연출, 월드 슬로우(B는 바로 실제 시간), 화면 표시, 칼 빛, 재발동 막기
    private void HandleEvaded()
    {
        PlayerBDodgeData.PerfectDodge data = Data;

        SpawnFlash(data);

        if (data.EvadeFeel != null) GameFeel.Play(_feelSource, data.EvadeFeel);

        GameObject source = _dodge.PerfectEvadedSource;
        _counterTarget = source != null ? source.GetComponentInParent<ITargetable>() : null;

        _slowId = GameFeel.HoldTime(data.WorldSlowScale, data.SlowPriority);
        _counterHit = false;
        _screen.Begin(data.SlowScreenProfile);
        _exempt = false;
        _windowTimer = data.WindowTime;
        _slowTimer = data.SlowDuration;
        _counterRequested = false;
        _dodge.AllowPerfect = false;
        _glow.SetOn(true);

        // A처럼 막은 순간부터 B만 실제 시간 (남은 회피를 정상 속도로 마치고 바로 움직일 수 있다. 월드만 느리다)
        FreePlayer();
    }

    // B만 실제 시간으로, 이동 속도 배율 적용 (막은 순간 HandleEvaded가 부른다)
    private void FreePlayer()
    {
        if (_exempt) return;

        _exempt = true;
        PlayerTime.BeginExempt();

        if (_move != null) _move.SpeedMultiplier = Data.MoveSpeedBoost;
    }

    // 강화 공격 시전. 사용권을 못 얻으면(아직 회피 앞부분) false → 다음 프레임에 다시
    private bool TryStartCounter()
    {
        if (!_counter.CastNow(_counterTarget)) return false;

        FreePlayer(); // 회피 후반에 바로 시작했어도 공격은 실제 시간으로

        _counterRequested = false;
        _counterRunning = true;
        _windowTimer = 0f; // 유효 시간은 썼다 (슬로우는 강화 공격이 끝날 때 푼다)
        _glow.SetOn(false);

        // 화면 표시: 지금 세기에서 베기가 맞는 순간까지 서서히 0으로
        _screen.BeginCounter(PlayerBPerfectDodgeScreen.EstimateTimeToHit(_counter.Data));

        // 기본 슬로우보다 우선순위를 하나 높여 월드를 더 느리게 한다
        _counterSlowId = GameFeel.HoldTime(Data.CounterWorldSlowScale, Data.SlowPriority + 1);

        if (_move != null) _move.SpeedMultiplier = 1f;

        return true;
    }

    // 강화 공격이 맞는 순간: 슬로우를 바로 풀기 시작한다 (공격 모션은 그대로 끝까지)
    private void HandleCounterHit()
    {
        if (!_counterRunning) return;

        _counterHit = true;
        ReleaseSlow(Data.ResumeTime);
    }

    // 극한 회피를 끝낸다: 슬로우·화면 표시·칼 빛 끄기, B 시간·이동 속도·재발동 되돌리기
    private void EndPerfect(float resumeTime)
    {
        ReleaseSlow(resumeTime);

        _windowTimer = 0f;
        _counterRequested = false;
        _counterRunning = false;
        _glow.SetOn(false);

        if (_dodge != null) _dodge.AllowPerfect = true;
        if (_move != null) _move.SpeedMultiplier = 1f;
    }

    // 슬로우·화면 표시를 풀고 B 시간 예외를 되돌린다 (이미 풀었으면 아무것도 안 한다)
    private void ReleaseSlow(float resumeTime)
    {
        if (_counterSlowId != 0)
        {
            GameFeel.ReleaseTime(_counterSlowId, 0f); // 기본 슬로우로 돌아갔다가 그것과 함께 풀린다
            _counterSlowId = 0;
        }

        if (_slowId != 0)
        {
            GameFeel.ReleaseTime(_slowId, resumeTime);
            _slowId = 0;
        }

        if (_exempt)
        {
            PlayerTime.EndExempt(); // 월드 배율이 1로 돌아온 뒤에 풀린다
            _exempt = false;
        }
    }

    // 지금 단계를 화면 표시에 알린다 (회피 구간 → 유효 시간 → 강화 공격 → 끝)
    private void UpdateScreen()
    {
        PlayerBPerfectDodgeScreen.Phase phase = PlayerBPerfectDodgeScreen.Phase.Window;

        if (!IsActive || _counterHit) phase = PlayerBPerfectDodgeScreen.Phase.Off;
        else if (_counterRunning) phase = PlayerBPerfectDodgeScreen.Phase.Counter;
        else if (_dodge != null && Data.WindowTime - _windowTimer < 0.1f) phase = PlayerBPerfectDodgeScreen.Phase.Dodge; // A처럼 막은 직후 0.1초만 최대

        float windowRatio = _dodge != null ? _windowTimer / Data.WindowTime : 0f;
        _screen.Tick(phase, windowRatio);
    }

    // B 몸에서 빛이 터진다. 이펙트도 월드 시간으로 재생되므로 슬로우 동안은 천천히 퍼진다
    private void SpawnFlash(PlayerBDodgeData.PerfectDodge data)
    {
        if (data.FlashEffect == null) return;

        GameObject flash = Instantiate(data.FlashEffect, transform.position + Vector3.up * data.FlashHeight, transform.rotation);
        flash.transform.localScale *= data.FlashScale;
        Destroy(flash, data.FlashLifetime); // 월드 시간 기준
    }
}
