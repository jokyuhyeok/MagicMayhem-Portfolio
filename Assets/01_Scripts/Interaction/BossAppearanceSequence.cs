using System;
using System.Collections;
using System.Collections.Generic;
using Enemy;
using KanagawaOpenWorldCity;
using Unity.Cinemachine;
using UnityEngine;

// 결계 실드가 깨진 뒤의 보스 등장 연출. BossBarrierShield가 광원이 터지는 순간 Play()를 부른다.
// 1) 광원에서 어둠(구)이 퍼져 플레이어까지 덮고 화면 전체가 어두워진다. 이때부터 플레이어 조작을 막는다
// 2) 완전히 어두워지면 플레이어를 보스를 마주 보는 자리로 옮기고, 화면을 연출용 카메라(보스 쪽만 보이는 가까운 구도)로 바꾼다.
//    배경(불투명 물체·하늘)은 SkillDim 풀스크린 패스(전역 _SkillDimWeight)로 눌러 두고, 어둠 구를 걷어 이펙트만 밝게 보이게 한다.
//    어두운 동안 맵의 시간대를 저녁으로 바꿔 두어, 어둠이 걷히면 저녁 하늘·조명이 드러난다
// 3) 바닥 마법진 3겹이 순서대로 나타나고 각각 터진다. 두 번째가 터지면 광원이 다시 나타난다
// 4) 세 번째가 터지면 바닥에 연기가 퍼지고, 광원에서 가로 빛줄기가 번쩍인 뒤 Lusif가 플레이어를 바라보는 방향으로 서서히 나타난다
//    (눈 EyePoint가 광원 위치에 오도록 옮긴다). 이때부터 연출 카메라가 플레이어 카메라 자리로 물러나 둘을 한 화면에 담고, 바닥 마법진이 사라진다
// 5) 물러나기가 끝나면 플레이어 카메라로 넘기고 조작을 돌려준 뒤 배경 어둡기를 걷는다 (같은 자리·각도에서 넘기므로 화면이 튀지 않는다)
// 6) 연출이 끝나면 등장 동안 꺼 두었던 Lusif의 전투 컴포넌트(이동·AI·체력·공격·충돌체 등)를 켜 전투를 시작한다
public class BossAppearanceSequence : MonoBehaviour
{
    private static readonly int s_dimWeight = Shader.PropertyToID("_SkillDimWeight");
    private static readonly int s_alpha = Shader.PropertyToID("_Alpha");
    private static readonly int s_groundY = Shader.PropertyToID("_GroundY");

    [Header("Darkness")]
    // 광원에서 퍼지는 어둠 구(지름 1인 구 메시). 꺼 둔 채로 두고 이 연출이 켠다
    [SerializeField] private MeshRenderer _darkness;
    // 퍼지는 시간(초)과 끝 반지름(m). 카메라가 구 안에 들어오면 화면 전체가 어둠이 된다
    [SerializeField, Min(0.05f)] private float _darknessSpread = 1.1f;
    [SerializeField, Min(1f)] private float _darknessRadius = 70f;
    // 완전히 어두운 채로 머무는 시간, 어둠 구가 걷히는 시간(초). 걷혀도 배경은 눌린 채로 이펙트만 보인다
    [SerializeField, Min(0f)] private float _darknessHold = 0.4f;
    [SerializeField, Min(0.05f)] private float _darknessFadeOut = 2.5f;

    [Header("Staging")]
    [SerializeField] private PartyManager _party;
    // 보스(광원 바로 아래 바닥)에서 플레이어까지의 거리(m)와 방향(월드 기준 각도, 0 = +Z 북쪽, 시계 방향)
    [SerializeField, Min(1f)] private float _playerDistance = 18f;
    [SerializeField] private float _playerBearing = 225f;
    // 플레이어 카메라의 위아래 각도(도, 아래를 볼 때 +)
    [SerializeField] private float _playerPitch = 4f;
    // 플레이어 카메라를 보스 정면에서 옆으로 돌리는 각도(도). 0이면 카메라·플레이어·보스가 일직선이라 보스가 플레이어 몸에 가린다
    [SerializeField] private float _playerViewYawOffset = 12f;

