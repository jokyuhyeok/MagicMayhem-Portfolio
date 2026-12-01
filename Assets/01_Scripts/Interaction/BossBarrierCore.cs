using System;
using System.Collections;
using UnityEngine;

// 결계 실드 큐브 안의 광원. 평소에는 둥근 빛으로 떠 있고(뒤의 어두운 후광이 밝은 배경에서도 빛을 돋보이게 한다), Detonate()를 부르면
// 빛의 모양이 점점 일그러지며(셰이더 Distort) 떨리고(위치 흔들림), 테두리가 점점 보라 그라데이션으로 물들다가(셰이더 Rim, Lusif 2페이즈 눈처럼
// 하얀 중심 → 연보라 → 짙은 보라 테두리) 크게 번쩍이며 터진다(셰이더 Burst + 불꽃 파편).
// 터지는 순간 Exploded를 알린다. 터진 뒤에는 Reappear()로 둥근 빛을 다시 서서히 띄우고, FlashHorizontal()로 가로 빛줄기를 번쩍이며,
// FadeOut()으로 다시 서서히 끈다 (보스 등장 연출 BossAppearanceSequence가 부른다)
public class BossBarrierCore : MonoBehaviour
{
    private static readonly int s_distort = Shader.PropertyToID("_Distort");
    private static readonly int s_noiseSpeed = Shader.PropertyToID("_NoiseSpeed");
    private static readonly int s_burst = Shader.PropertyToID("_Burst");
    private static readonly int s_rim = Shader.PropertyToID("_Rim");

    [Header("References")]
    // 빛 덩어리를 그리는 파티클(입자 하나). 셰이더 값을 이 렌더러에 넣는다
    [SerializeField] private ParticleSystemRenderer _glow;
    // 빛 뒤의 어두운 후광(입자 하나, 알파 블렌딩). 터질 때 빛과 함께 사라진다
    [SerializeField] private ParticleSystem _darkHalo;
    // 빛 주위를 떠다니는 작은 입자. 터질 때 멈춘다
    [SerializeField] private ParticleSystem _floating;
    // 터질 때 사방으로 튀는 파편
    [SerializeField] private ParticleSystem _burstSparks;
    // 흔들 대상. 비워 두면 빛 파티클의 Transform
    [SerializeField] private Transform _shakeTarget;
    // 빛을 가로지르는 빛줄기. FlashHorizontal()로 한 번 재생한다
    [SerializeField] private ParticleSystem _horizontalFlare;

    [Header("Unstable")]
    // 일그러지고 떨리는 시간(초). 갈수록 심해진다
    [SerializeField, Min(0.1f)] private float _unstableDuration = 1.8f;
    // 끝에서의 일그러짐 정도(셰이더 Distort, 0~1)
    [SerializeField, Range(0f, 1.5f)] private float _maxDistort = 1f;
    // 평소·끝에서의 일그러짐 흐름 속도(셰이더 NoiseSpeed)
    [SerializeField, Min(0f)] private float _baseNoiseSpeed = 1.5f;
    [SerializeField, Min(0f)] private float _maxNoiseSpeed = 7f;
    // 끝에서의 흔들림 폭(m)과 빠르기(초당 흔들림 수)
    [SerializeField, Min(0f)] private float _maxShake = 0.2f;
    [SerializeField, Min(1f)] private float _shakeFrequency = 30f;
    // 끝에서의 테두리 보라 그라데이션 정도(셰이더 Rim, 0~1). 일그러짐과 같은 박자로 진해진다
    [SerializeField, Range(0f, 1f)] private float _maxRim = 1f;
    // 끝에서의 카메라 흔들림 세기(도). 일그러짐과 같은 박자로 처음엔 약하다가 점점 커진다. 0이면 흔들지 않는다
    [SerializeField, Min(0f)] private float _maxCameraShake = 1.2f;

