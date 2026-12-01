using System.Collections.Generic;
using UnityEngine;

// 하늘 전체에서 손 위치로 모여드는 큰 번개 줄기 (콰강 낙뢰 연출용).
// 첫 내리침에 번쩍 터지고 이어서 두세 번 다시 내리치며 깜빡이는 섬광 곡선을 따른다. 줄기는 크게 휘고 곳곳에서 꺾인다.
// 파티클 셰이더에 기대지 않고 LineRenderer로 직접 그려서, 월드 슬로우(timeScale)나 후처리 톤과 상관없이 항상 보이게 한다.
// 시간은 unscaledDeltaTime을 쓴다. 줄기 끝점은 생성될 때 하늘에 고정되고, 손 쪽 끝은 이 오브젝트(손 머즐을 따라감)의 위치를 매번 따라간다.
public sealed class LightningStrikeBolts : MonoBehaviour
{
    private sealed class Strand
    {
        public LineRenderer Aura;
        public LineRenderer Glow;
        public LineRenderer Core;
        public Vector3 SkyPoint;
        public float WidthScale;
        public bool IsBranch;
        public float BranchAt;
        public Vector3 BranchEnd;
        public Vector3 LandingOffset;
        public float JitterScale;
        public float Delay;
        public float Life;
        public float NextRebuild;
    }

    [Header("줄기")]
    [SerializeField, Min(1)] private int _boltCount = 16;
    [SerializeField, Range(0f, 1f)] private float _branchChance = 0.7f;
    [SerializeField, Min(2)] private int _segments = 16;
    [Tooltip("줄기가 시작되는 하늘 지점까지의 거리(m)")]
    [SerializeField, Min(1f)] private float _skyDistance = 30f;
    [Tooltip("하늘 지점의 고도각 범위(도). 클수록 머리 위")]
    [SerializeField] private Vector2 _elevationRange = new Vector2(20f, 85f);
    [Tooltip("줄기가 꺾이는 정도(m)")]
    [SerializeField, Min(0f)] private float _jitter = 2.2f;

    [Header("무작위성")]
    [Tooltip("줄기마다 하늘 지점 거리를 이 비율 범위로 바꾼다 (1 = 그대로)")]
    [SerializeField] private Vector2 _skyDistanceRandom = new Vector2(0.6f, 1.35f);
    [Tooltip("손에 닿는 지점을 손 주변 이 반경(m) 안에서 흩뜨린다. 0이면 한 점에 모인다")]
    [SerializeField, Min(0f)] private float _landingSpread = 0.9f;
    [Tooltip("줄기마다 꺾이는 정도에 곱하는 배율 범위")]
    [SerializeField] private Vector2 _jitterRandom = new Vector2(0.6f, 1.5f);
    [Tooltip("줄기마다 굵기에 곱하는 배율 범위")]
    [SerializeField] private Vector2 _widthRandom = new Vector2(0.6f, 1.4f);
    [Tooltip("줄기가 서로 다른 시각에 내리치도록, 전체 시간 중 이 비율 안에서 시작 시각을 흩뜨린다")]
    [SerializeField, Range(0f, 0.8f)] private float _staggerFraction = 0.4f;
    [Tooltip("줄기가 다시 꺾이는 간격에 곱하는 배율 범위 (줄기마다 박자가 달라진다)")]
    [SerializeField] private Vector2 _flickerRandom = new Vector2(0.6f, 1.8f);

    [Header("번개 모양")]
    [Tooltip("줄기 전체가 크게 휘는 정도(m). 클수록 곧은 선에서 멀어진다")]
    [SerializeField, Min(0f)] private float _wander = 2.4f;
    [Tooltip("마디마다 날카롭게 꺾이는 확률")]
    [SerializeField, Range(0f, 1f)] private float _kinkChance = 0.14f;
    [Tooltip("가장 굵은 중심 줄기가 서는 고도각 범위(도). 거의 머리 위에서 내리친다")]
    [SerializeField] private Vector2 _mainElevation = new Vector2(70f, 88f);
    [Tooltip("중심 줄기의 굵기 배율")]
    [SerializeField, Min(1f)] private float _mainWidthScale = 1.7f;