    [Header("Cinematic Camera")]
    // 연출 동안 화면을 잡는 카메라 (Position/Rotation Control 없음, 이 연출이 직접 옮긴다)
    [SerializeField] private CinemachineCamera _cinematicCamera;
    [SerializeField] private int _cinematicPriority = 100;
    // 가까운 구도: 보스에서 플레이어 쪽으로 떨어진 거리, 높이, 바라보는 높이(m), 화각
    [SerializeField, Min(1f)] private float _closeUpDistance = 12f;
    [SerializeField] private float _closeUpHeight = 4.5f;
    [SerializeField] private float _closeUpLookHeight = 2f;
    [SerializeField, Range(10f, 90f)] private float _closeUpFov = 50f;
    // 보스가 나타나기 시작한 뒤 플레이어 카메라 자리까지 물러나는 시간(초)
    [SerializeField, Min(0.1f)] private float _pullBackDuration = 2.6f;

    [Header("Rune Circles")]
    // 순서대로 재생할 마법진 묶음(안쪽 → 바깥쪽). 묶음 아래 파티클을 함께 재생한다
    [SerializeField] private Transform[] _runeRings;
    // 어둠 구가 걷히기 시작한 뒤 첫 마법진까지, 마법진 사이 간격(초)
    [SerializeField, Min(0f)] private float _firstRingDelay = 0.6f;
    [SerializeField, Min(0.1f)] private float _ringInterval = 1.2f;
    // 마법진이 나타난 뒤 터지기까지(초). 마법진 프리팹의 터짐 시간과 맞춘다
    [SerializeField, Min(0f)] private float _ringBurstTime = 1f;
    // 터진 뒤 바닥에 남는 마법진(이름에 MultiRune, Holy_Ground가 들어간 입자)을 이 수명 위치에서 붙잡아 두었다가,
    // 카메라가 물러나기 시작하면 놓아 남은 사라지는 연출을 재생한다 (0~1, 가장 또렷한 구간)
    [SerializeField, Range(0.2f, 0.7f)] private float _ringHoldAge = 0.4f;
    // 마법진이 터지는 순간(_ringBurstTime)마다 내는 카메라 줌 펄스(확대 + 슬로우 + 모션 블러). 비워 두면 내지 않는다
    [SerializeField] private GameFeelProfile _ringBurstPulse;

    [Header("Time of Day")]
    // 맵의 시간대. 비워 두면 씬에서 찾는다
    [SerializeField] private KOWCDayNightCycle _dayNight;
    // 어두운 동안 바꿀 시각(시, 0~24)과, 그 뒤 시계를 멈춰 저녁에 머물게 할지
    [SerializeField, Range(0f, 24f)] private float _eveningHour = 18.3f;
    [SerializeField] private bool _holdEvening = true;

    [Header("Core")]
    [SerializeField] private BossBarrierCore _core;
    // 광원이 다시 나타날 높이(실드 바닥 기준, m). 실드가 있을 때는 큐브 중심에 있다가, 다시 나타날 때는 Lusif 눈 높이로 올라와
    // 눈을 광원 자리에 맞춰도 Lusif가 땅에 묻히지 않게 한다. 0 이하면 옮기지 않는다
    [SerializeField] private float _coreReappearHeight = 3.12f;
    // 다시 나타날 때의 광원 크기 배율. Lusif 눈(지름 약 0.4m) 크기에 맞춘다
    [SerializeField, Min(0.01f)] private float _coreReappearScale = 0.3f;
    // 두 번째 마법진이 터진 뒤 광원이 나타나기 시작할 때까지, 나타나는 시간(초)
    [SerializeField, Min(0f)] private float _coreReappearDelay = 0.3f;
    [SerializeField, Min(0.05f)] private float _coreFadeIn = 0.8f;