    [Header("Burst")]
    // 번쩍이며 커지는 시간(초)
    [SerializeField, Min(0.01f)] private float _burstDuration = 0.2f;
    // 가장 크게 번쩍일 때의 셰이더 Burst 값(0~1). 1이면 빛이 빌보드 사각형 끝에 닿아 모서리가 잘려 보인다
    [SerializeField, Range(0f, 1f)] private float _burstPeak = 0.75f;
    // 번쩍이는 동안 줄어드는 일그러짐 정도. 둥글게 퍼지며 터지게 한다
    [SerializeField, Range(0f, 1.5f)] private float _burstDistort = 0.25f;
    // 번쩍이는 동안 줄어드는 테두리 그라데이션 정도. 하얗게 번쩍이며 터지게 한다
    [SerializeField, Range(0f, 1f)] private float _burstRim = 0.2f;
    // 커진 뒤 빛이 꺼지는 시간(초)
    [SerializeField, Min(0.01f)] private float _fadeDuration = 0.35f;

    private MaterialPropertyBlock _block;
    private ParticleSystem.Particle[] _one = new ParticleSystem.Particle[4];
    private Vector3 _shakeOrigin;
    private Coroutine _routine;
    private Coroutine _fadeRoutine;

    public bool IsDetonating => _routine != null;

    // 일그러지기 시작하는 순간 (Detonate)
    public event Action Destabilized;

    // 가로 빛줄기가 번쩍이는 순간 (FlashHorizontal)
    public event Action Flared;

    // 터지는 순간
    public event Action Exploded;

    private void Awake()
    {
        if (_shakeTarget == null && _glow != null)
            _shakeTarget = _glow.transform;

        if (_shakeTarget != null)
            _shakeOrigin = _shakeTarget.localPosition;

        _block = new MaterialPropertyBlock();
        Apply(0f, _baseNoiseSpeed, 0f, 0f);
    }

    // 일그러짐·떨림 → 폭발. 이미 진행 중이면 무시한다
    public void Detonate()
    {
        if (_routine != null)
            return;

        _routine = StartCoroutine(DetonateRoutine());
        Destabilized?.Invoke();
    }

    private IEnumerator DetonateRoutine()
    {
        // 1) 일그러지며 떨린다. 처음엔 약하고 끝으로 갈수록 급격히 심해진다
        float seed = UnityEngine.Random.value * 100f;

        for (float t = 0f; t < _unstableDuration; t += Time.deltaTime)
        {
            float k = t / _unstableDuration;
            float ease = k * k;
            Apply(_maxDistort * ease, Mathf.Lerp(_baseNoiseSpeed, _maxNoiseSpeed, ease), 0f, _maxRim * Mathf.SmoothStep(0f, 1f, k));
            Shake(_maxShake * ease, seed);

            if (_maxCameraShake > 0f)
                GameFeel.SustainShake(_maxCameraShake * ease);

            yield return null;
        }

        // 2) 터진다: 파편을 뿌리고, 빛이 번쩍이며 커진다
        Shake(0f, seed);

        if (_floating != null)
            _floating.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        if (_burstSparks != null)
            _burstSparks.Play(true);

        Exploded?.Invoke();

        for (float t = 0f; t < _burstDuration; t += Time.deltaTime)
        {
            float k = EaseOutCubic(t / _burstDuration);
            Apply(Mathf.Lerp(_maxDistort, _burstDistort, k), _maxNoiseSpeed, _burstPeak * k, Mathf.Lerp(_maxRim, _burstRim, k));
            SetAlpha(_darkHalo, 1f - k);
            yield return null;
        }

        if (_darkHalo != null)
            _darkHalo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // 3) 빛이 꺼진다 (입자 색의 알파를 줄인다)
        ParticleSystem glowSystem = _glow != null ? _glow.GetComponent<ParticleSystem>() : null;

        for (float t = 0f; t < _fadeDuration; t += Time.deltaTime)
        {
            SetAlpha(glowSystem, 1f - t / _fadeDuration);
            Apply(_burstDistort, _maxNoiseSpeed, _burstPeak, _burstRim);
            yield return null;
        }

        if (glowSystem != null)
            glowSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        _routine = null;
    }

    // 터진 뒤 둥근 빛(후광·떠다니는 입자 포함)을 처음 모습으로 duration초 동안 서서히 다시 띄운다
    public void Reappear(float duration)
    {
        if (_routine != null)
            return;

        if (_shakeTarget != null)
            _shakeTarget.localPosition = _shakeOrigin;

        Apply(0f, _baseNoiseSpeed, 0f, 0f);
        ParticleSystem glowSystem = GlowSystem;
        Restart(glowSystem);
        Restart(_darkHalo);

        if (_floating != null)
            _floating.Play(true);

        StartFade(glowSystem, 0f, 1f, duration);
    }

