using UnityEngine;

// 극한 회피 중(막은 순간 ~ 유효 시간·강화 공격 끝) B 몸에 보이는 강화 상태. A의 PlayerAEmpower와 같은 연출 (색만 불꽃 주황)
//   1. 시작: 몸 림 라이트가 FlashIntensity로 확 번쩍였다가 FlashTime 동안 RimIntensity로 가라앉아 은은하게 유지 (살짝 맥박)
//   2. 몸 주위 오라 VFX, 몸 뒤 잔상 VFX(PlayerAAfterimage)를 붙인다
//   3. 유효 시간이 BlinkTime보다 적게 남으면 깜박이며 약해진다
//   4. 끝: 강화 공격을 쓰면 UsedFadeTime, 그냥 끝나면 0.1초에 사라진다. 잔상은 AfterimageLinger초 더 남긴다
// 림 라이트는 MaterialPropertyBlock으로 덮어써서 머티리얼 에셋은 바뀌지 않는다 (ToonLit의 _RimColor·_RimIntensity·_RimPower)
// 시간은 실제 시간 (월드 슬로우와 상관없이 같은 속도로 보인다). 상태는 PlayerBPerfectDodge를 읽는다
public class PlayerBEmpowerLook : MonoBehaviour
{
    private const float TimeoutFadeTime = 0.1f; // 유효 시간이 다 돼 끝날 때 사라지는 시간(초)

    private static readonly int s_rimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int s_rimIntensityId = Shader.PropertyToID("_RimIntensity");
    private static readonly int s_rimPowerId = Shader.PropertyToID("_RimPower");

    private enum Phase { Idle, Active, FadeOut }

    [SerializeField] private PlayerBPerfectDodge _perfect; // 비어 있으면 같은 오브젝트에서 찾는다

    [Tooltip("림 라이트를 바꿀 몸 렌더러들 (ToonLit)")]
    [SerializeField] private Renderer[] _bodyRenderers;

    [Tooltip("오라·잔상을 붙일 기준 (몸 중심, 보통 Hips)")]
    [SerializeField] private Transform _anchor;

    [Header("Aura / Afterimage")]
    [SerializeField] private GameObject _auraPrefab;
    [SerializeField] private Vector3 _auraOffset = Vector3.zero;
    [Tooltip("강화 상태 동안 몸 뒤에 남기는 잔상 VFX (PlayerAAfterimage가 붙은 프리팹)")]
    [SerializeField] private GameObject _afterimagePrefab;
    [Tooltip("끝난 뒤 잔상을 더 남기는 시간(초)")]
    [SerializeField, Min(0f)] private float _afterimageLinger = 0.8f;

    [Header("Rim (A와 같은 값, 색만 주황)")]
    [SerializeField, ColorUsage(true, true)] private Color _rimColor = new Color(3f, 0.9f, 0.15f, 1f);
    [SerializeField, Min(0f)] private float _rimIntensity = 3.5f;
    [SerializeField, Min(0f)] private float _rimPower = 2f;
    [SerializeField, Min(0f)] private float _flashIntensity = 8f;
    [SerializeField, Min(0.01f)] private float _flashTime = 0.3f;
    [SerializeField, Min(0.05f)] private float _blinkTime = 0.6f;
    [SerializeField, Min(0f)] private float _blinkSpeed = 7f;
    [SerializeField, Min(0f)] private float _usedFadeTime = 0.2f;