    [Header("번쩍(섬광)")]
    [Tooltip("번쩍임 사이에서 줄기가 남는 밝기 (0~1)")]
    [SerializeField, Range(0f, 1f)] private float _baseGlow = 0.3f;
    [Tooltip("번쩍임이 가라앉는 데 걸리는 시간(초). 짧을수록 번쩍 하고 꺼진다")]
    [SerializeField, Min(0.01f)] private float _flashDecay = 0.07f;
    [Tooltip("첫 내리침 뒤에 다시 내리치는 횟수 범위")]
    [SerializeField] private Vector2Int _reStrikeCount = new Vector2Int(2, 4);
    [Tooltip("다시 내리치는 시각이 퍼지는 구간(초)")]
    [SerializeField, Min(0.1f)] private float _reStrikeWindow = 0.5f;
    [Tooltip("번쩍일 때 줄기가 굵어지는 비율 (0.6 = 최대 +60%)")]
    [SerializeField, Min(0f)] private float _flashWidthBoost = 0.6f;
    [Tooltip("번쩍임에 맞춰 밝기가 오르내리는 라이트(선택). 어두운 장면에서 주변이 번쩍 밝아진다")]
    [SerializeField] private Light _flashLight;
    [SerializeField, Min(0f)] private float _flashLightIntensity = 60f;

    [Tooltip("낙뢰가 손에 닿을 때마다 터뜨리는 섬광 파티클(총을 쏠 때의 총구 섬광과 같은 종류). 첫 내리침과 다시 내리칠 때마다 처음부터 다시 재생한다")]
    [SerializeField] private ParticleSystem[] _handBursts;
    [Tooltip("낙뢰가 내리치는 순간 화면 전체가 하얗게 번쩍이는 세기 (0이면 쓰지 않는다). SkillDim 풀스크린 패스의 Flash 패스가 전역 _SkillFlashWeight를 읽는다")]
    [SerializeField, Range(0f, 1.5f)] private float _screenFlash = 0.7f;

    [Header("굵기와 색")]
    [SerializeField, Min(0.01f)] private float _coreWidth = 0.25f;
    [SerializeField, Min(0.01f)] private float _glowWidth = 1.1f;
    [Tooltip("가장 바깥에 은은하게 번지는 빛 무리의 굵기")]
    [SerializeField, Min(0.01f)] private float _auraWidth = 2.6f;
    [ColorUsage(true, true)]
    [SerializeField] private Color _coreColor = new Color(0.95f, 0.82f, 1f, 1f);
    [ColorUsage(true, true)]
    [SerializeField] private Color _glowColor = new Color(0.8f, 0.3f, 1f, 1f);
    [ColorUsage(true, true)]
    [SerializeField] private Color _auraColor = new Color(0.73f, 0.07f, 1f, 1f);
    [Tooltip("무리(Aura) 투명도 배율")]
    [SerializeField, Range(0f, 1f)] private float _auraAlpha = 0.4f;
    [Tooltip("부드럽게 번지는 가산 머티리얼(Glow)")]
    [SerializeField] private Material _material;
    [Tooltip("가운데 선용 머티리얼. 손에 들린 번개와 같은 번개 텍스처 머티리얼(Lightning21l_Neon_x3)을 넣으면 외관이 같아진다. 비워 두면 단색 기본 머티리얼을 만들어 쓴다")]
    [SerializeField] private Material _coreMaterial;
    [Tooltip("코어 머티리얼의 번개 텍스처가 세로로 나뉜 칸 수(손에 든 번개는 4칸). 줄기마다 칸을 무작위로 골라 모양을 다르게 한다. 1이면 나누지 않는다")]
    [SerializeField, Min(1)] private int _coreTileRows = 4;

    [Header("시간(실시간 초)")]
    [SerializeField, Min(0.05f)] private float _duration = 0.6f;
    [SerializeField, Min(0.01f)] private float _flickerInterval = 0.045f;

    private readonly List<Strand> _strands = new List<Strand>();
    private static readonly int s_flashWeightId = Shader.PropertyToID("_SkillFlashWeight");

    private float _elapsed;
    private float[] _pulseTimes;
    private float[] _pulsePeaks;
    private int _firedPulses;
    private readonly Vector2[] _wanderControl = new Vector2[5];
    private Material _runtimeCoreMaterial;
    private Material[] _tileMaterials;

    private void OnEnable()
    {
        Clear();
        _elapsed = 0f;
        BuildPulses();
        for (int i = 0; i < _boltCount; i++)
        {
            // 0번은 거의 머리 위에서 내리치는 가장 굵은 중심 줄기
            bool main = i == 0;
            float distance = _skyDistance * Random.Range(_skyDistanceRandom.x, _skyDistanceRandom.y);
            Vector3 sky = transform.position + RandomSkyDirection(main) * distance;
            float width = main ? _mainWidthScale : Random.Range(_widthRandom.x, _widthRandom.y);
            AddStrand(sky, width, false, main);
        }
    }

