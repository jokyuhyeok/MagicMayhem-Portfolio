using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.SceneManagement;

// 오디오 매니저. 게임 시작 때 Resources/AudioManager.prefab을 자동으로 만들어 씬이 바뀌어도 유지한다 (씬에 둘 필요 없음).
// 프리팹 인스펙터에서 각 슬롯에 클립만 넣으면 AudioEventHooks가 게임 이벤트에 맞춰 재생한다.
//
// 코드에서 직접 부를 때
//   AudioManager.Play(SoundKey.EnemyHit, transform.position);
//   AudioManager.Play("보스포효");                   // 사용자 정의 탭에 추가한 이름
//   AudioManager.PlayBgm(SoundKey.BgmBattle);        // 자동 BGM 대신 직접 지정 (다음 씬 전환까지)
//
// 볼륨 = 슬롯 음량 × 채널 음량(아래 설정 탭) × 설정 창 BGM/효과음 볼륨. 마스터 볼륨은 AudioListener.volume
// 일시정지(ESC) 중에는 효과음이 멈추고, UI 소리는 계속 나고, BGM은 '일시정지 중 BGM 음량'으로 줄어든다
[DefaultExecutionOrder(-50)]
public class AudioManager : MonoBehaviour
{
    private const string PrefabPath = "AudioManager";

    [TabGroup("tabs", "BGM")]
    [ListDrawerSettings(ShowFoldout = true, DraggableItems = false, HideAddButton = true, HideRemoveButton = true, ListElementLabelName = "DisplayName")]
    [LabelText(" ")]
    [SerializeField] private List<SoundEntry> _bgm = new();

    [TabGroup("tabs", "UI")]
    [ListDrawerSettings(ShowFoldout = true, DraggableItems = false, HideAddButton = true, HideRemoveButton = true, ListElementLabelName = "DisplayName")]
    [LabelText(" ")]
    [SerializeField] private List<SoundEntry> _ui = new();

    [TabGroup("tabs", "웨이브")]
    [ListDrawerSettings(ShowFoldout = true, DraggableItems = false, HideAddButton = true, HideRemoveButton = true, ListElementLabelName = "DisplayName")]
    [LabelText(" ")]
    [SerializeField] private List<SoundEntry> _wave = new();

    [TabGroup("tabs", "플레이어")]
    [ListDrawerSettings(ShowFoldout = true, DraggableItems = false, HideAddButton = true, HideRemoveButton = true, ListElementLabelName = "DisplayName")]
    [LabelText(" ")]
    [SerializeField] private List<SoundEntry> _player = new();

    [TabGroup("tabs", "적")]
    [ListDrawerSettings(ShowFoldout = true, DraggableItems = false, HideAddButton = true, HideRemoveButton = true, ListElementLabelName = "DisplayName")]
    [LabelText(" ")]
    [SerializeField] private List<SoundEntry> _enemy = new();

    [TabGroup("tabs", "사용자 정의")]
    [InfoBox("슬롯에 없는 소리를 추가하는 곳. 이름을 정하고 코드에서 AudioManager.Play(\"이름\")으로 재생한다")]
    [ListDrawerSettings(ShowFoldout = true, ListElementLabelName = "DisplayName")]
    [LabelText(" ")]
    [SerializeField] private List<SoundEntry> _custom = new();

    [TabGroup("tabs", "설정")]
    [LabelText("BGM 채널 음량"), Range(0f, 1f)]
    [SerializeField] private float _bgmChannelVolume = 0.8f;

    [TabGroup("tabs", "설정")]
    [LabelText("효과음 채널 음량"), Range(0f, 1f)]
    [SerializeField] private float _sfxChannelVolume = 1f;

    [TabGroup("tabs", "설정")]
    [LabelText("UI 채널 음량"), Range(0f, 1f)]
    [SerializeField] private float _uiChannelVolume = 1f;

    [TabGroup("tabs", "설정")]
    [LabelText("BGM 전환 시간"), SuffixLabel("초", true), Min(0f)]
    [SerializeField] private float _bgmCrossfade = 2.5f;

    [TabGroup("tabs", "설정")]
    [LabelText("반복 지점 겹침"), SuffixLabel("초", true), Range(0f, 0.5f), Tooltip("반복 구간이 있는 BGM이 반복 끝에서 반복 시작으로 넘어갈 때 두 지점을 이만큼 겹쳐 잇는다. 넘어가는 순간의 틱 소리·미세한 차이를 감춘다")]
    [SerializeField] private float _loopCrossfade = 0.1f;

    [TabGroup("tabs", "설정")]
    [LabelText("BGM 이어 듣기"), Tooltip("전투가 끝나 마을 BGM으로 돌아오면 처음부터가 아니라 멈췄던 자리부터 이어서 튼다")]
    [SerializeField] private bool _resumeBgm = true;