    private Phase _phase;
    private float _age;
    private float _level;
    private float _fadeFromLevel;
    private float _fadeTimer;
    private float _fadeTime;
    private bool _wasActive;
    private bool _counterSeen;     // 이번 극한 회피에서 강화 공격을 썼나
    private GameObject _aura;
    private GameObject _afterimage;
    private ParticleSystem[] _auraSystems;
    private float[] _auraRates;
    private Color[] _baseColor;
    private float[] _baseIntensity;
    private float[] _basePower;
    private MaterialPropertyBlock _block;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_perfect == null) _perfect = GetComponent<PlayerBPerfectDodge>();
        if (_anchor == null) _anchor = transform;

        if (_perfect == null)
        {
            Debug.LogError("PlayerBEmpowerLook에 PlayerBPerfectDodge를 연결해주세요.", this);
            enabled = false;
            return;
        }

        CacheBaseRim();
    }

    private void OnDisable()
    {
        Cleanup(true);
        _wasActive = false;
    }

    private void LateUpdate()
    {
        bool active = _perfect.IsActive;

        if (active && !_wasActive) Begin();
        if (active && _perfect.IsCounterRunning) _counterSeen = true;
        if (!active && _wasActive) End(_counterSeen);

        _wasActive = active;

        if (_phase == Phase.Idle) return;

        float dt = Time.unscaledDeltaTime;

        if (_phase == Phase.Active)
        {
            _age += dt;
            _level = 1f + 0.12f * Mathf.Sin(_age * 4f);

            // 유효 시간이 얼마 안 남으면 깜박이며 약해진다 (강화 공격 중에는 깜박이지 않는다)
            float remaining = _perfect.WindowRemaining;

            if (!_perfect.IsCounterRunning && remaining < _blinkTime)
            {
                float fade = Mathf.Clamp01(remaining / _blinkTime);
                float osc = 0.5f + 0.5f * Mathf.Sin(remaining * _blinkSpeed * Mathf.PI * 2f);
                _level = fade * (0.35f + 0.65f * osc);
            }

            ApplyLook(_level, FlashExtra());
            return;
        }

        _fadeTimer += dt;
        float t = _fadeTime <= 0f ? 1f : Mathf.Clamp01(_fadeTimer / _fadeTime);
        _level = Mathf.Lerp(_fadeFromLevel, 0f, t);
        ApplyLook(_level, 0f);

        if (t >= 1f) Cleanup(false);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void Begin()
    {
        _age = 0f;
        _counterSeen = false;
        _phase = Phase.Active;

        if (_aura == null) SpawnAura();
        if (_afterimage == null) SpawnAfterimage();
    }

    private void End(bool used)
    {
        if (_phase != Phase.Active) return;

        _fadeFromLevel = _level;
        _fadeTime = used ? _usedFadeTime : TimeoutFadeTime;
        _fadeTimer = 0f;
        _phase = Phase.FadeOut;
    }

    // 몸 렌더러 머티리얼의 원래 림 값을 기억해 둔다 (끝나면 이 값으로 돌아간다)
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

    // 시작 순간의 번쩍임 (유지 세기보다 얼마나 더 센지). FlashTime 동안 0으로 가라앉는다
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
            if (_block == null) _block = new MaterialPropertyBlock();

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                Renderer body = _bodyRenderers[i];

                if (body == null) continue;

                body.GetPropertyBlock(_block);
                _block.SetColor(s_rimColorId, Color.Lerp(_baseColor[i], _rimColor, Mathf.Clamp01(clamped * 3f)));
                _block.SetFloat(s_rimIntensityId, Mathf.Lerp(_baseIntensity[i], _rimIntensity, clamped) + flashExtra * clamped);
                _block.SetFloat(s_rimPowerId, Mathf.Lerp(_basePower[i], _rimPower, clamped));
                body.SetPropertyBlock(_block);
            }
        }

        // 오라 파티클 양도 같은 세기를 따라간다
        if (_auraSystems == null) return;

        for (int i = 0; i < _auraSystems.Length; i++)
        {
            if (_auraSystems[i] == null) continue;

            ParticleSystem.EmissionModule emission = _auraSystems[i].emission;
            emission.rateOverTimeMultiplier = _auraRates[i] * clamped;
        }
    }

    private void SpawnAura()
    {
        if (_auraPrefab == null) return;

        _aura = Instantiate(_auraPrefab, _anchor);
        _aura.transform.localPosition = _auraOffset;
        _aura.transform.localRotation = Quaternion.identity;

        _auraSystems = _aura.GetComponentsInChildren<ParticleSystem>(true);
        _auraRates = new float[_auraSystems.Length];

        for (int i = 0; i < _auraSystems.Length; i++) _auraRates[i] = _auraSystems[i].emission.rateOverTimeMultiplier;
    }

    private void SpawnAfterimage()
    {
        if (_afterimagePrefab == null) return;

        _afterimage = Instantiate(_afterimagePrefab, _anchor);
        _afterimage.transform.localPosition = Vector3.zero;
        _afterimage.transform.localRotation = Quaternion.identity;
    }

    // 림을 원래대로 돌리고 오라를 끈다. immediate가 false면 이미 나온 파티클은 자연스럽게 사라질 때까지 둔다
    private void Cleanup(bool immediate)
    {
        _phase = Phase.Idle;
        _level = 0f;

        if (_bodyRenderers != null)
        {
            foreach (Renderer body in _bodyRenderers)
            {
                if (body != null) body.SetPropertyBlock(null);
            }
        }

        if (_aura != null)
        {
            if (immediate) Destroy(_aura);
            else
            {
                foreach (ParticleSystem system in _auraSystems)
                {
                    if (system != null) system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }

                Destroy(_aura, 3f);
            }
        }

        _aura = null;
        _auraSystems = null;
        _auraRates = null;

        if (_afterimage != null)
        {
            Destroy(_afterimage, immediate ? 0f : _afterimageLinger);
            _afterimage = null;
        }
    }
}
