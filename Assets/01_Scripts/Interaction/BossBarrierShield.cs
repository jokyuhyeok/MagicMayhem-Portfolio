using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 보스 광장 중앙의 결계 실드 이펙트. 배리어(돔)와 별개인 상호작용 대상으로, 플레이어가 범위 안에서 상호작용할 때까지 계속 띄워 두고
// 상호작용하면(또는 Break()를 부르면) 깨지는 연출을 한다. 상호작용 범위는 같은 오브젝트의 트리거 콜라이더다.
// 원본 이펙트는 한 번 재생되고 끝나는 파티클이라, 두 종류로 나눠 붙잡는다.
// - 한 번만 생기는 입자(큐브 면·테두리, 바닥 마법진): 등장 연출이 끝난 수명 중간에서 수명을 매 프레임 되돌려 멈춰 둔다
// - 계속 뿜는 입자(연기·빛·문양 조각): 반복 재생한다
// 깨지는 연출: 큐브가 노이즈 디졸브로 사라지고 → 안의 광원(BossBarrierCore)이 일그러지며 떨리다 터지고 → 화면이 암전된다.
// 광원이 터지면 보스 등장 연출(BossAppearanceSequence)을 시작하고, 화면이 완전히 어두워지면 실드 마법진을 지운다
public class BossBarrierShield : Interactable
{
    // 큐브 메시 이름의 앞부분. 이 메시를 그리는 파티클을 큐브로 본다
    private const string CubeMeshPrefix = "Cube_";

    // 큐브 안의 광원. 비워 두면 자식에서 찾는다
    [SerializeField] private BossBarrierCore _core;

    [Header("Hold")]
    // 한 번만 생기는 입자를 붙잡아 둘 수명 위치(0~1). 등장이 끝나고 사라지기 전인 구간이어야 한다
    [SerializeField, Range(0.2f, 0.7f)] private float _holdNormalizedAge = 0.5f;
    // 사라지기 시작할 수명 위치(0~1). 마법진은 이 위치로 건너뛰어 남은 사라지는 연출만 재생한다
    [SerializeField, Range(0.5f, 0.99f)] private float _releaseNormalizedAge = 0.72f;

    [Header("Cube Dissolve")]
    // 큐브가 디졸브로 사라지는 시간(초)
    [SerializeField, Min(0.05f)] private float _dissolveDuration = 1.2f;
    // 디졸브 시작·끝 값. UberFX 커스텀 데이터 Y(셰이더 UV0.w)가 침식 값이다: 1.3까지는 그대로 보이고,
    // 커질수록 디테일 노이즈 모양으로 군데군데 깎이다가 2.1 근처에서 완전히 사라진다 (X는 밝기라 건드리지 않는다)
    [SerializeField] private float _dissolveFrom = 1.3f;
    [SerializeField] private float _dissolveTo = 2.15f;

    [Header("Core")]
    // 상호작용 뒤 광원이 일그러지기 시작할 때까지(초)
    [SerializeField, Min(0f)] private float _coreDelay = 0.4f;

    [Header("Appearance")]
    // 광원이 터지는 순간 시작할 보스 등장 연출 (퍼지는 어둠 → 마법진 3겹 → 광원 → 연기·빛줄기 → Lusif). 비워 두면 같은 오브젝트에서 찾는다
    [SerializeField] private BossAppearanceSequence _appearance;

    [Header("Blackout")]
    // 터진 뒤 화면이 검게 되는 시간, 검은 채 머무는 시간, 다시 밝아지는 시간(초)
    [SerializeField, Min(0.01f)] private float _blackoutFadeIn = 0.3f;
    [SerializeField, Min(0f)] private float _blackoutHold = 1.5f;
    [SerializeField, Min(0.01f)] private float _blackoutFadeOut = 1f;

    private readonly List<ParticleSystem> _cube = new();
    private readonly List<ParticleSystem> _circle = new();
    private readonly List<ParticleSystem> _looping = new();
    private ParticleSystem.Particle[] _buffer = new ParticleSystem.Particle[16];
    private bool _released;
    private bool _holdCircle = true;

    // 깨지는 연출을 시작했는지
    public bool IsBroken => _released;

    // 깨지는 연출을 시작한 순간 (큐브가 사라지기 시작할 때)
    public event System.Action BreakStarted;

    protected override bool CanInteract => !_released;

    protected override string PromptText => "결계 파괴";