    // 보스전이 중단되어 결계를 처음 상태로 되돌릴 때 부른다(BossBarrierShield.ResetBarrier). 진행 중인 연출을 끊고 둥근 빛을 다시 띄운다
    public void ResetCore()
    {
        StopAllCoroutines();
        _routine = null;
        _fadeRoutine = null;

        if (_burstSparks != null)
            _burstSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        if (_horizontalFlare != null)
            _horizontalFlare.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        Reappear(0.5f);
    }

    // 빛(후광 포함)을 duration초 동안 서서히 끈다. 떠다니는 입자는 더 만들지 않는다
    public void FadeOut(float duration)
    {
        if (_floating != null)
            _floating.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        StartFade(GlowSystem, 1f, 0f, duration);
    }

    // 빛을 가로지르는 빛줄기를 한 번 번쩍인다
    public void FlashHorizontal()
    {
        if (_horizontalFlare == null)
            return;

        // 광원 크기를 줄여 두어도 빛줄기는 정해 둔 월드 크기로 낸다
        float scale = Mathf.Max(0.001f, transform.lossyScale.x);
        _horizontalFlare.transform.localScale = Vector3.one / scale;
        _horizontalFlare.Play(true);
        Flared?.Invoke();
    }

    private ParticleSystem GlowSystem => _glow != null ? _glow.GetComponent<ParticleSystem>() : null;

    // 입자 하나짜리 시스템을 알파 0으로 다시 낸다 (멈춰 둔 시스템을 처음부터 다시 재생)
    private static void Restart(ParticleSystem system)
    {
        if (system == null)
            return;

        // 처음부터 아주 조금 진행해 입자를 바로 만들어 두고(알파는 곧바로 0으로 맞춘다) 이어서 재생한다
        system.Simulate(0.001f, true, true, false);
        system.Play(true);
    }

    private void StartFade(ParticleSystem glowSystem, float from, float to, float duration)
    {
        if (_fadeRoutine != null)
            StopCoroutine(_fadeRoutine);

        _fadeRoutine = StartCoroutine(FadeRoutine(glowSystem, from, to, duration));
    }

    private IEnumerator FadeRoutine(ParticleSystem glowSystem, float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
            SetAlpha(glowSystem, alpha);
            SetAlpha(_darkHalo, alpha);
            yield return null;
        }

        SetAlpha(glowSystem, to);
        SetAlpha(_darkHalo, to);

        if (to <= 0f)
        {
            if (glowSystem != null)
                glowSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (_darkHalo != null)
                _darkHalo.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        _fadeRoutine = null;
    }

    private void Apply(float distort, float noiseSpeed, float burst, float rim)
    {
        if (_glow == null)
            return;

        _glow.GetPropertyBlock(_block);
        _block.SetFloat(s_distort, distort);
        _block.SetFloat(s_noiseSpeed, noiseSpeed);
        _block.SetFloat(s_burst, burst);
        _block.SetFloat(s_rim, rim);
        _glow.SetPropertyBlock(_block);
    }

    // 펄린 노이즈로 세 축을 각각 흔든다
    private void Shake(float amplitude, float seed)
    {
        if (_shakeTarget == null)
            return;

        float t = Time.time * _shakeFrequency;
        var offset = new Vector3(
            Mathf.PerlinNoise(seed, t) - 0.5f,
            Mathf.PerlinNoise(seed + 17f, t) - 0.5f,
            Mathf.PerlinNoise(seed + 41f, t) - 0.5f) * (2f * amplitude);
        _shakeTarget.localPosition = _shakeOrigin + offset;
    }

    // 입자의 시작 색 알파를 alpha(0~1)로 맞춘다
    private void SetAlpha(ParticleSystem system, float alpha)
    {
        if (system == null)
            return;

        int count = system.GetParticles(_one);

        for (int i = 0; i < count; i++)
        {
            Color32 c = _one[i].startColor;
            c.a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f);
            _one[i].startColor = c;
        }

        system.SetParticles(_one, count);
    }

    // 처음에 빠르고 끝으로 갈수록 느려진다. f(x) = 1 - (1 - x)^3
    private static float EaseOutCubic(float x)
    {
        float inverse = 1f - Mathf.Clamp01(x);
        return 1f - inverse * inverse * inverse;
    }
}