    [Header("Smoke · Flare")]
    [SerializeField] private ParticleSystem _groundSmoke;
    // 세 번째 마법진이 터진 뒤 연기가 시작될 때까지, 연기를 뿜는 시간(초)
    [SerializeField, Min(0f)] private float _smokeDelay = 0.2f;
    [SerializeField, Min(0.1f)] private float _smokeDuration = 4f;
    // 세 번째 마법진이 터진 뒤 가로 빛줄기가 번쩍일 때까지(초)
    [SerializeField, Min(0f)] private float _flareDelay = 1.2f;
    // 눈(광원)이 가로로 빛나는 동안의 카메라 연출: 카메라가 눈으로 빨려들듯 당겨지며 툭툭 끌려가고(방향성 흔들림),
    // 당겨지는 방향으로 잔상이 길게 남는다(모션 블러). 비워 두면 내지 않는다
    [SerializeField] private GameFeelProfile _eyeFlareFeel;

    [Header("Lusif")]
    // 나타날 보스. 씬에서는 꺼 둔 채로 두고, 이 연출이 켠다
    [SerializeField] private LusifPhaseAppearance _lusif;
    // 보스의 눈. 이 위치가 광원 위치에 오도록 보스를 옮긴다
    [SerializeField] private Transform _lusifEye;
    // 가로 빛줄기 뒤 보스가 나타나기 시작할 때까지, 나타나는 시간, 그동안 광원이 꺼지는 시간(초)
    [SerializeField, Min(0f)] private float _lusifDelay = 0.3f;
    [SerializeField, Min(0.05f)] private float _lusifFadeIn = 1.5f;
    [SerializeField, Min(0.05f)] private float _coreFadeOut = 1f;

    [Header("Battle")]
    // 연출이 끝나면 Lusif의 꺼 둔 전투 컴포넌트를 켜 전투를 시작할지
    [SerializeField] private bool _startBattle = true;
    // 전투를 시작해도 켜지 않을 컴포넌트 이름. WaveMonster는 웨이브 풀에서 꺼낸 적용이라, 씬에 직접 둔 보스에서 켜면 죽은 뒤 돌아갈 풀이 없다
    [SerializeField] private string[] _keepDisabled = { "WaveMonster" };

    [Header("Dim")]
    // 배경을 누르는 세기(0~1)와, 보스가 나타나며 걷히는 시간(초)
    [SerializeField, Range(0f, 1f)] private float _dimWeight = 1f;
    [SerializeField, Min(0.05f)] private float _dimFadeOut = 2f;

    private readonly List<ParticleSystem> _buffer = new();
    private readonly List<ParticleSystem> _heldRunes = new();
    private ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[16];
    private bool _holdRunes;
    private MaterialPropertyBlock _darknessBlock;
    private CinemachineCamera _playerCamera;
    private CinemachineVirtualCameraBase.StandbyUpdateMode _playerCameraStandby;
    private PrioritySettings _cinematicRestPriority;
    private Vector3 _playerPosition;
    private bool _playing;

    // 되감기(ResetAppearance)용 처음 상태: 보스에서 처음에 꺼져 있던 전투 컴포넌트·충돌체, 광원 자리·크기, 마법진 켜짐, 바꾸기 전 시간대
    private readonly List<Behaviour> _bossBehaviours = new();
    private readonly List<Collider> _bossColliders = new();
    private Vector3 _coreLocalPosition;
    private Vector3 _coreLocalScale;
    private bool[] _ringActive;
    private bool _daySaved;
    private float _savedHour;
    private bool _savedAutoAdvance;

    public bool IsPlaying => _playing;

