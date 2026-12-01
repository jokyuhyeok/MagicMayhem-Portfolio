using UnityEngine;
using UnityEngine.Rendering;

// 타이밍 대시 성공 뒤의 강화 상태를 몸에 보여 주고, 강화 공격 동안 총알 피해 배율을 올린다.
//   - 강화 상태가 시작되면 몸 림 라이트가 보라색으로 확 번쩍였다가 은은하게 유지되고, 몸 주위에 보라 오라 VFX가 붙는다.
//   - 사라지기 직전(마지막 구간)에는 깜박이며 약해진다. 좌클릭으로 강화 공격을 쓰면 빠르게 사라진다.
//   - 강화 공격 모션(PerfectDodgeStarted ~ DodgeEnded) 동안 PlayerAFire.DamageMultiplier를 올린다.
// 림 라이트는 MaterialPropertyBlock으로 덮어쓰므로 머티리얼 에셋은 바뀌지 않는다. 강화 상태의 시간과 조건은 PlayerADodge가 정한다.
public class PlayerAEmpower : MonoBehaviour
{
    private static readonly int s_rimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int s_rimIntensityId = Shader.PropertyToID("_RimIntensity");
    private static readonly int s_rimPowerId = Shader.PropertyToID("_RimPower");

    private enum Phase
    {
        Idle,
        Active,
        FadeOut
    }

    [Header("References")]
    [Tooltip("비워 두면 같은 캐릭터 아래에서 찾는다")]
    [SerializeField] private PlayerADodge _dodge;
    [SerializeField] private PlayerAFire _fire;
    [SerializeField] private PlayerAState _state;
    [Tooltip("림 라이트를 바꿀 몸 렌더러들 (ToonLit의 _RimColor, _RimIntensity, _RimPower를 가진 것)")]
    [SerializeField] private Renderer[] _bodyRenderers;

    private PlayerASkill _skill;
    private bool _strikeActive;   // 강화 공격 스킬이 끝날 때까지 데미지 배율을 유지하는 중

    [Header("Aura VFX")]
    [Tooltip("강화 상태 동안 몸에 붙어 따라다니는 오라 VFX. 비워 두면 림 라이트만 쓴다")]
    [SerializeField] private GameObject _auraPrefab;
    [Tooltip("몸 중심(연출 기준 위치)에서의 어긋남")]
    [SerializeField] private Vector3 _auraOffset = Vector3.zero;

    [Header("Afterimage")]
    [Tooltip("강화 상태 동안 몸 뒤에 남기는 잔상 VFX (PlayerAAfterimage가 붙은 프리팹). 강화 공격 동안도 잠깐 더 남는다. 비워 두면 없음")]
    [SerializeField] private GameObject _afterimagePrefab;
    [Tooltip("강화 공격으로 상태가 끝난 뒤 잔상을 더 남기는 시간(초)")]
    [SerializeField, Min(0f)] private float _afterimageLinger = 0.8f;

    [Header("Rim Light")]
    [SerializeField, ColorUsage(false, true)] private Color _rimColor = new Color(1.6f, 0.2f, 3f, 1f);
    [Tooltip("강화 상태 동안 유지하는 림 세기")]
    [SerializeField, Min(0f)] private float _rimIntensity = 3.5f;
    [SerializeField, Min(0f)] private float _rimPower = 2f;
    [Tooltip("강화 상태가 시작되는 순간의 림 세기. 이 값에서 유지 세기로 가라앉는다")]
    [SerializeField, Min(0f)] private float _flashIntensity = 8f;
    [SerializeField, Min(0.01f)] private float _flashTime = 0.3f;