    private void OnDisable()
    {
        Clear();
        SetFlashLight(0f);
        Shader.SetGlobalFloat(s_flashWeightId, 0f);
    }

    private void OnDestroy()
    {
        if (_runtimeCoreMaterial != null)
        {
            Destroy(_runtimeCoreMaterial);
        }

        if (_tileMaterials != null)
        {
            for (int i = 0; i < _tileMaterials.Length; i++)
            {
                Destroy(_tileMaterials[i]);
            }
        }
    }

    private void Update()
    {
        _elapsed += Time.unscaledDeltaTime;
        float life = Mathf.Clamp01(_elapsed / _duration);
        if (life >= 1f)
        {
            SetVisible(false);
            enabled = false;
            return;
        }

        // 번쩍임 곡선: 첫 내리침이 가장 세고, 몇 번 더 내리친 뒤 사라진다.
        float flash = EvaluateFlash(_elapsed);
        bool strike = false;
        while (_firedPulses < _pulseTimes.Length && _elapsed >= _pulseTimes[_firedPulses])
        {
            _firedPulses++;
            strike = true;
        }

        if (strike)
        {
            PlayHandBursts();
        }

        float endFade = Mathf.Clamp01(1f - Mathf.SmoothStep(0.7f, 1f, life));
        SetFlashLight(flash * endFade);

        // 화면 전체 섬광: 바닥 밝기(_baseGlow) 없이 내리치는 순간만 번쩍인다.
        Shader.SetGlobalFloat(s_flashWeightId, EvaluateFlash(_elapsed, 0f) * _screenFlash * endFade);

        Vector3 hand = transform.position;
        float widthMul = 1f + _flashWidthBoost * flash;
        for (int i = 0; i < _strands.Count; i++)
        {
            Strand strand = _strands[i];

            // 줄기마다 시작 시각과 수명이 조금씩 달라서 완전히 같은 순간에 나타나고 사라지지 않는다.
            float local = (_elapsed - strand.Delay) / strand.Life;
            bool active = local >= 0f && local < 1f;
            SetStrandVisible(strand, active);
            if (!active)
            {
                continue;
            }

            // 다시 내리칠 때마다 길이 새로 열린다(같은 자리지만 모양이 바뀐다).
            if (strike || _elapsed >= strand.NextRebuild)
            {
                strand.NextRebuild = _elapsed + _flickerInterval * Random.Range(_flickerRandom.x, _flickerRandom.y);
                Rebuild(strand, hand);
            }
            else
            {
                FollowHand(strand, hand);
            }

            float fade = 1f - Mathf.SmoothStep(0.5f, 1f, local);
            float a = fade * flash * Random.Range(0.75f, 1f);
            ApplyColor(strand.Aura, _auraColor, a * _auraAlpha);
            ApplyColor(strand.Glow, _glowColor, a * 0.85f);
            ApplyColor(strand.Core, _coreColor, a);
            strand.Aura.widthMultiplier = widthMul;
            strand.Glow.widthMultiplier = widthMul;
            strand.Core.widthMultiplier = widthMul;
        }
    }

    private void PlayHandBursts()
    {
        if (_handBursts == null)
        {
            return;
        }

        for (int i = 0; i < _handBursts.Length; i++)
        {
            ParticleSystem burst = _handBursts[i];
            if (burst != null)
            {
                burst.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                burst.Play(false);
            }
        }
    }

    private void BuildPulses()
    {
        int count = Random.Range(_reStrikeCount.x, _reStrikeCount.y + 1) + 1;
        _pulseTimes = new float[count];
        _pulsePeaks = new float[count];
        _pulseTimes[0] = 0f;
        _pulsePeaks[0] = 1f;
        for (int i = 1; i < count; i++)
        {
            _pulseTimes[i] = Random.Range(0.08f, _reStrikeWindow);
            _pulsePeaks[i] = Random.Range(0.55f, 0.95f);
        }

        // 시각 순으로 정렬 (작은 배열이라 단순 삽입 정렬)
        for (int i = 2; i < count; i++)
        {
            float t = _pulseTimes[i];
            float peak = _pulsePeaks[i];
            int j = i - 1;
            while (j >= 1 && _pulseTimes[j] > t)
            {
                _pulseTimes[j + 1] = _pulseTimes[j];
                _pulsePeaks[j + 1] = _pulsePeaks[j];
                j--;
            }

            _pulseTimes[j + 1] = t;
            _pulsePeaks[j + 1] = peak;
        }

        _firedPulses = 0;
    }

