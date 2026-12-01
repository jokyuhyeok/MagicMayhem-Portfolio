using UnityEngine;

// 스킬이 진행되는 동안 시전자 발밑에 발판 VFX를 깔고 발을 따라다니게 해서, 공중에 멈춰 앉아 있는 느낌을 준다.
// 발판은 시작할 때 한 번 만들고, 스킬이 끝나거나 끊기면(또는 "끝내는 효과"가 불리면) 입자를 부드럽게 걷고 지운다.
// 위치는 몸 기준점이 아니라 콜라이더 맨 아래(PlayerAMotor.FeetPosition)다. 공중에 떠 있어도 발밑에 붙는다.
[CreateAssetMenu(fileName = "HoverPlatform", menuName = "PlayerA/Skill Effect/Hover Platform")]
public class HoverPlatformEffect : SkillEffect
{
    [Label("발판 VFX 프리팹", "발밑에 깔 반복 재생 VFX (마법진, 글로우, 번개, 스파크, 점광원). 비어 있으면 아무 일도 하지 않는다")]
    [SerializeField] private GameObject _prefab;

    [Label("발판 높이(발 기준, m)", "발에서 이만큼 위에 깐다. 발이 묻히지 않게 0보다 조금 크게 둔다")]
    [SerializeField] private float _height = 0.04f;

    [Label("크기 배율", "발판 전체 크기. 1이 원래 크기")]
    [SerializeField, Min(0.1f)] private float _scale = 1f;

    [Label("사라지는 시간(초)", "끝난 뒤 발판 오브젝트를 지우기까지의 시간. 입자와 빛은 이보다 먼저 서서히 사라진다")]
    [SerializeField, Min(0f)] private float _fadeOutSeconds = 1.6f;

    [Label("최대 지속 시간(초)", "스킬이 끝나지 않아도 이 시간이 지나면 걷는다 (안전장치)")]
    [SerializeField, Min(0.1f)] private float _maxSeconds = 6f;

    [Label("끝내는 효과", "켜면 발판을 새로 깔지 않고, 지금 깔려 있는 발판을 걷는다. 공중에서 쏘고 내려가는 순간(샷 이벤트)에 걸어 쓴다")]
    [SerializeField] private bool _endsPlatform;

    public override void Execute(SkillContext context)
    {
        if (context == null)
            return;

        if (_endsPlatform)
        {
            HoverPlatformRunner.EndAll(context);
            return;
        }

        if (_prefab == null || context.Caster == null)
            return;

        HoverPlatformRunner runner = new GameObject("HoverPlatform").AddComponent<HoverPlatformRunner>();
        runner.Begin(context, Instantiate(_prefab), _height, _scale, _fadeOutSeconds, _maxSeconds);

        // 같은 효과가 다시 실행돼도 러너마다 따로 정리한다
        context.OnEnd(runner, _ => runner.End());
    }
}

// HoverPlatformEffect가 만드는 임시 오브젝트. 발판을 발 위치에 붙여 따라다니게 하고, 끝나면 서서히 걷는다
internal sealed class HoverPlatformRunner : MonoBehaviour
{
    // 끝낼 때 남은 입자의 수명을 이 비율로 줄인다. 프리팹 알파 곡선의 마지막 구간(12%)과 같게 둬서 바로 사라지기 시작한다
    private const float ParticleFadeTail = 0.12f;
    // 끝난 뒤 점광원이 꺼지는 시간(초, 실제 시간)
    private const float LightFadeSeconds = 0.35f;
    // 번개 느낌의 빛 깜빡임 폭 (기본 밝기에 곱한다)
    private const float FlickerMin = 0.45f;
    private const float FlickerMax = 1.8f;

    // 지금 깔려 있는 발판들. "끝내는 효과"가 시전 단위로 찾아서 걷는다
    private static readonly System.Collections.Generic.List<HoverPlatformRunner> s_active = new System.Collections.Generic.List<HoverPlatformRunner>();