    [Header("Screen (B의 극한 회피 화면 표시를 차용)")]
    [Tooltip("강화 상태 동안 화면에 깔리는 후처리(채도·비네트). 강화가 시작되면 최대로 켜졌다가 남은 시간이 줄수록 서서히 사라지고, 강화 공격을 쓰면 그 순간 0이 된다. 비우면 없음")]
    [SerializeField] private VolumeProfile _screenProfile;
    [Tooltip("강화 공격을 쓴 뒤 화면 표시가 사라지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _screenStrikeFadeTime = 0.35f;

    [Header("Fade")]
    [Tooltip("사라지기 전 이 시간(초) 동안 깜박이며 약해진다")]
    [SerializeField, Min(0.05f)] private float _blinkTime = 0.6f;
    [Tooltip("깜박이는 속도 (초당 횟수)")]
    [SerializeField, Min(1f)] private float _blinkSpeed = 7f;
    [Tooltip("강화 공격을 써서 사라질 때 걸리는 시간(초)")]
    [SerializeField, Min(0f)] private float _usedFadeTime = 0.2f;

    private Phase _phase;
    private float _duration;
    private float _age;
    private float _level;          // 지금 세기 (0~1+, 유지 세기가 1)
    private float _fadeFromLevel;
    private float _fadeTimer;
    private float _fadeTime;
    private GameObject _aura;
    private GameObject _afterimage;
    private ParticleSystem[] _auraSystems;
    private float[] _auraRates;
    private Color[] _baseColor;
    private float[] _baseIntensity;
    private float[] _basePower;
    private MaterialPropertyBlock _block;
    private readonly PlayerBPerfectDodgeScreen _screen = new PlayerBPerfectDodgeScreen();
    private bool _usedEnd;         // 강화 공격을 써서 끝났나 (화면 표시가 공격이 맞는 순간으로 사라진다)

    private void Awake()
    {
        Transform root = transform.root;

        if (_dodge == null) _dodge = root.GetComponentInChildren<PlayerADodge>(true);
        if (_fire == null) _fire = root.GetComponentInChildren<PlayerAFire>(true);
        if (_state == null) _state = root.GetComponentInChildren<PlayerAState>(true);

        CacheBaseRim();
    }

    private void OnEnable()
    {
        if (_dodge == null)
        {
            Debug.LogWarning("PlayerAEmpower에 PlayerADodge가 연결되지 않았습니다.", this);
            return;
        }

        _dodge.EmpowerStarted += OnEmpowerStarted;
        _dodge.EmpowerEnded += OnEmpowerEnded;
        _dodge.PerfectDodgeStarted += OnEmpoweredAttackStarted;
        _dodge.EmpowerStrikeStarted += OnStrikeStarted;
        _dodge.DodgeEnded += OnDodgeEnded;
    }

    private void OnDisable()
    {
        if (_dodge != null)
        {
            _dodge.EmpowerStarted -= OnEmpowerStarted;
            _dodge.EmpowerEnded -= OnEmpowerEnded;
            _dodge.PerfectDodgeStarted -= OnEmpoweredAttackStarted;
            _dodge.EmpowerStrikeStarted -= OnStrikeStarted;
            _dodge.DodgeEnded -= OnDodgeEnded;
        }

        if (_fire != null)
            _fire.DamageMultiplier = 1f;

        Cleanup(immediate: true);
        _screen.Destroy();
    }

    // 몸 렌더러 머티리얼의 원래 림 값을 기억해 둔다 (강화 상태가 사라지면 이 값으로 돌아간다)
    private void CacheBaseRim()
    {
        int count = _bodyRenderers != null ? _bodyRenderers.Length : 0;

        _baseColor = new Color[count];
        _baseIntensity = new float[count];
        _basePower = new float[count];

        for (int i = 0; i < count; i++)
        {
            Material material = _bodyRenderers[i] != null ? _bodyRenderers[i].sharedMaterial : null;

            _baseColor[i] = material != null && material.HasProperty(s_rimColorId) ? material.GetColor(s_rimColorId) : Color.white;
            _baseIntensity[i] = material != null && material.HasProperty(s_rimIntensityId) ? material.GetFloat(s_rimIntensityId) : 0.5f;
            _basePower[i] = material != null && material.HasProperty(s_rimPowerId) ? material.GetFloat(s_rimPowerId) : 3f;
        }
    }

    private void OnEmpowerStarted(float duration)
    {
        _duration = duration;
        _age = 0f;
        _usedEnd = false;
        _phase = Phase.Active;
        _screen.Begin(_screenProfile);

        if (_aura == null)
            SpawnAura();

        if (_afterimage == null)
            SpawnAfterimage();
    }

    private void OnEmpowerEnded(bool used)
    {
        if (_phase != Phase.Active)
            return;

        // 시간이 다 돼 사라질 때는 이미 깜박이며 약해져 있어서 짧게 끝낸다
        _fadeFromLevel = _level;
        _fadeTime = used ? _usedFadeTime : 0.1f;
        _fadeTimer = 0f;
        _phase = Phase.FadeOut;
        _usedEnd = used;

        if (used)
            _screen.BeginCounter(_screenStrikeFadeTime);
    }

    // 강화 공격 모션이 시작될 때부터 대시(공격)가 끝날 때까지 총알 피해를 키운다
    private void OnEmpoweredAttackStarted()
    {
        if (_fire != null)
            _fire.DamageMultiplier = _dodge.ActivePerfect.EmpowerDamageMultiplier;
    }

    // 강화 공격이 스킬로 시전될 때: 스킬이 끝날 때까지 총알 피해를 키운다 (Update가 끝나는 때를 본다)
    private void OnStrikeStarted()
    {
        if (_skill == null)
            _skill = transform.root.GetComponentInChildren<PlayerASkill>(true);

        _strikeActive = true;
        OnEmpoweredAttackStarted();
    }

    private void Update()
    {
        if (!_strikeActive || (_skill != null && _skill.IsCasting))
            return;

        _strikeActive = false;

        if (_fire != null)
            _fire.DamageMultiplier = 1f;
    }

    private void OnDodgeEnded()
    {
        if (_fire != null)
            _fire.DamageMultiplier = 1f;
    }

    private void LateUpdate()
    {
        if (GamePause.IsPaused)
            return;

        TickScreen();

        if (_phase == Phase.Idle)
            return;

        float dt = Time.unscaledDeltaTime;

        if (_phase == Phase.Active)
        {
            _age += dt;

            // 남은 시간은 PlayerADodge가 세는 값을 그대로 쓴다 (깜박임이 사라지는 순간과 정확히 맞는다)
            float remaining = _dodge != null ? _dodge.EmpowerRemaining : 0f;
            float pulse = 1f + 0.12f * Mathf.Sin(_age * 4f);

            _level = pulse;

            if (remaining < _blinkTime)
            {
                float fade = Mathf.Clamp01(remaining / _blinkTime);
                float osc = 0.5f + 0.5f * Mathf.Sin(remaining * _blinkSpeed * Mathf.PI * 2f);

                _level = fade * (0.35f + 0.65f * osc);
            }

            ApplyLook(_level, FlashExtra());
        }
        else
        {
            _fadeTimer += dt;

            float t = _fadeTime <= 0f ? 1f : Mathf.Clamp01(_fadeTimer / _fadeTime);

            _level = Mathf.Lerp(_fadeFromLevel, 0f, t);
            ApplyLook(_level, 0f);

            if (t >= 1f)
                Cleanup(immediate: false);
        }
    }

    // 화면 표시: 강화가 시작되면 최대로 켜졌다가 남은 시간 비율만큼 서서히 줄고, 강화 공격을 쓰면 공격이 맞는 순간 0, 시간이 다 되면 빠르게 0
    private void TickScreen()
    {
        PlayerBPerfectDodgeScreen.Phase phase;
        float ratio = 0f;

        if (_phase == Phase.Active)
        {
            ratio = _duration > 0f && _dodge != null ? Mathf.Clamp01(_dodge.EmpowerRemaining / _duration) : 0f;
            phase = _age < 0.1f ? PlayerBPerfectDodgeScreen.Phase.Dodge : PlayerBPerfectDodgeScreen.Phase.Window;
        }
        else if (_usedEnd)
        {
            phase = PlayerBPerfectDodgeScreen.Phase.Counter;
        }
        else
        {
            phase = PlayerBPerfectDodgeScreen.Phase.Off;
        }

        _screen.Tick(phase, ratio);
    }

    // 시작 순간의 번쩍임 (유지 세기보다 얼마나 더 센지). 시간이 지나며 0으로 가라앉는다
    private float FlashExtra()
    {
        float t = Mathf.Clamp01(_age / _flashTime);

        return Mathf.Max(0f, _flashIntensity - _rimIntensity) * (1f - t) * (1f - t);
    }

    private void ApplyLook(float level, float flashExtra)
    {
        float clamped = Mathf.Clamp01(level);

        if (_bodyRenderers != null)
        {
            if (_block == null)
                _block = new MaterialPropertyBlock();

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer renderer = _bodyRenderers[i];

                if (renderer == null)
                    continue;

                renderer.GetPropertyBlock(_block);
                _block.SetColor(s_rimColorId, Color.Lerp(_baseColor[i], _rimColor, Mathf.Clamp01(clamped * 3f)));
                _block.SetFloat(s_rimIntensityId, Mathf.Lerp(_baseIntensity[i], _rimIntensity, clamped) + flashExtra * clamped);
                _block.SetFloat(s_rimPowerId, Mathf.Lerp(_basePower[i], _rimPower, clamped));
                renderer.SetPropertyBlock(_block);
            }
        }

        // 오라 파티클 양도 같은 세기를 따라간다
        if (_auraSystems != null)
        {
            for (int i = 0; i < _auraSystems.Length; i++)
            {
                if (_auraSystems[i] == null)
                    continue;

                ParticleSystem.EmissionModule emission = _auraSystems[i].emission;
                emission.rateOverTimeMultiplier = _auraRates[i] * Mathf.Clamp01(level);
            }
        }
    }

    private void SpawnAura()
    {
        if (_auraPrefab == null)
            return;

        Transform anchor = _state != null && _state.FeelAnchor != null ? _state.FeelAnchor : transform;

        _aura = Instantiate(_auraPrefab, anchor);
        _aura.transform.localPosition = _auraOffset;
        _aura.transform.localRotation = Quaternion.identity;

        _auraSystems = _aura.GetComponentsInChildren<ParticleSystem>(true);
        _auraRates = new float[_auraSystems.Length];

        for (int i = 0; i < _auraSystems.Length; i++)
            _auraRates[i] = _auraSystems[i].emission.rateOverTimeMultiplier;
    }

    // 몸 뒤에 잔상을 남기는 VFX를 캐릭터 아래에 붙인다 (캐릭터와 같이 움직인다)
    private void SpawnAfterimage()
    {
        if (_afterimagePrefab == null)
            return;

        Transform anchor = _state != null && _state.FeelAnchor != null ? _state.FeelAnchor : transform;

        _afterimage = Instantiate(_afterimagePrefab, anchor);
        _afterimage.transform.localPosition = Vector3.zero;
        _afterimage.transform.localRotation = Quaternion.identity;
    }

    // 림을 원래대로 돌리고 오라를 끈다. immediate가 false면 이미 나온 파티클은 자연스럽게 사라질 때까지 둔다
    private void Cleanup(bool immediate)
    {
        _phase = Phase.Idle;
        _level = 0f;

        if (immediate)
            _screen.Clear();

        if (_bodyRenderers != null)
        {
            foreach (Renderer renderer in _bodyRenderers)
            {
                if (renderer != null)
                    renderer.SetPropertyBlock(null);
            }
        }

        if (_aura != null)
        {
            if (immediate)
            {
                Destroy(_aura);
            }
            else
            {
                foreach (ParticleSystem system in _auraSystems)
                {
                    if (system != null)
                        system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }

                Destroy(_aura, 3f);
            }
        }

        _aura = null;
        _auraSystems = null;
        _auraRates = null;

        // 잔상은 강화 공격 동안 조금 더 남긴다 (바로 끄면 공격 이동에서 잔상이 끊긴다)
        if (_afterimage != null)
        {
            Destroy(_afterimage, immediate ? 0f : _afterimageLinger);
            _afterimage = null;
        }
    }
}