    private float EvaluateFlash(float t)
    {
        return EvaluateFlash(t, _baseGlow);
    }

    private float EvaluateFlash(float t, float floor)
    {
        float value = floor;
        for (int i = 0; i < _pulseTimes.Length; i++)
        {
            if (t >= _pulseTimes[i])
            {
                float pulse = _pulsePeaks[i] * Mathf.Exp(-(t - _pulseTimes[i]) / _flashDecay);
                value = Mathf.Max(value, pulse);
            }
        }

        return value;
    }

    private void SetFlashLight(float amount)
    {
        if (_flashLight == null)
        {
            return;
        }

        _flashLight.intensity = _flashLightIntensity * amount;
        _flashLight.enabled = amount > 0.001f;
    }

    private Vector3 RandomSkyDirection(bool main)
    {
        Vector2 range = main ? _mainElevation : _elevationRange;
        float elevation = Random.Range(range.x, range.y) * Mathf.Deg2Rad;
        float azimuth = Random.Range(0f, Mathf.PI * 2f);
        float horizontal = Mathf.Cos(elevation);
        return new Vector3(Mathf.Cos(azimuth) * horizontal, Mathf.Sin(elevation), Mathf.Sin(azimuth) * horizontal);
    }

    private void AddStrand(Vector3 sky, float widthScale, bool isBranch, bool forceBranch = false)
    {
        Strand strand = new Strand
        {
            SkyPoint = sky,
            WidthScale = widthScale,
            IsBranch = isBranch,
            JitterScale = Random.Range(_jitterRandom.x, _jitterRandom.y),
            LandingOffset = Random.insideUnitSphere * _landingSpread,
            Aura = CreateLine("Aura", _auraWidth * widthScale),
            Glow = CreateLine("Glow", _glowWidth * widthScale),
            Core = CreateLine("Core", _coreWidth * widthScale)
        };
        strand.Delay = Random.Range(0f, _duration * _staggerFraction);
        strand.Life = Mathf.Min(Random.Range(_duration * 0.5f, _duration) - strand.Delay * 0.5f, _duration - strand.Delay);
        strand.Life = Mathf.Max(strand.Life, 0.1f);
        _strands.Add(strand);
        Rebuild(strand, transform.position);

        if (isBranch)
        {
            return;
        }

        // 줄기 중간에서 갈라져 나가는 가지: 없거나, 하나이거나, 두 갈래
        int branches = forceBranch ? 2 : (Random.value < _branchChance ? (Random.value < 0.4f ? 2 : 1) : 0);
        for (int b = 0; b < branches; b++)
        {
            float at = Random.Range(0.2f, 0.75f);
            Vector3 from = Vector3.Lerp(sky, transform.position, at);
            Vector3 side = Vector3.ProjectOnPlane(Random.onUnitSphere, (transform.position - sky).normalized).normalized;
            Strand branch = new Strand
            {
                SkyPoint = from + side * Random.Range(3f, 10f) + Vector3.up * Random.Range(-3f, 3f),
                WidthScale = widthScale * 0.55f,
                IsBranch = true,
                BranchAt = at,
                BranchEnd = from,
                JitterScale = strand.JitterScale * Random.Range(0.8f, 1.3f),
                Delay = Mathf.Min(strand.Delay + Random.Range(0.02f, 0.12f), _duration - 0.1f)
            };
            branch.Life = Mathf.Max(0.1f, Mathf.Min(strand.Life * Random.Range(0.5f, 0.9f), _duration - branch.Delay));
            branch.Aura = CreateLine("Aura", _auraWidth * branch.WidthScale);
            branch.Glow = CreateLine("Glow", _glowWidth * branch.WidthScale);
            branch.Core = CreateLine("Core", _coreWidth * branch.WidthScale);
            _strands.Add(branch);
            Rebuild(branch, transform.position);
        }
    }

    private LineRenderer CreateLine(string lineName, float width)
    {
        GameObject go = new GameObject(lineName);
        go.transform.SetParent(transform, false);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 4;
        line.numCornerVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = lineName == "Core" ? GetCoreMaterial() : _material;
        line.positionCount = _segments;
        line.widthCurve = new AnimationCurve(
            new Keyframe(0f, width * 0.35f),
            new Keyframe(0.5f, width),
            new Keyframe(1f, width * 1.4f));
        return line;
    }

