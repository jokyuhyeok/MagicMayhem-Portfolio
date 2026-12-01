using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// GameFeel의 실행을 맡는 오브젝트. 플레이가 시작되면 자동으로 하나 만들어지므로 씬에 따로 둘 필요가 없다.
// 시간 요청 갱신, Cinemachine Impulse 발생, FOV 펀치 계산을 한곳에서 한다.
[DefaultExecutionOrder(-1000)]
public class GameFeelRunner : MonoBehaviour
{
    private struct FovPunch
    {
        public float Offset;
        public float InTime;
        public float OutTime;
        public float Elapsed;
    }

    // 줌 펄스의 모션 블러 곡선: 확대하는 동안 Peak까지 오르고, 확대가 끝나면 Linger초에 걸쳐 0으로 내려간다
    private struct BlurPulse
    {
        public float Peak;
        public float InTime;
        public float Linger;
        public float Elapsed;
    }

    // 줌 펄스 초점: FOV 펀치와 같은 곡선(InTime 동안 0→1, OutTime 동안 1→0)으로 카메라가 Point를 향한다
    private struct FocusPulse
    {
        public Vector3 Point;
        public float InTime;
        public float OutTime;
        public float Elapsed;
    }

    // 줌 펄스 모션 블러 볼륨의 우선순위. 씬 후처리 볼륨(모션 블러 세기 0)보다 높아야 한다
    private const float ZoomBlurPriority = 1000f;

    // 화면 셰이더(FeelOverlay의 일렁거림 등)가 읽는 실제 시간(초). 슬로우나 히트스톱 중에도 흐른다
    private static readonly int s_unscaledTimeId = Shader.PropertyToID("_GameFeelTime");

    public static GameFeelRunner Instance { get; private set; }

    // 동시에 낼 수 있는 연출 효과음 수
    private const int AudioSourceCount = 4;

    private readonly TimeScaleController _timeController = new TimeScaleController();
    private readonly List<FovPunch> _fovPunches = new List<FovPunch>();
    private readonly List<BlurPulse> _blurPulses = new List<BlurPulse>();
    // 진행 중인 줌 초점 (새로 나온 것이 이전 것을 대신한다)
    private FocusPulse _focus;
    private bool _hasFocus;
    // 줌 펄스 동안만 켜지는 전역 모션 블러 볼륨 (처음 쓸 때 만든다)
    private Volume _zoomBlurVolume;
    private CinemachineImpulseSource _impulseSource;
    private AudioSource[] _audioSources;
    private int _nextAudioSource;
    private FeelVisualPlayer _visuals;

    // 지금 카메라에 더해야 할 FOV 변화량(도). GameFeelCameraExtension이 읽는다
    public float FovOffset { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        if (Instance != null)
            return;

        var go = new GameObject("[GameFeel]");
        DontDestroyOnLoad(go);
        go.AddComponent<GameFeelRunner>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _visuals = new FeelVisualPlayer(transform);

        // 카메라 흔들림은 실제 시간으로 흐르게 한다 (슬로모에서 느려지지 않고, 히트스톱 중에도 멈추지 않는다)
        CinemachineImpulseManager.Instance.IgnoreTimeScale = true;

        _impulseSource = gameObject.AddComponent<CinemachineImpulseSource>();

        // 코드로 추가한 Impulse Source는 에디터에서 추가할 때와 달리 기본값이 Legacy(신호 에셋 필요)라
        // 아무 흔들림도 나오지 않는다. 에디터의 기본값(Uniform)과 같게 직접 채운다
        _impulseSource.ImpulseDefinition = new CinemachineImpulseDefinition
        {
            ImpulseChannel = 1,
            ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump,
            CustomImpulseShape = new AnimationCurve(),
            ImpulseDuration = 0.2f,
            ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform,
            DissipationDistance = 100f,
            DissipationRate = 0.25f,
            PropagationSpeed = 343f
        };
        _impulseSource.DefaultVelocity = Vector3.down;

        // 효과음은 위치 없이(2D) 한 번씩 재생한다. 슬로우나 히트스톱 중에도 원래 속도로 들린다
        // 소리마다 피치를 따로 주려고 소스 여러 개를 돌려 쓴다 (한 소스에 PlayOneShot을 겹치면 피치가 같이 바뀐다)
        _audioSources = new AudioSource[AudioSourceCount];

        for (int i = 0; i < AudioSourceCount; i++)
        {
            _audioSources[i] = gameObject.AddComponent<AudioSource>();
            _audioSources[i].playOnAwake = false;
            _audioSources[i].spatialBlend = 0f;
        }
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        _timeController.Reset();
        _visuals?.Clear();
        Instance = null;
    }