    // 등장 연출이 바꾸는 저녁 시각. 웨이브 진행 시간대(WaveTimeOfDay)가 마지막 시각으로 쓴다
    public float EveningHour => _eveningHour;

    // 연출이 끝나 보스 전투를 시작한 순간
    public event Action BattleStarted;

    // 광원에서 어둠이 퍼지기 시작한 순간
    public event Action DarknessStarted;

    // 바닥 마법진이 터지는 순간 (안쪽부터 0, 1, 2)
    public event Action<int> RuneRingBurst;

    private void Awake()
    {
        if (_party == null)
            _party = FindFirstObjectByType<PartyManager>();

        if (_dayNight == null)
            _dayNight = FindFirstObjectByType<KOWCDayNightCycle>();

        if (_darkness != null)
            _darkness.gameObject.SetActive(false);

        CaptureInitialState();
    }

    private void CaptureInitialState()
    {
        if (_core != null)
        {
            _coreLocalPosition = _core.transform.localPosition;
            _coreLocalScale = _core.transform.localScale;
        }

        if (_runeRings != null)
        {
            _ringActive = new bool[_runeRings.Length];

            for (int i = 0; i < _runeRings.Length; i++)
                _ringActive[i] = _runeRings[i] != null && _runeRings[i].gameObject.activeSelf;
        }

        if (_lusif == null)
            return;

        foreach (Behaviour behaviour in _lusif.GetComponents<Behaviour>())
        {
            if (!behaviour.enabled)
                _bossBehaviours.Add(behaviour);
        }

        foreach (Collider collider in _lusif.GetComponents<Collider>())
        {
            if (!collider.enabled)
                _bossColliders.Add(collider);
        }
    }

    // 보스전이 중단됐을 때(체크포인트 부활 등) 등장 전 상태로 되돌린다. 결계를 다시 깨면 연출을 처음부터 다시 재생한다 (BossWaveRegistration이 부른다)
    public void ResetAppearance()
    {
        StopAllCoroutines();

        if (_playing)
        {
            ReleaseCamera();

            if (_party != null)
                _party.SetControlEnabled(true);

            _playing = false;
        }

        Shader.SetGlobalFloat(s_dimWeight, 0f);

        if (_darkness != null)
            _darkness.gameObject.SetActive(false);

        _holdRunes = false;
        _heldRunes.Clear();

        for (int i = 0; _runeRings != null && i < _runeRings.Length; i++)
        {
            if (_runeRings[i] == null)
                continue;

            _runeRings[i].GetComponentsInChildren(true, _buffer);

            foreach (ParticleSystem ps in _buffer)
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            _runeRings[i].gameObject.SetActive(_ringActive[i]);
        }

        if (_groundSmoke != null)
            _groundSmoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        if (_core != null)
        {
            _core.transform.localPosition = _coreLocalPosition;
            _core.transform.localScale = _coreLocalScale;
        }

        if (_daySaved && _dayNight != null)
        {
            _dayNight.timeOfDay = _savedHour;
            _dayNight.autoAdvance = _savedAutoAdvance;
            _dayNight.Apply();
            _daySaved = false;
        }

        ResetBoss();
    }

    // 전투 컴포넌트를 처음처럼 끄고, HP·페이즈·속성·상태를 처음 값으로 되돌린 뒤 숨긴다
    private void ResetBoss()
    {
        if (_lusif == null)
            return;

        foreach (Behaviour behaviour in _bossBehaviours)
        {
            if (behaviour != null)
                behaviour.enabled = false;
        }

        foreach (Collider collider in _bossColliders)
        {
            if (collider != null)
                collider.enabled = false;
        }

        // EnemyRestorer가 초기화 순서를 맡는다 (잠깐 켜서 적용한다). 씬의 보스에는 붙어 있지 않아 처음 쓸 때 붙인다
        GameObject boss = _lusif.gameObject;

        if (!boss.TryGetComponent(out EnemyRestorer restorer))
            restorer = boss.AddComponent<EnemyRestorer>();

        restorer.ResetToInitial();
        boss.SetActive(false);
    }

