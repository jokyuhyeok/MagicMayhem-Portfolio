using UnityEngine;

// 몸에 붙인 메시 이펙트(PSMeshRendererUpdater)를 평소에는 숨기고, 스킬 효과(BodyGlowEffect)가 Pulse를 부를 때만 켠다.
// 켜고 꺼지는 속도는 PSMeshRendererUpdater의 Fade Time을 따른다 (투명도가 서서히 오르내린다).
// 같은 속도로 몸 쉐이더(MagicMayhem/Character/ToonLit)의 림(테두리) 빛과 밝기도 서서히 세게 / 약하게 바꾼다.
// (메시 이펙트의 GlowCutout 머티리얼은 몸에 입히면 오히려 어두워져서, 몸 메시에는 입히지 않고 림과 밝기만 쓴다)
// (몸 쉐이더에 MaterialPropertyBlock으로 값을 넣으면 몸이 통째로 어둡게 변해서, 머티리얼 인스턴스의 값을 직접 바꾼다)
// WeaponFireGlow의 몸 버전이다. 이펙트 오브젝트(PSMeshRendererUpdater가 있는 오브젝트)에 붙인다.
[RequireComponent(typeof(PSMeshRendererUpdater))]
public class BodyMeshGlow : MonoBehaviour
{
    private static readonly int s_rimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int s_rimIntensityId = Shader.PropertyToID("_RimIntensity");
    private static readonly int s_rimPowerId = Shader.PropertyToID("_RimPower");
    private static readonly int s_brightnessId = Shader.PropertyToID("_Brightness");

    [Header("림 빛 (몸 쉐이더의 테두리 발광)")]
    [Label("림 빛 사용", "켜면 글로우가 켜지는 동안 몸 테두리가 같이 빛난다. 평소 값은 머티리얼의 림 값이다")]
    [SerializeField] private bool _useRim = true;

    [Label("림 색", "켜졌을 때의 테두리 색")]
    [SerializeField] private Color _rimColor = new Color(0.72f, 0.45f, 1f, 1f);

    [Label("림 세기", "켜졌을 때의 림 세기. 머티리얼의 평소 값(0.5)보다 크게 둔다")]
    [SerializeField, Min(0f)] private float _rimIntensity = 3.5f;

    [Label("림 폭", "켜졌을 때의 림 폭. 작을수록 테두리가 넓게 번진다 (머티리얼의 평소 값은 3)")]
    [SerializeField, Min(0.1f)] private float _rimPower = 1.8f;

    [Label("밝기 사용", "켜면 글로우가 켜지는 동안 몸 전체가 밝아진다 (쉐이더의 밝기 값을 올린다)")]
    [SerializeField] private bool _useBrightness = true;

    [Label("밝기", "켜졌을 때의 몸 밝기. 머티리얼의 평소 값(1.1)보다 크게 둔다")]
    [SerializeField, Min(0f)] private float _brightness = 1.6f;

    [Header("번개")]
    [Label("번개 오브젝트", "글로우가 켜지는 동안만 방출되는 번개 파티클의 루트. 비워 두면 번개는 없다")]
    [SerializeField] private GameObject _lightningRoot;

    private PSMeshRendererUpdater _effect;
    private ParticleSystem[] _lightning;
    private bool _lightningOn;
    [Label("꺼지는 시간(초)", "글로우가 풀리는 데 걸리는 시간. 켜지는 시간은 Fade Time을 따르고, 꺼질 때만 이 시간을 쓴다. 클수록 천천히 풀린다")]
    [SerializeField, Min(0.01f)] private float _fadeOutTime = 1f;

    private Material[] _rimMaterials;
    private Color _baseRimColor;
    private float _baseRimIntensity;
    private float _baseRimPower;
    private float _baseBrightness;
    private float _rimWeight;
    private float _holdUntil;
    private int _syncFrames;

    private void Awake()
    {
        _effect = GetComponent<PSMeshRendererUpdater>();
        SetupRim();
        SetupLightning();
    }

    private void OnEnable()
    {
        // PSMeshRendererUpdater는 켜질 때 투명도 0에서 시작해 켜짐으로 올라간다.
        // 투명도가 한 번 움직인 뒤(2프레임 뒤)에 끄는 상태로 바꿔야 평소에 확실히 숨겨진다 (WeaponFireGlow와 같다)
        _holdUntil = 0f;
        _syncFrames = 2;
        _rimWeight = 0f;
    }

    private void OnDisable()
    {
        ClearRim();
        SetLightning(false);
    }

    private void OnDestroy()
    {
        if (_rimMaterials == null)
            return;

        for (int i = 0; i < _rimMaterials.Length; i++)
        {
            if (_rimMaterials[i] != null)
                Destroy(_rimMaterials[i]);
        }
    }