    public void PlayTime(float scale, float duration, float blendOut, int priority)
    {
        _timeController.Add(scale, duration, blendOut, priority);
    }

    public void CancelTimeBelow(int priority)
    {
        _timeController.CancelBelow(priority);
    }

    // Release할 때까지 유지되는 시간 배율 요청 (스킬 슬로우). 돌려준 번호로 ReleaseTime한다
    public int HoldTime(float scale, int priority)
    {
        return _timeController.AddHold(scale, priority);
    }

    public void ReleaseTime(int id, float blendOut)
    {
        _timeController.Release(id, blendOut);
    }

    // 처음 한 번 터진 뒤 간격을 두고 더 터뜨린다 (카메라 흔들림 + FOV 펀치 + 소리). 간격은 실제 시간이라 히트스톱 중에도 흐른다
    public void PlayRepeats(GameFeelProfile profile, Vector3 direction, float intensity)
    {
        if (profile == null || profile.RepeatCount <= 0)
            return;

        StartCoroutine(RepeatRoutine(profile, direction, intensity));
    }

    private System.Collections.IEnumerator RepeatRoutine(GameFeelProfile profile, Vector3 direction, float intensity)
    {
        int count = profile.RepeatCount;

        for (int i = 0; i < count; i++)
        {
            yield return new WaitForSecondsRealtime(profile.RepeatInterval);

            float t = count > 1 ? i / (float)(count - 1) : 0f;
            float strength = intensity * (1f - profile.RepeatDecay * t);

            PlayShake(direction, profile.RepeatShakeForce * strength, profile.RepeatShakeDuration, CinemachineImpulseDefinition.ImpulseShapes.Bump);
            PlayFov(profile.RepeatFov * strength, 0.02f, profile.RepeatFovOutTime);

            if (profile.RepeatPlaySound)
                PlaySound(profile.Sound, profile.SoundVolume, profile.SoundPitchRandom, profile.SoundPitch);
        }
    }

    public void PlayShake(Vector3 direction, float force, float duration, CinemachineImpulseDefinition.ImpulseShapes shape)
    {
        if (force <= 0f || _impulseSource == null)
            return;

        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector3.up;

        _impulseSource.ImpulseDefinition.ImpulseShape = shape;
        _impulseSource.ImpulseDefinition.ImpulseDuration = duration;
        _impulseSource.GenerateImpulseWithVelocity(direction.normalized * force);
    }

    // 눈에 보이는 연출(후처리, 셰이더, VFX, 머티리얼). hold는 곡선에서 최대 세기를 유지하는 시간(초)
    public void PlayVisual(FeelVisualSettings settings, float hold, FeelAnchors anchors, float scale)
    {
        _visuals.Play(settings, hold, anchors, scale);
    }

    public void PlayVisualOnTarget(FeelVisualSettings settings, float hold, FeelMaterialTarget target, float scale)
    {
        _visuals.PlayOnTarget(settings, hold, target, scale);
    }

    // Release할 때까지 유지되는 눈에 보이는 연출. 돌려준 번호로 ReleaseVisual한다
    public int HoldVisual(FeelVisualSettings settings, FeelAnchors anchors, float scale, bool sticky = false)
    {
        return _visuals.Hold(settings, anchors, scale, sticky);
    }

    public void ReleaseVisual(int id)
    {
        _visuals.Release(id);
    }

    public void CancelVisuals(Transform anchor, float blendOut, bool skipSticky = false)
    {
        _visuals.Cancel(anchor, blendOut, skipSticky);
    }