    private SkillContext _context;
    private GameObject _platform;
    private Light[] _lights;
    private float[] _lightBase;
    private float _height;
    private float _fadeOutSeconds;
    private float _timeLeft;
    private float _fadeLeft;
    private bool _ended;

    public void Begin(SkillContext context, GameObject platform, float height, float scale, float fadeOutSeconds, float maxSeconds)
    {
        _context = context;
        _platform = platform;
        _height = height;
        _fadeOutSeconds = fadeOutSeconds;
        _timeLeft = maxSeconds;

        _platform.transform.localScale *= scale;

        _lights = _platform.GetComponentsInChildren<Light>();
        _lightBase = new float[_lights.Length];

        for (int i = 0; i < _lights.Length; i++)
            _lightBase[i] = _lights[i].intensity;

        s_active.Add(this);
        Follow();
    }

    // 이 시전(context)에서 깐 발판을 모두 걷는다
    public static void EndAll(SkillContext context)
    {
        for (int i = s_active.Count - 1; i >= 0; i--)
        {
            // 이미 지워진 러너는 목록에서 치운다
            if (s_active[i] == null)
                s_active.RemoveAt(i);
            else if (s_active[i]._context == context)
                s_active[i].End();
        }
    }

    // 새 입자를 멈추고 남은 입자를 부드럽게 걷은 뒤 지운다
    public void End()
    {
        if (_ended)
            return;

        _ended = true;
        _fadeLeft = LightFadeSeconds;
        s_active.Remove(this);

        if (_platform != null)
        {
            foreach (ParticleSystem particles in _platform.GetComponentsInChildren<ParticleSystem>())
            {
                particles.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                ShortenLifetimes(particles);
            }

            Destroy(_platform, _fadeOutSeconds);
        }

        // 러너는 빛이 꺼질 때까지 남아서 LateUpdate에서 서서히 끈다
        Destroy(gameObject, Mathf.Max(_fadeOutSeconds, LightFadeSeconds));
    }

    // 살아 있는 입자의 남은 수명을 줄여서 곧바로 사라지기 시작하게 한다 (알파 곡선의 마지막 구간으로 건너뛴다)
    private static void ShortenLifetimes(ParticleSystem particles)
    {
        ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[particles.particleCount];
        int count = particles.GetParticles(buffer);

        for (int i = 0; i < count; i++)
            buffer[i].remainingLifetime = Mathf.Min(buffer[i].remainingLifetime, buffer[i].startLifetime * ParticleFadeTail);

        particles.SetParticles(buffer, count);
    }

    private void LateUpdate()
    {
        if (_ended)
        {
            FadeLights();
            return;
        }

        _timeLeft -= Time.deltaTime;

        // 시전자가 사라졌거나 시간이 다 됐으면 걷는다
        if (_context.Caster == null || _timeLeft <= 0f)
        {
            End();
            return;
        }

        Follow();
        FlickerLights();
    }

    // 점광원을 번개처럼 살짝 깜빡인다
    private void FlickerLights()
    {
        for (int i = 0; i < _lights.Length; i++)
        {
            if (_lights[i] != null)
                _lights[i].intensity = _lightBase[i] * Random.Range(FlickerMin, FlickerMax);
        }
    }

    // 끝난 뒤 점광원을 서서히 끈다 (월드가 느려져도 제 속도로)
    private void FadeLights()
    {
        _fadeLeft = Mathf.Max(0f, _fadeLeft - Time.unscaledDeltaTime);
        float ratio = _fadeLeft / LightFadeSeconds;

        for (int i = 0; i < _lights.Length; i++)
        {
            if (_lights[i] != null)
                _lights[i].intensity = _lightBase[i] * ratio;
        }
    }

    // 발판을 시전자 발 위치에 둔다 (발 위치는 콜라이더 맨 아래)
    private void Follow()
    {
        if (_platform == null || _context.Caster == null)
            return;

        Vector3 feet = _context.Motor != null ? _context.Motor.FeetPosition : _context.Caster.position;
        _platform.transform.position = feet + Vector3.up * _height;
    }
}