    private void OnDisable()
    {
        if (!_playing)
            return;

        Shader.SetGlobalFloat(s_dimWeight, 0f);
        ReleaseCamera();

        if (_party != null)
            _party.SetControlEnabled(true);
    }

    // 광원이 터지는 순간 부른다. 화면이 완전히 어두워진 순간 onBlack을 부른다
    public void Play(Action onBlack = null)
    {
        if (_playing)
            return;

        _playing = true;
        StartCoroutine(Routine(onBlack));
    }

    // 눈(광원)으로 빨려드는 느낌: 카메라가 눈 쪽으로 당겨지며 툭툭 끌려가고, 밀려드는 방향으로 모션 블러가 남는다
    private void PlayEyeFlareFeel(Vector3 eye)
    {
        if (_eyeFlareFeel != null)
            GameFeel.PlaySuction(_eyeFlareFeel, eye, _cinematicCamera);
    }

    // 마법진이 터지는 시각마다 알리고 줌 펄스를 낸다
    private IEnumerator BurstPulses(int count, Func<int, float> burstTime)
    {
        for (int i = 0; i < count; i++)
        {
            yield return WaitUntilTime(burstTime(i));
            RuneRingBurst?.Invoke(i);

            // 줌 초점은 마법진의 중앙(바닥)
            if (_ringBurstPulse != null)
                GameFeel.Play(_ringBurstPulse);
        }
    }

    private IEnumerator Routine(Action onBlack)
    {
        if (_party != null)
            _party.SetControlEnabled(false);

        Vector3 corePosition = _core != null ? _core.transform.position : transform.position;
        Vector3 bossGround = transform.position;
        Vector3 toPlayer = Quaternion.Euler(0f, _playerBearing, 0f) * Vector3.forward;
        _playerPosition = bossGround + toPlayer * _playerDistance;

        // 1) 광원에서 어둠이 퍼진다 (처음엔 천천히, 갈수록 빠르게)
        DarknessStarted?.Invoke();
        yield return SpreadDarkness(corePosition, bossGround.y);

        // 2) 완전히 어두운 동안 자리를 잡는다
        onBlack?.Invoke();
        Shader.SetGlobalFloat(s_dimWeight, _dimWeight);
        SetEvening();
        PlacePlayer(toPlayer);
        TakeCamera(bossGround, toPlayer);

        yield return new WaitForSeconds(_darknessHold);
        yield return FadeDarkness();
        float start = Time.time;

        // 3) 마법진: 나타남 시각에 묶음을 재생한다 (터짐은 묶음 안에 정해져 있다). 터지는 순간마다 알리고 줌 펄스를 낸다
        int count = _runeRings != null ? _runeRings.Length : 0;
        float BurstTime(int index) => start + _firstRingDelay + _ringInterval * index + _ringBurstTime;

        StartCoroutine(BurstPulses(count, BurstTime));

        for (int i = 0; i < count; i++)
        {
            yield return WaitUntilTime(start + _firstRingDelay + _ringInterval * i);
            PlayGroup(_runeRings[i]);
        }

        if (_core != null && count >= 2)
        {
            yield return WaitUntilTime(BurstTime(1) + _coreReappearDelay);

            if (_coreReappearHeight > 0f)
                _core.transform.position = bossGround + Vector3.up * _coreReappearHeight;

            _core.transform.localScale = Vector3.one * _coreReappearScale;

            _core.Reappear(_coreFadeIn);
        }

        // 4) 세 번째 마법진이 터진 뒤: 연기 → 가로 빛줄기 → 보스
        float lastBurst = BurstTime(Mathf.Max(0, count - 1));
        yield return WaitUntilTime(lastBurst + _smokeDelay);

        if (_groundSmoke != null)
        {
            _groundSmoke.Play(true);
            StartCoroutine(StopSmokeAfter(_smokeDuration));
        }

        yield return WaitUntilTime(lastBurst + _flareDelay);

        if (_core != null)
        {
            _core.FlashHorizontal();
            PlayEyeFlareFeel(_core.transform.position);
        }

        yield return new WaitForSeconds(_lusifDelay);
        ShowLusif(_core != null ? _core.transform.position : corePosition);

        if (_core != null)
            _core.FadeOut(_coreFadeOut);

        // 5) 카메라가 플레이어 카메라 자리로 물러난다. 바닥 마법진은 물러나는 동안 사라진다
        _holdRunes = false;
        yield return PullBack();

        // 6) 플레이어 카메라로 넘기고 조작을 돌려준 뒤 배경 어둡기를 걷는다
        ReleaseCamera();

        if (_party != null)
            _party.SetControlEnabled(true);

        yield return LiftDim();
        _playing = false;

        if (_startBattle)
            StartBattle();
    }