    // 프로필의 효과음을 한 번 재생한다. 비어 있으면 아무 일도 없다
    // pitchRandom만큼 피치를 1 ± 범위에서 흔든다. 설정 창의 효과음 음량을 따른다
    public void PlaySound(AudioClip clip, float volume, float pitchRandom = 0f, float basePitch = 1f)
    {
        if (clip == null || _audioSources == null || volume <= 0f)
            return;

        // 놀고 있는 소스를 우선 쓰고, 모두 재생 중이면 가장 오래 쓴 것을 가로챈다
        AudioSource source = _audioSources[_nextAudioSource];

        for (int i = 0; i < AudioSourceCount; i++)
        {
            int index = (_nextAudioSource + i) % AudioSourceCount;

            if (!_audioSources[index].isPlaying)
            {
                source = _audioSources[index];
                _nextAudioSource = index;
                break;
            }
        }

        _nextAudioSource = (_nextAudioSource + 1) % AudioSourceCount;

        source.clip = clip;
        source.volume = volume * GameSettings.SfxVolume;
        source.pitch = basePitch + Random.Range(-pitchRandom, pitchRandom);
        source.Play();
    }

    public void PlayFov(float offset, float inTime, float outTime)
    {
        if (Mathf.Approximately(offset, 0f))
            return;

        _fovPunches.Add(new FovPunch { Offset = offset, InTime = inTime, OutTime = outTime });
    }

    // 줌 펄스: 확대하는 동안(inTime, 실제 시간) 시간 배율을 낮추고, 모션 블러를 blur까지 올렸다가 확대가 끝나면 linger초에 걸쳐 걷는다
    public void PlayZoomPulse(float inTime, float timeScale, float blur, float linger, int priority)
    {
        inTime = Mathf.Max(0.01f, inTime);

        // 확대가 끝날 무렵 부드럽게 1로 돌아오도록 마지막 1/3을 풀리는 구간으로 둔다
        if (timeScale < 1f)
            _timeController.Add(timeScale, inTime, inTime / 3f, priority);

        if (blur > 0f)
            _blurPulses.Add(new BlurPulse { Peak = Mathf.Clamp01(blur), InTime = inTime, Linger = Mathf.Max(0.01f, linger) });
    }

    // 빨려듦: 지점 쪽으로 서서히 당겨지며(Distance) 툭툭 끌려간다(Tug). 곡선은 In → Hold → Out (실제 시간)
    private struct SuctionPulse
    {
        public Vector3 Point;
        public float Distance;
        public float Tug;
        public float Frequency;
        public Vector3 Timing;
        public float Elapsed;
    }

    private SuctionPulse _suction;
    private bool _hasSuction;

    public void PlaySuction(CinemachineVirtualCameraBase camera, Vector3 point, float distance, float tug, float frequency, Vector3 timing)
    {
        timing.x = Mathf.Max(0.01f, timing.x);
        timing.y = Mathf.Max(0f, timing.y);
        timing.z = Mathf.Max(0.01f, timing.z);
        _suctionCamera = camera;
        _suction = new SuctionPulse { Point = point, Distance = distance, Tug = tug, Frequency = Mathf.Max(0.1f, frequency), Timing = timing };
        _hasSuction = true;
    }

    private CinemachineVirtualCameraBase _suctionCamera;

    public bool TryGetSuction(out Vector3 point, out float offset, CinemachineVirtualCameraBase camera = null)
    {
        point = _suction.Point;
        offset = 0f;

        if (!_hasSuction || (camera != null && camera != _suctionCamera))
            return false;

        SuctionPulse s = _suction;
        float t = s.Elapsed;
        float inEnd = s.Timing.x, holdEnd = inEnd + s.Timing.y;

        // 당겨지는 정도: 커질 때는 점점 빨라지고(빨려듦), 돌아올 때는 부드럽게 풀린다
        float envelope = t < inEnd ? (t / inEnd) * (t / inEnd)
            : t < holdEnd ? 1f
            : 1f - Mathf.SmoothStep(0f, 1f, (t - holdEnd) / s.Timing.z);

        // 툭툭 끌려가는 움직임: 앞으로만 짧게 잡아당겼다 놓는다 (사인 반파의 제곱)
        float wave = Mathf.Max(0f, Mathf.Sin(t * s.Frequency * Mathf.PI * 2f));
        offset = envelope * (s.Distance + s.Tug * wave * wave);
        return offset > 0f;
    }