    private Material GetCoreMaterial()
    {
        if (_coreMaterial != null)
        {
            if (_coreTileRows <= 1)
            {
                return _coreMaterial;
            }

            if (_tileMaterials == null)
            {
                float rowHeight = 1f / _coreTileRows;
                _tileMaterials = new Material[_coreTileRows];
                for (int i = 0; i < _coreTileRows; i++)
                {
                    Material tile = new Material(_coreMaterial);
                    tile.mainTextureScale = new Vector2(1f, rowHeight);
                    tile.mainTextureOffset = new Vector2(0f, rowHeight * i);
                    _tileMaterials[i] = tile;
                }
            }

            return _tileMaterials[Random.Range(0, _tileMaterials.Length)];
        }

        if (_runtimeCoreMaterial == null)
        {
            _runtimeCoreMaterial = new Material(Shader.Find("Sprites/Default"));
        }

        return _runtimeCoreMaterial;
    }

    private void Rebuild(Strand strand, Vector3 hand)
    {
        Vector3 from = strand.IsBranch ? strand.BranchEnd : strand.SkyPoint;
        Vector3 to = strand.IsBranch ? strand.SkyPoint : hand + strand.LandingOffset;
        Vector3 dir = (to - from).normalized;
        Vector3 side1 = Vector3.Cross(dir, Vector3.up);
        if (side1.sqrMagnitude < 0.001f)
        {
            side1 = Vector3.Cross(dir, Vector3.right);
        }

        side1.Normalize();
        Vector3 side2 = Vector3.Cross(dir, side1);

        // 저주파: 줄기 전체가 크게 휜다 (양 끝은 고정). 고주파: 마디마다 흔들리고 가끔 날카롭게 꺾인다.
        _wanderControl[0] = Vector2.zero;
        _wanderControl[4] = Vector2.zero;
        for (int c = 1; c < 4; c++)
        {
            _wanderControl[c] = Random.insideUnitCircle * (_wander * strand.JitterScale);
        }

        for (int i = 0; i < _segments; i++)
        {
            float f = i / (float)(_segments - 1);
            Vector3 p = Vector3.Lerp(from, to, f);
            float envelope = Mathf.Sin(f * Mathf.PI);
            float scaled = f * 4f;
            int k = Mathf.Min((int)scaled, 3);
            float u = Mathf.SmoothStep(0f, 1f, scaled - k);
            Vector2 w = Vector2.Lerp(_wanderControl[k], _wanderControl[k + 1], u);
            Vector3 offset = (side1 * w.x + side2 * w.y) * envelope;
            offset += Vector3.ProjectOnPlane(Random.onUnitSphere, dir).normalized * (_jitter * strand.JitterScale * envelope * Random.Range(0.25f, 1f));
            if (Random.value < _kinkChance)
            {
                offset += Vector3.ProjectOnPlane(Random.onUnitSphere, dir).normalized * (_jitter * 3f * envelope);
            }

            // 손에 닿는 끝은 줄기마다 정해진 착지점에 정확히 닿게 한다.
            if (!strand.IsBranch && i == _segments - 1)
            {
                offset = Vector3.zero;
            }

            p += offset;
            strand.Aura.SetPosition(i, p);
            strand.Glow.SetPosition(i, p);
            strand.Core.SetPosition(i, p);
        }
    }

    private void FollowHand(Strand strand, Vector3 hand)
    {
        if (strand.IsBranch)
        {
            return;
        }

        int last = _segments - 1;
        Vector3 landing = hand + strand.LandingOffset;
        strand.Aura.SetPosition(last, landing);
        strand.Glow.SetPosition(last, landing);
        strand.Core.SetPosition(last, landing);
    }

    private static void ApplyColor(LineRenderer line, Color color, float alpha)
    {
        Color c = new Color(color.r, color.g, color.b, color.a * Mathf.Clamp01(alpha));
        line.startColor = c;
        line.endColor = c;
    }

    private static void SetStrandVisible(Strand strand, bool visible)
    {
        strand.Aura.enabled = visible;
        strand.Glow.enabled = visible;
        strand.Core.enabled = visible;
    }

    private void SetVisible(bool visible)
    {
        for (int i = 0; i < _strands.Count; i++)
        {
            _strands[i].Aura.enabled = visible;
            _strands[i].Glow.enabled = visible;
            _strands[i].Core.enabled = visible;
        }
    }

    private void Clear()
    {
        for (int i = 0; i < _strands.Count; i++)
        {
            if (_strands[i].Aura != null)
            {
                Destroy(_strands[i].Aura.gameObject);
            }

            if (_strands[i].Glow != null)
            {
                Destroy(_strands[i].Glow.gameObject);
            }

            if (_strands[i].Core != null)
            {
                Destroy(_strands[i].Core.gameObject);
            }
        }

        _strands.Clear();
    }
}