    // 바닥(groundY) 아래로 들어간 부분은 셰이더가 잘라 낸다
    private IEnumerator SpreadDarkness(Vector3 center, float groundY)
    {
        if (_darkness == null)
            yield break;

        _darknessBlock ??= new MaterialPropertyBlock();
        Transform sphere = _darkness.transform;
        sphere.position = center;
        sphere.localScale = Vector3.zero;
        _darkness.GetPropertyBlock(_darknessBlock);
        _darknessBlock.SetFloat(s_groundY, groundY);
        _darkness.SetPropertyBlock(_darknessBlock);
        SetDarknessAlpha(1f);
        _darkness.gameObject.SetActive(true);

        for (float t = 0f; t < _darknessSpread; t += Time.deltaTime)
        {
            float k = t / _darknessSpread;
            sphere.localScale = Vector3.one * (2f * _darknessRadius * k * k);
            yield return null;
        }

        sphere.localScale = Vector3.one * (2f * _darknessRadius);
    }

    private IEnumerator FadeDarkness()
    {
        if (_darkness == null)
            yield break;

        for (float t = 0f; t < _darknessFadeOut; t += Time.deltaTime)
        {
            SetDarknessAlpha(1f - Mathf.SmoothStep(0f, 1f, t / _darknessFadeOut));
            yield return null;
        }

        _darkness.gameObject.SetActive(false);
    }

    private void SetDarknessAlpha(float alpha)
    {
        _darkness.GetPropertyBlock(_darknessBlock);
        _darknessBlock.SetFloat(s_alpha, alpha);
        _darkness.SetPropertyBlock(_darknessBlock);
    }

    private void SetEvening()
    {
        if (_dayNight == null)
            return;

        if (!_daySaved)
        {
            _savedHour = _dayNight.timeOfDay;
            _savedAutoAdvance = _dayNight.autoAdvance;
            _daySaved = true;
        }

        if (_holdEvening)
            _dayNight.autoAdvance = false;

        _dayNight.timeOfDay = _eveningHour;
        _dayNight.Apply();
    }