    private void Awake()
    {
        if (_core == null)
            _core = GetComponentInChildren<BossBarrierCore>(true);

        if (_appearance == null)
            _appearance = GetComponent<BossAppearanceSequence>();

        foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true))
        {
            var renderer = ps.GetComponent<ParticleSystemRenderer>();

            // 머티리얼 없는 묶음용 시스템은 그리지 않고, 광원은 자기 스크립트가 다루므로 손대지 않는다
            if (renderer == null || renderer.sharedMaterial == null)
                continue;

            if (_core != null && ps.transform.IsChildOf(_core.transform))
                continue;

            ParticleSystem.MainModule main = ps.main;
            ParticleSystem.EmissionModule emission = ps.emission;

            if (emission.burstCount > 0 && emission.rateOverTime.constantMax <= 1f)
            {
                bool isCube = renderer.renderMode == ParticleSystemRenderMode.Mesh
                    && renderer.mesh != null && renderer.mesh.name.StartsWith(CubeMeshPrefix);
                (isCube ? _cube : _circle).Add(ps);
            }
            else
            {
                main.loop = true;
                _looping.Add(ps);
            }
        }
    }

    private void LateUpdate()
    {
        if (!_released)
        {
            foreach (ParticleSystem ps in _cube)
                ClampAge(ps, _holdNormalizedAge, holdOnly: true);
        }

        if (_holdCircle)
        {
            foreach (ParticleSystem ps in _circle)
                ClampAge(ps, _holdNormalizedAge, holdOnly: true);
        }
    }

    protected override void Interact()
    {
        Break();
    }

    // 깨지는 연출을 시작한다. 이미 시작했으면 무시한다
    public void Break()
    {
        if (_released)
            return;

        _released = true;
        BreakStarted?.Invoke();
        StartCoroutine(BreakRoutine());
    }

    // 보스전이 중단됐을 때(체크포인트 부활 등) 깨지기 전으로 되돌린다. 다시 상호작용하면 깨지는 연출을 처음부터 본다 (BossWaveRegistration이 부른다).
    // 광원 위치·크기는 등장 연출이 먼저 되돌려 둔다 (BossAppearanceSequence.ResetAppearance)
    public void ResetBarrier()
    {
        StopAllCoroutines();

        if (_core != null)
        {
            _core.Exploded -= OnCoreExploded;
            _core.ResetCore();
        }

        _released = false;
        _holdCircle = true;
        SetCubeDissolve(_dissolveFrom);

        // 한 번만 생기는 입자는 처음부터 다시 재생하면 등장 뒤 수명 중간에서 다시 붙잡힌다 (LateUpdate)
        foreach (ParticleSystem ps in _cube)
            Replay(ps);

        foreach (ParticleSystem ps in _circle)
            Replay(ps);

        foreach (ParticleSystem ps in _looping)
            ps.Play(false);
    }

    private static void Replay(ParticleSystem ps)
    {
        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.Play(false);
    }

    private IEnumerator BreakRoutine()
    {
        foreach (ParticleSystem ps in _looping)
            ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);

        if (_core != null)
        {
            _core.Exploded += OnCoreExploded;
            StartCoroutine(DetonateAfter(_coreDelay));
        }
        else
        {
            OnCoreExploded();
        }

        // 큐브 디졸브: 노이즈로 깎이는 기준값을 내린다 (방향 없음)
        for (float t = 0f; t < _dissolveDuration; t += Time.deltaTime)
        {
            SetCubeDissolve(Mathf.Lerp(_dissolveFrom, _dissolveTo, t / _dissolveDuration));
            yield return null;
        }

        SetCubeDissolve(_dissolveTo);

        foreach (ParticleSystem ps in _cube)
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private IEnumerator DetonateAfter(float delay)
    {
        if (delay > 0f)
            yield return new WaitForSeconds(delay);

        _core.Detonate();
    }

    private void OnCoreExploded()
    {
        if (_core != null)
            _core.Exploded -= OnCoreExploded;

        // 등장 연출이 있으면 광원에서 퍼지는 어둠으로, 없으면 화면 전체 암전으로 어둡게 한다
        if (_appearance != null)
            _appearance.Play(OnBlack);
        else
            ScreenBlackout.Instance.Play(_blackoutFadeIn, _blackoutHold, _blackoutFadeOut, onBlack: OnBlack);
    }

    // 완전히 어두워진 순간: 실드 마법진을 지운다. 등장 연출이 있으면 어둠이 걷히기 전에 없애고,
    // 없으면(화면 전체 암전) 사라지는 연출을 이어서 재생한다
    private void OnBlack()
    {
        _holdCircle = false;

        foreach (ParticleSystem ps in _circle)
        {
            if (_appearance != null)
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            else
                ClampAge(ps, _releaseNormalizedAge, holdOnly: false);
        }
    }

    private void SetCubeDissolve(float value)
    {
        foreach (ParticleSystem ps in _cube)
        {
            ParticleSystem.CustomDataModule data = ps.customData;
            data.enabled = true;
            data.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            data.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(value));
        }
    }

    // 수명 위치가 target을 넘은 입자를 target으로 되돌린다. holdOnly가 아니면 아직 못 미친 입자도 target으로 건너뛴다
    private void ClampAge(ParticleSystem ps, float target, bool holdOnly)
    {
        int count = ps.particleCount;

        if (count == 0)
            return;

        if (_buffer.Length < count)
            _buffer = new ParticleSystem.Particle[count];

        count = ps.GetParticles(_buffer, count);
        bool changed = false;

        for (int i = 0; i < count; i++)
        {
            float lifetime = _buffer[i].startLifetime;
            float age = 1f - _buffer[i].remainingLifetime / lifetime;

            if (holdOnly ? age > target : age < target)
            {
                _buffer[i].remainingLifetime = lifetime * (1f - target);
                changed = true;
            }
        }

        if (changed)
            ps.SetParticles(_buffer, count);
    }
}