    // seconds초 동안 몸 이펙트를 켠다. 이미 켜져 있으면 끝나는 시각만 늦춘다
    public void Pulse(float seconds)
    {
        _holdUntil = Mathf.Max(_holdUntil, Time.time + seconds);

        if (_syncFrames <= 0)
            _effect.IsActive = true;
    }

    // 켜져 있는 몸 이펙트를 지금부터 seconds초 뒤에 끄도록 끝나는 시각을 당기거나 늦춘다 (꺼진 상태면 아무것도 하지 않는다)
    public void EndAfter(float seconds)
    {
        if (_syncFrames > 0 || !_effect.IsActive)
            return;

        _holdUntil = Time.time + seconds;
    }

    private void Update()
    {
        if (_syncFrames > 0)
        {
            _syncFrames--;

            if (_syncFrames == 0)
                _effect.IsActive = Time.time < _holdUntil;

            return;
        }

        if (_effect.IsActive && Time.time >= _holdUntil)
            _effect.IsActive = false;

        UpdateRim();
        SetLightning(_effect.IsActive || _rimWeight > 0.35f);
    }

    private void SetupLightning()
    {
        if (_lightningRoot == null)
            return;

        _lightning = _lightningRoot.GetComponentsInChildren<ParticleSystem>(true);
        _lightningOn = true;
        SetLightning(false);
    }

    // 번개 파티클의 방출만 켜고 끈다. 이미 나온 번개는 수명이 다하면 사라진다
    private void SetLightning(bool on)
    {
        if (_lightning == null || _lightningOn == on)
            return;

        _lightningOn = on;

        for (int i = 0; i < _lightning.Length; i++)
        {
            ParticleSystem system = _lightning[i];

            if (system == null)
                continue;

            if (on)
            {
                system.Play(false);
            }
            else
            {
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    // 메시 이펙트가 입혀진 메시(MeshObject)의 머티리얼 인스턴스와, 그 머티리얼의 평소 림 값을 기억해 둔다
    private void SetupRim()
    {
        if (!_useRim || _effect.MeshObject == null)
            return;

        SkinnedMeshRenderer[] renderers = _effect.MeshObject.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var materials = new System.Collections.Generic.List<Material>();

        for (int i = 0; i < renderers.Length; i++)
        {
            // renderer.material은 이 렌더러 전용 복사본을 만들어 돌려준다 (공유 머티리얼 에셋은 건드리지 않는다)
            Material instance = renderers[i].sharedMaterial != null ? renderers[i].material : null;

            if (instance != null && instance.HasProperty(s_rimIntensityId))
                materials.Add(instance);
        }

        if (materials.Count == 0)
            return;

        _rimMaterials = materials.ToArray();

        Material first = _rimMaterials[0];
        _baseRimColor = first.GetColor(s_rimColorId);
        _baseRimIntensity = first.GetFloat(s_rimIntensityId);
        _baseRimPower = first.GetFloat(s_rimPowerId);
        _baseBrightness = first.HasProperty(s_brightnessId) ? first.GetFloat(s_brightnessId) : 1f;
    }

    // 켜짐 / 꺼짐을 Fade Time에 걸쳐 부드럽게 따라간다
    private void UpdateRim()
    {
        if (_rimMaterials == null)
            return;

        float target = _effect.IsActive ? 1f : 0f;
        float previous = _rimWeight;

        float fadeTime = target > _rimWeight ? _effect.FadeTime : _fadeOutTime;
        _rimWeight = Mathf.MoveTowards(_rimWeight, target, Time.deltaTime / Mathf.Max(0.01f, fadeTime));

        if (_rimWeight <= 0f)
        {
            if (previous > 0f)
                ClearRim();

            return;
        }

        float eased = _rimWeight * _rimWeight * (3f - 2f * _rimWeight);
        ApplyRim(eased);
    }

    private void ApplyRim(float amount)
    {
        for (int i = 0; i < _rimMaterials.Length; i++)
        {
            Material material = _rimMaterials[i];

            if (material == null)
                continue;

            material.SetColor(s_rimColorId, Color.Lerp(_baseRimColor, _rimColor, amount));
            material.SetFloat(s_rimIntensityId, Mathf.Lerp(_baseRimIntensity, _rimIntensity, amount));
            material.SetFloat(s_rimPowerId, Mathf.Lerp(_baseRimPower, _rimPower, amount));

            if (_useBrightness)
                material.SetFloat(s_brightnessId, Mathf.Lerp(_baseBrightness, _brightness, amount));
        }
    }

    // 림 값을 머티리얼 원래 값으로 되돌린다
    private void ClearRim()
    {
        if (_rimMaterials == null)
            return;

        ApplyRim(0f);
    }
}