    // 조작 중인 캐릭터를 보스를 마주 보는 자리로 옮기고, 카메라도 보스 쪽을 보게 한다
    private void PlacePlayer(Vector3 toPlayer)
    {
        IPartyMember member = _party != null ? _party.Current : null;

        if (member == null)
            return;

        Vector3 position = _playerPosition;

        if (Physics.Raycast(position + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;

        float yaw = Quaternion.LookRotation(-toPlayer, Vector3.up).eulerAngles.y;
        member.PlaceAt(position, yaw);
        member.SetView(yaw + _playerViewYawOffset, _playerPitch);
        _playerPosition = position;
        _playerCamera = FindPlayerCamera(member);
    }

    // 조작 중인 캐릭터를 따라가는 카메라. 캐릭터와 카메라 받침(PlayerCameraRoot)이 같은 패키지 아래 형제로 있으므로,
    // Follow 대상이 캐릭터의 부모(패키지) 아래에 있는 카메라를 찾는다
    private static CinemachineCamera FindPlayerCamera(IPartyMember member)
    {
        Transform package = member.Transform.parent != null ? member.Transform.parent : member.Transform;

        foreach (CinemachineCamera camera in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            if (camera.Follow != null && camera.Follow.IsChildOf(package))
                return camera;
        }

        return null;
    }

    private void TakeCamera(Vector3 bossGround, Vector3 toPlayer)
    {
        if (_cinematicCamera == null)
            return;

        // 화면에 나오지 않는 동안에도 플레이어 카메라가 자리를 계속 계산하게 해, 물러나기의 끝 자리로 쓴다
        if (_playerCamera != null)
        {
            _playerCameraStandby = _playerCamera.StandbyUpdate;
            _playerCamera.StandbyUpdate = CinemachineVirtualCameraBase.StandbyUpdateMode.Always;
        }

        Vector3 look = bossGround + Vector3.up * _closeUpLookHeight;
        Vector3 position = bossGround + toPlayer * _closeUpDistance + Vector3.up * _closeUpHeight;
        _cinematicCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position, Vector3.up));
        LensSettings lens = _cinematicCamera.Lens;
        lens.FieldOfView = _closeUpFov;
        _cinematicCamera.Lens = lens;

        _cinematicRestPriority = _cinematicCamera.Priority;
        PrioritySettings priority = _cinematicCamera.Priority;
        priority.Value = _cinematicPriority;
        _cinematicCamera.Priority = priority;
        _cinematicCamera.gameObject.SetActive(true);
    }

    // 가까운 구도에서 플레이어 카메라 자리·각도·화각까지 부드럽게 옮긴다 (끝 자리는 매 프레임 플레이어 카메라에서 읽는다)
    private IEnumerator PullBack()
    {
        if (_cinematicCamera == null || _playerCamera == null)
            yield break;

        Transform cinematic = _cinematicCamera.transform;
        Vector3 fromPosition = cinematic.position;
        Quaternion fromRotation = cinematic.rotation;
        float fromFov = _cinematicCamera.Lens.FieldOfView;

        for (float t = 0f; t < _pullBackDuration; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / _pullBackDuration);
            CameraState target = _playerCamera.State;
            cinematic.SetPositionAndRotation(
                Vector3.Lerp(fromPosition, target.GetFinalPosition(), k),
                Quaternion.Slerp(fromRotation, target.GetFinalOrientation(), k));
            LensSettings lens = _cinematicCamera.Lens;
            lens.FieldOfView = Mathf.Lerp(fromFov, target.Lens.FieldOfView, k);
            _cinematicCamera.Lens = lens;
            yield return null;
        }