    [TabGroup("tabs", "설정")]
    [LabelText("일시정지 중 BGM 음량"), Range(0f, 1f), Tooltip("ESC 일시정지·보상 창이 떠 있는 동안 BGM에 곱한다. 0이면 멈춘 것처럼 조용해진다")]
    [SerializeField] private float _pausedBgmVolume = 0.35f;

    [TabGroup("tabs", "설정")]
    [LabelText("자동 BGM"), Tooltip("씬·웨이브·엔딩에 맞춰 BGM을 바꾼다")]
    [SerializeField] private bool _autoBgm = true;

    [TabGroup("tabs", "설정")]
    [ShowIf(nameof(_autoBgm))]
    [LabelText("씬별 BGM"), Tooltip("여기 없는 씬은 메인 BGM")]
    [SerializeField] private List<SceneBgm> _sceneBgm = new() { new SceneBgm { Scene = "Title", Bgm = SoundKey.BgmTitle } };

    [TabGroup("tabs", "설정")]
    [LabelText("효과음 동시 재생 수"), Range(8, 64), Tooltip("넘으면 가장 오래된 효과음을 끊는다")]
    [SerializeField] private int _voiceCount = 32;

    [Serializable]
    private class SceneBgm
    {
        [HorizontalGroup, HideLabel]
        public string Scene;

        [HorizontalGroup, HideLabel]
        public SoundKey Bgm = SoundKey.BgmMain;
    }

    private class Voice
    {
        public AudioSource Source;
        public SoundEntry Entry;
        public bool Active;
        public bool Started;
        public float DelayLeft;
        public float Age;
        public float BaseVolume;
        public float StopFade = -1f; // 0 이상이면 이 시간에 걸쳐 끄는 중
        public float StopFadeTotal;
        public Transform Follow;
        public float StartedAt;
    }

    // BGM 한 줄. 반복 구간을 정확한 시각에 이어 붙이려고 소스 두 개를 번갈아 쓴다 (지금 소리 나는 쪽 = Active)
    private class BgmTrack
    {
        public readonly AudioSource[] Sources = new AudioSource[2];
        public int Active;
        public AudioSource Source => Sources[Active];
        // 지금 소스가 SegmentPos 지점을 재생한(할) 오디오 시각. 재생 위치와 반복 지점을 이것으로 계산한다
        public double SegmentDsp;
        public float SegmentPos;
        // 반복 시작으로 넘어가도록 예약한 오디오 시각 (예약 전이면 -1)
        public double SwitchDsp = -1;
        public SoundEntry Entry;
        public float Fade; // 0~1
        public float Target;
        public float Speed = 1f; // 초당 Fade 변화량
        public bool EqualPower = true; // false면 무음에서 천천히 커지는 곡선

        public float Position(double now) => SegmentPos + (float)(Math.Max(0.0, now - SegmentDsp) * Source.pitch);

        public void Stop()
        {
            foreach (var s in Sources) s.Stop();
            SwitchDsp = -1;
        }
    }

    private static AudioManager s_instance;

    private readonly Dictionary<SoundKey, SoundEntry> _byKey = new();
    private readonly Dictionary<string, SoundEntry> _byId = new();
    private readonly List<Voice> _voices = new();
    private BgmTrack _bgmA;
    private BgmTrack _bgmB;
    private BgmTrack _bgmCurrent;
    private bool _manualBgm;
    private bool _inBattle;
    private BossBgmStage _bossStage;

    public static AudioManager Instance => s_instance;
    public static SoundKey CurrentBgm => s_instance != null && s_instance._bgmCurrent?.Entry != null ? s_instance._bgmCurrent.Entry.Key : SoundKey.None;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoCreate()
    {
        if (s_instance != null) return;
        var prefab = Resources.Load<AudioManager>(PrefabPath);
        if (prefab == null) return;
        Instantiate(prefab).name = "AudioManager";
    }

    // ---------- 정적 API ----------

    public static void Play(SoundKey key, Vector3? position = null)
    {
        if (s_instance == null || !s_instance._byKey.TryGetValue(key, out var entry)) return;
        if (entry.Channel == SoundChannel.Bgm) { PlayBgm(key); return; }
        s_instance.PlayInternal(entry, position, null);
    }

    // key 슬롯이 비어 있으면 fallback을 재생한다
    public static void PlayOr(SoundKey key, SoundKey fallback)
    {
        Play(HasSound(key) ? key : fallback);
    }

    public static void Play(SoundKey key, Transform follow)
    {
        if (s_instance == null || !s_instance._byKey.TryGetValue(key, out var entry)) return;
        s_instance.PlayInternal(entry, follow != null ? follow.position : null, follow);
    }