    private void UpdateSuction(float dt)
    {
        if (!_hasSuction)
            return;

        _suction.Elapsed += dt;

        if (_suction.Elapsed >= _suction.Timing.x + _suction.Timing.y + _suction.Timing.z)
            _hasSuction = false;
    }

    // 이어지는 흔들림: 마지막으로 넣은 세기를 잠깐 유지하다가, 더 넣지 않으면 0이 된다 (넣는 쪽이 멈추거나 사라져도 흔들림이 남지 않게)
    public float SustainedShake { get; private set; }
    private float _sustainedShakeHold;
    private const float SustainedShakeHoldTime = 0.1f;

    public void SustainShake(float amplitude)
    {
        SustainedShake = Mathf.Max(0f, amplitude);
        _sustainedShakeHold = SustainedShakeHoldTime;
    }

    private void UpdateSustainedShake(float dt)
    {
        if (_sustainedShakeHold <= 0f)
            return;

        _sustainedShakeHold -= dt;

        if (_sustainedShakeHold <= 0f)
            SustainedShake = 0f;
    }

    // 줌 초점: inTime 동안 카메라가 focus를 향해 돌고, outTime 동안 원래 방향으로 돌아온다 (FOV 펀치와 같은 곡선)
    public void PlayZoomFocus(Vector3 focus, float inTime, float outTime)
    {
        _focus = new FocusPulse { Point = focus, InTime = Mathf.Max(0.01f, inTime), OutTime = Mathf.Max(0.01f, outTime) };
        _hasFocus = true;
    }

    public bool TryGetZoomFocus(out Vector3 focus, out float weight)
    {
        focus = _focus.Point;
        weight = 0f;

        if (!_hasFocus)
            return false;

        FocusPulse p = _focus;
        weight = p.Elapsed < p.InTime
            ? Mathf.SmoothStep(0f, 1f, p.Elapsed / p.InTime)
            : 1f - Mathf.SmoothStep(0f, 1f, (p.Elapsed - p.InTime) / p.OutTime);
        return weight > 0f;
    }

    private void UpdateZoomFocus(float dt)
    {
        if (!_hasFocus)
            return;

        _focus.Elapsed += dt;

        if (_focus.Elapsed >= _focus.InTime + _focus.OutTime)
            _hasFocus = false;
    }

    // 시간 요청, FOV 펀치, 반복 흔들림, 카메라 흔들림 신호를 모두 지우고 시간 배율을 1로 되돌린다 (눈에 보이는 연출은 남긴다)
    public void CancelWorldEffects()
    {
        StopAllCoroutines();
        _timeController.Reset();
        _fovPunches.Clear();
        ClearZoomBlur();
        _hasFocus = false;
        FovOffset = 0f;
        CinemachineImpulseManager.Instance.Clear();
    }

    // 모든 연출을 즉시 끝내고 시간 배율을 1로 되돌린다 (씬 전환, 일시정지 진입 등에서 쓴다)
    public void StopAll()
    {
        // 간격을 두고 터지는 반복 연출(Repeat)도 같이 멈춘다 (씬 전환이나 일시정지 뒤에 여진이 계속 나오지 않게)
        StopAllCoroutines();
        _timeController.Reset();
        _visuals.Clear();
        _fovPunches.Clear();
        ClearZoomBlur();
        _hasFocus = false;
        SustainedShake = 0f;
        _sustainedShakeHold = 0f;
        _hasSuction = false;
        FovOffset = 0f;
    }