        CameraState final = _playerCamera.State;
        cinematic.SetPositionAndRotation(final.GetFinalPosition(), final.GetFinalOrientation());
    }

    private void ReleaseCamera()
    {
        if (_cinematicCamera != null)
            _cinematicCamera.Priority = _cinematicRestPriority;

        if (_playerCamera != null)
            _playerCamera.StandbyUpdate = _playerCameraStandby;
    }

    private IEnumerator LiftDim()
    {
        for (float t = 0f; t < _dimFadeOut; t += Time.deltaTime)
        {
            Shader.SetGlobalFloat(s_dimWeight, Mathf.Lerp(_dimWeight, 0f, Mathf.SmoothStep(0f, 1f, t / _dimFadeOut)));
            yield return null;
        }

        Shader.SetGlobalFloat(s_dimWeight, 0f);
    }

    // 등장 동안 꺼 두었던 Lusif의 전투 컴포넌트를 켠다. 이동(NavMeshAgent)은 지금 자리의 NavMesh에 붙인 뒤 켠다
    private void StartBattle()
    {
        if (_lusif == null)
            return;

        GameObject boss = _lusif.gameObject;
        var agent = boss.GetComponent<UnityEngine.AI.NavMeshAgent>();

        if (agent != null && !agent.enabled)
        {
            agent.enabled = true;

            if (UnityEngine.AI.NavMesh.SamplePosition(boss.transform.position, out UnityEngine.AI.NavMeshHit hit, 3f, UnityEngine.AI.NavMesh.AllAreas))
                agent.Warp(hit.position);
        }

        foreach (Collider collider in boss.GetComponents<Collider>())
            collider.enabled = true;

        foreach (Behaviour behaviour in boss.GetComponents<Behaviour>())
        {
            if (behaviour.enabled || Array.IndexOf(_keepDisabled, behaviour.GetType().Name) >= 0)
                continue;

            behaviour.enabled = true;
        }

        BattleStarted?.Invoke();
    }

    private static IEnumerator WaitUntilTime(float time)
    {
        while (Time.time < time)
            yield return null;
    }

    private void PlayGroup(Transform group)
    {
        if (group == null)
            return;

        group.gameObject.SetActive(true);
        group.GetComponentsInChildren(true, _buffer);

        foreach (ParticleSystem ps in _buffer)
        {
            ps.Play(false);

            if (ps.name.Contains("MultiRune") || ps.name.Contains("Holy_Ground"))
                _heldRunes.Add(ps);
        }

        _holdRunes = true;
    }

    private void LateUpdate()
    {
        if (!_holdRunes)
            return;

        foreach (ParticleSystem ps in _heldRunes)
            HoldAge(ps, _ringHoldAge);
    }

    // 수명 위치가 age를 넘은 입자를 age로 되돌려 그 모습에 머물게 한다
    private void HoldAge(ParticleSystem ps, float age)
    {
        int count = ps.particleCount;

        if (count == 0)
            return;

        if (_particles.Length < count)
            _particles = new ParticleSystem.Particle[count];

        count = ps.GetParticles(_particles, count);
        bool changed = false;

        for (int i = 0; i < count; i++)
        {
            float lifetime = _particles[i].startLifetime;

            if (1f - _particles[i].remainingLifetime / lifetime > age)
            {
                _particles[i].remainingLifetime = lifetime * (1f - age);
                changed = true;
            }
        }

        if (changed)
            ps.SetParticles(_particles, count);
    }

    private IEnumerator StopSmokeAfter(float duration)
    {
        yield return new WaitForSeconds(duration);
        _groundSmoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    // 보스를 켜고, 플레이어를 바라보게 돌린 뒤 눈이 광원 위치에 오도록 옮겨 투명에서 서서히 나타나게 한다
    private void ShowLusif(Vector3 corePosition)
    {
        if (_lusif == null)
            return;

        GameObject boss = _lusif.gameObject;
        Transform root = boss.transform;
        Vector3 toPlayer = _playerPosition - corePosition;
        toPlayer.y = 0f;

        if (toPlayer.sqrMagnitude > 0.0001f)
            root.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);

        boss.SetActive(true);

        // 공격 이펙트 일부(접근 참격 등)는 켜지는 순간 저절로 재생되므로 모두 멈춘다.
        // 평소에는 LusifAttackVfx가 멈추지만, 등장 동안에는 전투 컴포넌트를 꺼 두었다
        boss.GetComponentsInChildren(true, _buffer);

        foreach (ParticleSystem ps in _buffer)
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // 첫 포즈를 잡은 뒤 눈 위치를 재서 맞춘다
        var animator = boss.GetComponent<Animator>();

        if (animator != null)
            animator.Update(0f);

        if (_lusifEye != null)
            root.position += corePosition - _lusifEye.position;

        _lusif.FadeTo(0f, 0f);
        _lusif.FadeTo(1f, _lusifFadeIn);
    }
}