    public static void Play(string id, Vector3? position = null)
    {
        if (s_instance == null || string.IsNullOrEmpty(id)) return;
        if (!s_instance._byId.TryGetValue(id, out var entry))
        {
            Debug.LogWarning($"[AudioManager] 사용자 정의 소리를 찾을 수 없습니다: {id}");
            return;
        }
        if (entry.Channel == SoundChannel.Bgm) { PlayBgm(entry); return; }
        s_instance.PlayInternal(entry, position, null);
    }

    public static void Play(SoundEntry entry, Vector3? position = null)
    {
        if (s_instance != null && entry != null) s_instance.PlayInternal(entry, position, null);
    }

    // 건너뛸 확률과 최소 재생 간격을 무시하고 반드시 재생한다 (이 소리가 꼭 들려야 하는 순간용)
    public static void PlayAlways(SoundKey key, Vector3? position = null)
    {
        if (s_instance == null || !s_instance._byKey.TryGetValue(key, out var entry)) return;
        s_instance.PlayInternal(entry, position, null, true);
    }

    // key 슬롯의 소리가 지금 재생 중(재생 지연 중 포함)인가
    public static bool IsPlaying(SoundKey key)
    {
        if (s_instance == null || !s_instance._byKey.TryGetValue(key, out var entry)) return false;

        foreach (var v in s_instance._voices)
        {
            if (v.Active && v.Entry == entry) return true;
        }

        return false;
    }

    // 반복 재생 소리 등을 끈다
    public static void Stop(SoundKey key, float fade = 0.1f)
    {
        if (s_instance == null || !s_instance._byKey.TryGetValue(key, out var entry)) return;
        s_instance.StopEntry(entry, fade);
    }

    public static void Stop(string id, float fade = 0.1f)
    {
        if (s_instance == null || id == null || !s_instance._byId.TryGetValue(id, out var entry)) return;
        s_instance.StopEntry(entry, fade);
    }

    public static void StopAll()
    {
        if (s_instance == null) return;
        foreach (var v in s_instance._voices) s_instance.Release(v);
        s_instance.SetBgm(null, 0.2f);
    }

    // 자동 BGM 대신 직접 지정한다. 다음 씬이 열리면 다시 자동으로 돌아간다
    public static void PlayBgm(SoundKey key, float fade = -1f)
    {
        if (s_instance == null) return;
        s_instance._byKey.TryGetValue(key, out var entry);
        PlayBgm(entry, fade);
    }

    public static void PlayBgm(SoundEntry entry, float fade = -1f)
    {
        if (s_instance == null) return;
        s_instance._manualBgm = true;
        s_instance.SetBgm(entry, fade);
    }

    public static void StopBgm(float fade = -1f)
    {
        if (s_instance == null) return;
        s_instance._manualBgm = true;
        s_instance.SetBgm(null, fade);
    }

    // 반복 지점 확인용: 반복 끝 lead초 전부터 튼다 (자동 BGM은 다음 씬까지 멈춘다)
    public static void PreviewBgmLoopPoint(SoundEntry entry, float lead)
    {
        if (s_instance == null || entry == null || !entry.HasClip) return;
        var clip = entry.PickClip();
        if (!entry.TryGetLoopRegion(clip, out _, out float loopEnd)) return;
        s_instance._manualBgm = true;
        s_instance.SetBgm(entry, 0.3f, Mathf.Max(0f, loopEnd - lead), clip);
    }

    // 자동 BGM으로 되돌린다
    public static void ResumeAutoBgm()
    {
        if (s_instance != null) s_instance._manualBgm = false;
    }

    internal static void SetBattle(bool inBattle)
    {
        if (s_instance != null) s_instance._inBattle = inBattle;
    }

    // 보스전 진행 단계. 자동 BGM이 전투 BGM보다 먼저 본다
    internal static BossBgmStage BossStage => s_instance != null ? s_instance._bossStage : BossBgmStage.None;

    internal static void SetBossStage(BossBgmStage stage)
    {
        if (s_instance == null) return;
        s_instance._bossStage = stage;
        // 보스전 밖으로 나가면 다음 보스전은 도입부부터, 각 곡은 처음부터 다시 튼다
        if (stage is BossBgmStage.None or BossBgmStage.Approach or BossBgmStage.Intro)
        {
            s_instance._bossPreludeDone = false;
            foreach (var key in new[] { SoundKey.BgmBossIntro, SoundKey.BgmBossPrelude, SoundKey.BgmBossPhase1, SoundKey.BgmBossPhase2, SoundKey.BgmBossPhase3 })
                if (s_instance._byKey.TryGetValue(key, out var e)) s_instance._bgmResume.Remove(e);
        }
    }