    // 지금 진행 중인 FOV 펀치를 현재 크기에서 outTime초에 걸쳐 줄여 없앤다 (더 센 연출이 나오기 전에 이전 FOV를 부드럽게 비운다)
    public void FadeFovPunches(float outTime)
    {
        outTime = Mathf.Max(0.01f, outTime);

        for (int i = 0; i < _fovPunches.Count; i++)
        {
            FovPunch p = _fovPunches[i];

            float weight = p.Elapsed < p.InTime
                ? Mathf.SmoothStep(0f, 1f, p.Elapsed / p.InTime)
                : 1f - Mathf.SmoothStep(0f, 1f, (p.Elapsed - p.InTime) / Mathf.Max(0.0001f, p.OutTime));

            _fovPunches[i] = new FovPunch { Offset = p.Offset * weight, InTime = 0f, OutTime = outTime, Elapsed = 0f };
        }
    }

    private void Update()
    {
        // 시간이 멈춰 있어도 연출은 실제 시간으로 진행해야 한다
        float dt = Time.unscaledDeltaTime;

        Shader.SetGlobalFloat(s_unscaledTimeId, Time.unscaledTime);

        if (!PlayerTime.RewardPaused) _timeController.Update(dt);
        UpdateFov(dt);
        UpdateZoomBlur(dt);
        UpdateZoomFocus(dt);
        UpdateSustainedShake(dt);
        UpdateSuction(dt);
        _visuals.Update(dt);
    }

    // 진행 중인 줌 펄스 중 가장 센 블러 세기를 모션 블러 볼륨 weight로 쓴다
    private void UpdateZoomBlur(float dt)
    {
        if (_blurPulses.Count == 0)
            return;

        float weight = 0f;

        for (int i = _blurPulses.Count - 1; i >= 0; i--)
        {
            BlurPulse p = _blurPulses[i];
            p.Elapsed += dt;

            if (p.Elapsed >= p.InTime + p.Linger)
            {
                _blurPulses.RemoveAt(i);
                continue;
            }

            _blurPulses[i] = p;
            float k = p.Elapsed < p.InTime ? Mathf.SmoothStep(0f, 1f, p.Elapsed / p.InTime) : 1f - (p.Elapsed - p.InTime) / p.Linger;
            weight = Mathf.Max(weight, p.Peak * k);
        }

        ZoomBlurVolume().weight = weight;
    }

    private void ClearZoomBlur()
    {
        _blurPulses.Clear();

        if (_zoomBlurVolume != null)
            _zoomBlurVolume.weight = 0f;
    }

    // URP 카메라 모션 블러만 켠 전역 볼륨. 카메라가 확대되는 움직임(FOV 변화)에 따라 화면이 방사형으로 번진다
    private Volume ZoomBlurVolume()
    {
        if (_zoomBlurVolume != null)
            return _zoomBlurVolume;

        var go = new GameObject("ZoomPulseBlur");
        go.transform.SetParent(transform, false);
        _zoomBlurVolume = go.AddComponent<Volume>();
        _zoomBlurVolume.isGlobal = true;
        _zoomBlurVolume.priority = ZoomBlurPriority;
        _zoomBlurVolume.weight = 0f;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "ZoomPulseBlur";
        MotionBlur motionBlur = profile.Add<MotionBlur>(true);
        motionBlur.mode.Override(MotionBlurMode.CameraOnly);
        motionBlur.quality.Override(MotionBlurQuality.High);
        motionBlur.intensity.Override(1f);
        motionBlur.clamp.Override(0.2f);
        _zoomBlurVolume.sharedProfile = profile;
        return _zoomBlurVolume;
    }

    private void UpdateFov(float dt)
    {
        float sum = 0f;

        for (int i = _fovPunches.Count - 1; i >= 0; i--)
        {
            FovPunch p = _fovPunches[i];
            p.Elapsed += dt;

            float total = p.InTime + p.OutTime;

            if (p.Elapsed >= total)
            {
                _fovPunches.RemoveAt(i);
                continue;
            }

            _fovPunches[i] = p;

            float weight = p.Elapsed < p.InTime
                ? Mathf.SmoothStep(0f, 1f, p.Elapsed / p.InTime)
                : 1f - Mathf.SmoothStep(0f, 1f, (p.Elapsed - p.InTime) / p.OutTime);

            sum += p.Offset * weight;
        }

        FovOffset = sum;
    }
}