    public static bool HasSound(SoundKey key) => s_instance != null && s_instance._byKey.TryGetValue(key, out var e) && e.HasClip;

    // ---------- 수명 ----------

    private void Awake()
    {
        if (s_instance != null && s_instance != this)
        {
            Destroy(gameObject);
            return;
        }
        s_instance = this;
        DontDestroyOnLoad(gameObject);

        SyncSlots();
        BuildLookup();

        for (int i = 0; i < _voiceCount; i++)
            _voices.Add(new Voice { Source = CreateSource($"Voice {i}") });
        _bgmA = new BgmTrack();
        _bgmB = new BgmTrack();
        for (int i = 0; i < 2; i++)
        {
            _bgmA.Sources[i] = CreateSource($"BGM A{i + 1}");
            _bgmB.Sources[i] = CreateSource($"BGM B{i + 1}");
        }
        foreach (var t in new[] { _bgmA, _bgmB })
            foreach (var s in t.Sources)
            {
                s.ignoreListenerPause = true;
                s.priority = 0;
            }

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (s_instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        s_instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        _manualBgm = false;
        _inBattle = false;
        _bossStage = BossBgmStage.None;
        _bossPreludeDone = false;
        // 이전 씬에서 반복 재생하던 효과음은 끊는다 (한 번만 나는 소리와 UI 소리는 끝까지 재생)
        foreach (var v in _voices)
            if (v.Active && v.Entry.Channel == SoundChannel.Sfx && v.Entry.Loop) Release(v);
    }

    private AudioSource CreateSource(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.dopplerLevel = 0f;
        src.rolloffMode = AudioRolloffMode.Linear;
        return src;
    }

    private void BuildLookup()
    {
        _byKey.Clear();
        _byId.Clear();
        foreach (var list in AllSlotLists())
            foreach (var e in list)
                if (e != null && e.Key != SoundKey.None) _byKey[e.Key] = e;
        foreach (var e in _custom)
            if (e != null && !string.IsNullOrEmpty(e.Id)) _byId[e.Id] = e;
    }

    private IEnumerable<List<SoundEntry>> AllSlotLists()
    {
        yield return _bgm;
        yield return _ui;
        yield return _wave;
        yield return _player;
        yield return _enemy;
    }

    private List<SoundEntry> ListOf(SoundCategory category) => category switch
    {
        SoundCategory.Bgm => _bgm,
        SoundCategory.Ui => _ui,
        SoundCategory.Wave => _wave,
        SoundCategory.Player => _player,
        _ => _enemy,
    };

    // SoundKey에 있는 모든 슬롯이 인스펙터에 보이도록 맞춘다 (없는 슬롯 추가, 사라진 슬롯 제거, 순서 정렬)
    private bool SyncSlots()
    {
        bool changed = false;
        foreach (SoundCategory category in Enum.GetValues(typeof(SoundCategory)))
        {
            var list = ListOf(category);
            int before = list.Count;
            list.RemoveAll(e => e == null || e.Key == SoundKey.None || !Enum.IsDefined(typeof(SoundKey), e.Key) || SoundKeys.CategoryOf(e.Key) != category);
            var seen = new HashSet<SoundKey>();
            list.RemoveAll(e => !seen.Add(e.Key));
            foreach (SoundKey key in Enum.GetValues(typeof(SoundKey)))
            {
                if (key == SoundKey.None || SoundKeys.CategoryOf(key) != category || seen.Contains(key)) continue;
                list.Add(SoundEntry.Create(key));
                changed = true;
            }
            changed |= before != list.Count;
            list.Sort((a, b) => ((int)a.Key).CompareTo((int)b.Key));
        }
        foreach (var e in _custom)
            if (e != null) e.Key = SoundKey.None;
        return changed;
    }

    private void OnValidate()
    {
        SyncSlots();
        if (Application.isPlaying && s_instance == this) BuildLookup();
    }

    // ---------- 효과음 ----------

    private void PlayInternal(SoundEntry entry, Vector3? position, Transform follow, bool force = false)
    {
        var clip = entry.PickClip();
        if (clip == null) return;

        float now = Time.unscaledTime;
        if (!force)
        {
            if (entry.Cooldown > 0f && now - entry.LastPlayTime < entry.Cooldown) return;
            // 건너뛴 요청은 재생한 것으로 치지 않아 최소 재생 간격이 늘어나지 않는다
            if (entry.SkipChance > 0f && UnityEngine.Random.value < entry.SkipChance) return;
        }
        entry.LastPlayTime = now;

        if (entry.MaxInstances > 0)
        {
            int count = 0;
            Voice oldest = null;
            foreach (var v in _voices)
            {
                if (!v.Active || v.Entry != entry) continue;
                count++;
                if (oldest == null || v.StartedAt < oldest.StartedAt) oldest = v;
            }
            if (count >= entry.MaxInstances && oldest != null) Release(oldest);
        }

        var voice = GetFreeVoice();
        var src = voice.Source;
        src.clip = clip;
        src.pitch = entry.RollPitch();
        src.loop = entry.Loop;
        src.spatialBlend = entry.Spatial;
        src.maxDistance = entry.MaxDistance;
        src.minDistance = Mathf.Min(2f, entry.MaxDistance * 0.5f);
        src.ignoreListenerPause = entry.Channel == SoundChannel.Ui;
        src.transform.position = position ?? transform.position;

        voice.Entry = entry;
        voice.Active = true;
        voice.Started = false;
        voice.DelayLeft = entry.Delay;
        voice.Age = 0f;
        voice.BaseVolume = entry.RollVolume();
        voice.StopFade = -1f;
        voice.Follow = follow;
        voice.StartedAt = now;
        src.volume = 0f;

        if (voice.DelayLeft <= 0f) StartVoice(voice);
    }

    private Voice GetFreeVoice()
    {
        // 빈 자리가 없으면 우선순위가 가장 낮은 효과음을, 같으면 가장 오래된 것을 끊는다. 반복 재생과 UI 소리는 같은 우선순위 안에서 되도록 남긴다
        Voice victim = null;
        foreach (var v in _voices)
        {
            if (!v.Active) return v;
            if (victim == null || IsBetterVictim(v, victim)) victim = v;
        }
        Release(victim);
        return victim;
    }

    private static bool IsBetterVictim(Voice a, Voice b)
    {
        if (a.Entry.Priority != b.Entry.Priority) return a.Entry.Priority < b.Entry.Priority;
        bool keepA = a.Entry.Loop || a.Entry.Channel == SoundChannel.Ui;
        bool keepB = b.Entry.Loop || b.Entry.Channel == SoundChannel.Ui;
        if (keepA != keepB) return !keepA;
        return a.StartedAt < b.StartedAt;
    }

    private static void StartVoice(Voice v)
    {
        var src = v.Source;
        src.time = Mathf.Min(v.Entry.StartOffset, Mathf.Max(0f, src.clip.length - 0.01f));
        src.Play();
        v.Started = true;
    }

    private void StopEntry(SoundEntry entry, float fade)
    {
        foreach (var v in _voices)
        {
            if (!v.Active || v.Entry != entry) continue;
            if (fade <= 0f || !v.Started) Release(v);
            else { v.StopFade = fade; v.StopFadeTotal = fade; }
        }
    }

    private void Release(Voice v)
    {
        if (v == null) return;
        v.Source.Stop();
        v.Source.clip = null;
        v.Active = false;
        v.Entry = null;
        v.Follow = null;
    }

    private float ChannelVolume(SoundChannel channel) => channel switch
    {
        SoundChannel.Bgm => _bgmChannelVolume * GameSettings.BgmVolume,
        SoundChannel.Ui => _uiChannelVolume * GameSettings.SfxVolume,
        _ => _sfxChannelVolume * GameSettings.SfxVolume,
    };

    private void Update()
    {
        float unscaled = Time.unscaledDeltaTime;
        float scaled = Time.deltaTime;
        bool listenerPaused = AudioListener.pause;

        foreach (var v in _voices)
        {
            if (!v.Active) continue;
            var entry = v.Entry;
            bool isUi = entry.Channel == SoundChannel.Ui;
            bool frozen = listenerPaused && !isUi;

            if (!v.Started)
            {
                // 효과음 지연은 게임 시간 기준 (일시정지·히트스톱과 함께 멈춤), UI는 실제 시간
                v.DelayLeft -= isUi ? unscaled : scaled;
                if (v.DelayLeft > 0f) continue;
                StartVoice(v);
            }

            if (frozen) continue;
            if (!v.Source.isPlaying)
            {
                Release(v);
                continue;
            }

            v.Age += unscaled;
            if (v.Follow != null) v.Source.transform.position = v.Follow.position;

            float fade = 1f;
            if (entry.FadeIn > 0f) fade = Mathf.Min(fade, v.Age / entry.FadeIn);

            float remaining = float.MaxValue;
            if (entry.MaxLength > 0f) remaining = entry.MaxLength - v.Age;
            else if (!entry.Loop) remaining = (v.Source.clip.length - v.Source.time) / Mathf.Max(0.01f, Mathf.Abs(v.Source.pitch));
            if (remaining <= 0f)
            {
                Release(v);
                continue;
            }
            if (entry.FadeOut > 0f) fade = Mathf.Min(fade, remaining / entry.FadeOut);

            if (v.StopFade >= 0f)
            {
                v.StopFade -= unscaled;
                if (v.StopFade <= 0f)
                {
                    Release(v);
                    continue;
                }
                fade = Mathf.Min(fade, v.StopFade / v.StopFadeTotal);
            }

            v.Source.volume = v.BaseVolume * Mathf.Clamp01(fade) * ChannelVolume(entry.Channel);
        }

        if (_autoBgm && !_manualBgm)
        {
            // 반복하지 않는 BGM(보스 등장 등)이 끝까지 나왔으면, 상황이 바뀔 때까지 다시 틀지 않는다
            var desired = DesiredBgm();
            if (desired != _bgmEnded) _bgmEnded = null;
            SetBgm(desired == _bgmEnded ? null : desired, -1f);
        }
        UpdateBgm(unscaled);
    }

    // ---------- BGM ----------

    private SoundEntry DesiredBgm()
    {
        if (EndingView.IsShowing && TryGetFilled(SoundKey.BgmEnding, out var ending)) return ending;
        if (_bossStage != BossBgmStage.None && TryGetBossBgm(out var boss)) return boss;
        if (_inBattle && TryGetFilled(SoundKey.BgmBattle, out var battle)) return battle;

        string scene = SceneManager.GetActiveScene().name;
        SoundKey key = SoundKey.BgmMain;
        foreach (var s in _sceneBgm)
        {
            if (s != null && string.Equals(s.Scene, scene, StringComparison.OrdinalIgnoreCase))
            {
                key = s.Bgm;
                break;
            }
        }
        return TryGetFilled(key, out var entry) ? entry : null;
    }

    private bool TryGetFilled(SoundKey key, out SoundEntry entry) => _byKey.TryGetValue(key, out entry) && entry.HasClip;

    // 보스전 단계에 맞는 BGM. 보스전 BGM 슬롯이 모두 비어 있으면 false (평소 규칙을 따른다). true인데 null이면 BGM을 끈다
    // 비어 있는 페이즈는 앞 페이즈 BGM을 이어 쓴다
    private bool TryGetBossBgm(out SoundEntry entry)
    {
        entry = null;
        if (!HasSound(SoundKey.BgmBossIntro) && !HasSound(SoundKey.BgmBossPrelude) && !HasSound(SoundKey.BgmBossPhase1) && !HasSound(SoundKey.BgmBossPhase2) && !HasSound(SoundKey.BgmBossPhase3))
            return false;
        switch (_bossStage)
        {
            case BossBgmStage.Intro:
                TryGetFilled(SoundKey.BgmBossIntro, out entry);
                break;
            case BossBgmStage.Phase3:
                if (TryGetFilled(SoundKey.BgmBossPhase3, out entry)) break;
                goto case BossBgmStage.Phase2;
            case BossBgmStage.Phase2:
                if (TryGetFilled(SoundKey.BgmBossPhase2, out entry)) break;
                goto case BossBgmStage.Phase1;
            case BossBgmStage.Phase1:
                // 도입부를 한 번 튼 뒤 1페이즈 BGM으로 넘어간다
                if (!_bossPreludeDone && TryGetFilled(SoundKey.BgmBossPrelude, out entry)) break;
                TryGetFilled(SoundKey.BgmBossPhase1, out entry);
                break;
        }
        if (entry != null && !entry.HasClip) entry = null;
        return true;
    }

    // startAt이 0 이상이면 그 위치부터 다시 튼다 (같은 곡이 나오는 중이어도)
    private void SetBgm(SoundEntry entry, float fade, float startAt = -1f, AudioClip clip = null)
    {
        if (entry != null && !entry.HasClip) entry = null;
        if (startAt < 0f && _bgmCurrent != null && _bgmCurrent.Entry == entry && (entry == null || _bgmCurrent.Target > 0f)) return;
        if (_bgmCurrent == null && entry == null) return;

        // 전환 시간을 따로 주지 않으면, 나가는 BGM은 그 슬롯의 페이드 아웃, 들어오는 BGM은 페이드 인 시간을 쓴다 (0이면 BGM 전환 시간)
        float fadeOut = fade >= 0f ? fade : _bgmCurrent?.Entry != null && _bgmCurrent.Entry.FadeOut > 0f ? _bgmCurrent.Entry.FadeOut : _bgmCrossfade;
        float fadeIn = fade >= 0f ? fade : entry != null && entry.FadeIn > 0f ? entry.FadeIn : _bgmCrossfade;
        if (_bgmCurrent != null)
        {
            _bgmCurrent.Target = 0f;
            _bgmCurrent.Speed = FadeSpeed(fadeOut);
            _bgmCurrent.EqualPower = true;
            // 나중에 같은 BGM으로 돌아오면 이 자리부터 잇는다 (페이드아웃이 끝나는 지점쯤)
            if (_bgmCurrent.Entry != null && _bgmCurrent.Source.clip != null)
            {
                float pos = _bgmCurrent.Position(AudioSettings.dspTime) + fadeOut;
                _bgmResume[_bgmCurrent.Entry] = WrapPosition(_bgmCurrent.Entry, _bgmCurrent.Source.clip, pos);
            }
        }
        if (entry == null)
        {
            _bgmCurrent = null;
            return;
        }

        // BGM을 끈 뒤(페이드아웃 중)에 새 곡을 틀 때는, 아직 줄어드는 트랙을 끊지 않도록 비어 있거나 더 작은 트랙을 쓴다
        BgmTrack next;
        if (_bgmCurrent != null) next = _bgmCurrent == _bgmA ? _bgmB : _bgmA;
        else if (_bgmA.Entry == null) next = _bgmA;
        else if (_bgmB.Entry == null) next = _bgmB;
        else next = _bgmA.Fade <= _bgmB.Fade ? _bgmA : _bgmB;
        next.Stop();
        next.Entry = entry;
        if (clip == null) clip = entry.PickClip();
        foreach (var s in next.Sources)
        {
            s.clip = clip;
            s.pitch = entry.Pitch;
            s.spatialBlend = 0f;
            s.volume = 0f;
            // 반복 구간이 있으면 직접 이어 붙이므로 소스 자체 반복은 끈다
            s.loop = entry.Loop && !entry.HasLoopRegion;
        }
        float start = entry.StartOffset;
        if (_resumeBgm && entry.Loop && _bgmResume.TryGetValue(entry, out float resume)) start = resume;
        if (startAt >= 0f) start = startAt;
        start = Mathf.Min(WrapPosition(entry, clip, start), Mathf.Max(0f, clip.length - 0.01f));
        next.Source.time = start;
        next.Fade = fadeIn <= 0f ? 1f : 0f;
        next.Target = 1f;
        next.Speed = FadeSpeed(fadeIn);
        // 다른 곡이 들리는 중이면 겹쳐 바꾸는 동일 파워 곡선, 무음에서 시작하면 처음엔 천천히 커지는 곡선
        var other = next == _bgmA ? _bgmB : _bgmA;
        next.EqualPower = other.Entry != null && other.Fade > 0.05f;
        // 재생 위치를 오디오 시각으로 계산할 수 있게 조금 뒤 시각에 맞춰 시작한다
        double at = AudioSettings.dspTime + 0.05;
        next.Source.PlayScheduled(at);
        next.SegmentDsp = at;
        next.SegmentPos = start;
        _bgmCurrent = next;
    }

    // 반복 구간이 있으면 반복 끝을 넘은 위치를 반복 구간 안으로, 아니면 곡 길이 안으로 접는다
    private static float WrapPosition(SoundEntry entry, AudioClip clip, float pos)
    {
        if (entry.TryGetLoopRegion(clip, out float loopStart, out float loopEnd))
            return pos < loopEnd ? pos : loopStart + (pos - loopStart) % (loopEnd - loopStart);
        return entry.Loop ? pos % clip.length : pos;
    }

    // 반복 끝에 닿기 조금 전에, 쉬는 소스를 반복 시작 위치에서 정확한 시각에 시작하도록 예약하고 지금 소스는 그때 끝나게 한다.
    // 두 소스는 반복 지점을 가운데 두고 _loopCrossfade 동안 겹친다. 넘어간 뒤에는 쉬던 소스가 지금 소스가 된다
    private void UpdateLoopRegion(BgmTrack t, double now)
    {
        var clip = t.Source.clip;
        if (clip == null || !t.Entry.TryGetLoopRegion(clip, out float loopStart, out float loopEnd)) return;
        double half = _loopCrossfade * 0.5;
        float pitch = Mathf.Max(0.01f, t.Source.pitch);

        if (t.SwitchDsp < 0)
        {
            double switchAt = t.SegmentDsp + (loopEnd - t.SegmentPos) / pitch;
            if (switchAt - now > 2.0) return;
            // 늦게 알아챈 경우(멈춤 등)에는 가능한 빨리 넘어간다
            if (switchAt - half < now + 0.02) switchAt = now + 0.02 + half;
            var other = t.Sources[1 - t.Active];
            other.Stop();
            other.volume = 0f;
            other.time = Mathf.Max(0f, (float)(loopStart - half * pitch));
            other.PlayScheduled(switchAt - half);
            t.Source.SetScheduledEndTime(switchAt + half);
            t.SwitchDsp = switchAt;
        }
        else if (now >= t.SwitchDsp + half)
        {
            t.Active = 1 - t.Active;
            t.SegmentDsp = t.SwitchDsp - half;
            t.SegmentPos = Mathf.Max(0f, (float)(loopStart - half * pitch));
            t.SwitchDsp = -1;
        }
    }

    private SoundEntry _bgmEnded;
    private bool _bossPreludeDone;

    // 반복하지 않는 BGM이 끝났거나 넘어갈 지점(최대 재생 길이)에 닿았다
    private void OnBgmFinished(SoundEntry entry)
    {
        _bgmEnded = entry;
        if (entry.Key == SoundKey.BgmBossPrelude) _bossPreludeDone = true;
    }

    private static float FadeSpeed(float seconds) => seconds <= 0f ? 1000f : 1f / seconds;
    // BGM별로 마지막에 멈춘 재생 위치 (전투 → 마을로 돌아올 때 이어 듣기)
    private readonly Dictionary<SoundEntry, float> _bgmResume = new();

    private void UpdateBgm(float dt)
    {
        bool paused = GamePause.IsPaused || PlayerTime.RewardPaused;
        float pauseMul = paused ? _pausedBgmVolume : 1f;
        double now = AudioSettings.dspTime;
        foreach (var t in new[] { _bgmA, _bgmB })
        {
            if (t.Entry == null) continue;
            t.Fade = Mathf.MoveTowards(t.Fade, t.Target, dt * t.Speed);
            if (t.Target <= 0f && t.Fade <= 0f)
            {
                t.Stop();
                t.Entry = null;
                continue;
            }
            if (t.Entry.HasLoopRegion) UpdateLoopRegion(t, now);
            // 반복하지 않는 BGM이 넘어갈 지점에 닿으면, 소리는 그대로 둔 채 다음 BGM을 부른다 (다음 BGM이 들어오는 동안 페이드 아웃으로 겹쳐 빠진다)
            if (_bgmCurrent == t && !t.Entry.Loop && t.Entry.MaxLength > 0f && t.Entry != _bgmEnded
                && t.Position(now) >= t.Entry.StartOffset + t.Entry.MaxLength)
                OnBgmFinished(t.Entry);
            // 반복하지 않는 BGM은 끝나면 정리 (예약한 시작 시각 직후는 아직 재생 전일 수 있어 건너뛴다)
            if (now > t.SegmentDsp + 0.1 && !t.Sources[0].isPlaying && !t.Sources[1].isPlaying)
            {
                if (_bgmCurrent == t) OnBgmFinished(t.Entry);
                t.Entry = null;
                if (_bgmCurrent == t) _bgmCurrent = null;
                continue;
            }
            // 같은 시간에 한쪽은 줄고 한쪽은 커질 때 가운데서 소리가 꺼지는 느낌이 없도록 동일 파워 곡선을 쓴다
            // 무음에서 커질 때는 동일 파워 곡선이 초반에 너무 빨리 커져 갑작스럽게 들리므로 제곱 곡선을 쓴다
            float curve = t.EqualPower ? Mathf.Sin(t.Fade * Mathf.PI * 0.5f) : t.Fade * t.Fade;
            float volume = t.Entry.Volume * curve * pauseMul * ChannelVolume(SoundChannel.Bgm);
            // 반복 지점에서 겹치는 동안 지금 소스는 줄고 다음 소스는 커진다
            float active = 1f, incoming = 0f;
            if (t.SwitchDsp >= 0 && _loopCrossfade > 0f)
            {
                float p = Mathf.Clamp01((float)((now - (t.SwitchDsp - _loopCrossfade * 0.5)) / _loopCrossfade));
                active = Mathf.Cos(p * Mathf.PI * 0.5f);
                incoming = Mathf.Sin(p * Mathf.PI * 0.5f);
            }
            t.Source.volume = volume * active;
            t.Sources[1 - t.Active].volume = volume * incoming;
        }
    }

#if UNITY_EDITOR
    [TabGroup("tabs", "설정")]
    [PropertySpace(10)]
    [ShowInInspector, ReadOnly, LabelText("채워진 슬롯")]
    private string FilledSummary
    {
        get
        {
            int total = 0, filled = 0;
            foreach (var list in AllSlotLists())
                foreach (var e in list)
                {
                    total++;
                    if (e.HasClip) filled++;
                }
            return $"{filled} / {total}";
        }
    }
#endif
}

// 보스전 BGM 단계 (AudioEventHooks가 보스 연출·페이즈에 맞춰 바꾼다)
public enum BossBgmStage
{
    None,
    Approach, // 결계와 상호작용한 뒤 (BGM 끔)
    Intro,    // 등장 연출 (어둠이 퍼진 뒤)
    Phase1,
    Phase2,   // 2페이즈 전환 연출부터
    Phase3,   // 최종 전환 연출부터
    Defeat,   // 보스 처치 뒤 어두운 기운이 걷힐 때까지 (BGM 끔)
}
