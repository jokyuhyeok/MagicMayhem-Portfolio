using System;
using Sirenix.OdinInspector;
using UnityEngine;
using Random = UnityEngine.Random;

// 소리 하나의 설정. 클립을 여러 개 넣으면 재생할 때마다 무작위로 하나를 고른다
[Serializable]
public class SoundEntry
{
    [HideInInspector]
    public SoundKey Key;

    [ShowIf(nameof(IsCustom))]
    [LabelText("이름 (코드에서 부를 이름)")]
    public string Id;

    [ShowIf(nameof(IsCustom))]
    [LabelText("채널")]
    public SoundChannel CustomChannel = SoundChannel.Sfx;

    [HideIf(nameof(IsCustom))]
    [ShowInInspector, ReadOnly, LabelText("재생 시점")]
    private string When => SoundKeys.WhenOf(Key);

    [LabelText("클립 (여러 개면 무작위)")]
    public AudioClip[] Clips = Array.Empty<AudioClip>();

    [FoldoutGroup("음량·속도", expanded: true)]
    [LabelText("음량"), Range(0f, 1f)]
    public float Volume = 1f;

    [FoldoutGroup("음량·속도")]
    [LabelText("음량 무작위 폭"), Range(0f, 0.5f), Tooltip("재생할 때마다 음량을 이만큼까지 무작위로 줄인다")]
    public float VolumeRandom;

    [FoldoutGroup("음량·속도")]
    [LabelText("재생 속도 (피치)"), Range(0.1f, 3f), Tooltip("1 = 원래 속도. 높이면 빨라지고 음도 높아진다")]
    public float Pitch = 1f;

    [FoldoutGroup("음량·속도")]
    [LabelText("속도 무작위 폭"), Range(0f, 0.5f), Tooltip("반복되는 타격음이 덜 똑같이 들리게 ±이만큼 흔든다")]
    public float PitchRandom;

    [FoldoutGroup("타이밍")]
    [LabelText("재생 지연"), SuffixLabel("초", true), Min(0f), Tooltip("이벤트가 일어나고 이만큼 뒤에 재생한다. 타격 순간에 맞출 때 사용")]
    public float Delay;

    [FoldoutGroup("타이밍")]
    [LabelText("앞부분 자르기"), SuffixLabel("초", true), Min(0f), Tooltip("클립 앞쪽 무음·준비 구간을 이만큼 건너뛰고 재생한다")]
    public float StartOffset;

    [FoldoutGroup("타이밍")]
    [LabelText("최대 재생 길이"), SuffixLabel("초 (0 = 끝까지)", true), Min(0f), Tooltip("반복하지 않는 BGM은 이 지점에서 다음 BGM으로 넘어가고, 이 곡은 페이드 아웃 동안 겹쳐 빠진다")]
    public float MaxLength;

    [FoldoutGroup("타이밍")]
    [LabelText("페이드 인"), SuffixLabel("초", true), Min(0f), Tooltip("BGM은 다른 BGM에서 이 곡으로 바뀔 때 커지는 시간 (0 = BGM 전환 시간)")]
    public float FadeIn;

    [FoldoutGroup("타이밍")]
    [LabelText("페이드 아웃"), SuffixLabel("초", true), Min(0f), Tooltip("끝나기 전 이만큼 동안 서서히 줄인다. BGM은 이 곡에서 다른 BGM으로 바뀔 때 줄어드는 시간 (0 = BGM 전환 시간)")]
    public float FadeOut;

    [FoldoutGroup("겹침 제한")]
    [LabelText("최소 재생 간격"), SuffixLabel("초", true), Min(0f), Tooltip("이 시간 안에 다시 요청되면 무시한다. 여러 적을 한 번에 때릴 때 소리가 폭발하지 않게")]
    public float Cooldown = 0.03f;

    [FoldoutGroup("겹침 제한")]
    [LabelText("동시 재생 최대 수"), SuffixLabel("0 = 제한 없음", true), Min(0)]
    public int MaxInstances = 4;

    [FoldoutGroup("겹침 제한")]
    [LabelText("우선순위"), Min(0), Tooltip("재생 칸이 꽉 찼을 때 끊는 순서. 값이 낮은 소리부터 끊고, 높은 소리는 끝까지 남는다 (기본 0). 같으면 가장 오래된 것부터 끊는다")]
    public int Priority;

    [FoldoutGroup("겹침 제한")]
    [LabelText("건너뛸 확률"), Range(0f, 1f), Tooltip("요청될 때 이 확률로 재생하지 않는다 (0 = 항상 재생). 회피 음성처럼 매번 나면 거슬리는 소리에 쓴다")]
    public float SkipChance;

    [FoldoutGroup("기타")]
    [LabelText("반복 재생")]
    public bool Loop;

    [FoldoutGroup("기타")]
    [ShowIf(nameof(ShowLoopRegion))]
    [LabelText("반복 시작"), SuffixLabel("초", true), Min(0f), Tooltip("반복 끝에 닿으면 이 지점으로 이어서 넘어간다. 곡 앞부분(인트로)은 처음 한 번만 나온다. 반복 시작·끝이 모두 0이면 곡 전체를 반복한다")]
    public float LoopStart;

    [FoldoutGroup("기타")]
    [ShowIf(nameof(ShowLoopRegion))]
    [LabelText("반복 끝"), SuffixLabel("초 (0 = 곡 끝)", true), Min(0f)]
    public float LoopEnd;

    [FoldoutGroup("기타")]
    [LabelText("3D 정도"), Range(0f, 1f), Tooltip("0 = 어디서나 같은 크기(2D). 1 = 소리 난 위치에서 멀어질수록 작아짐")]
    public float Spatial;

    [FoldoutGroup("기타")]
    [ShowIf("@Spatial > 0")]
    [LabelText("들리는 최대 거리"), Min(1f)]
    public float MaxDistance = 40f;

    [NonSerialized]
    public float LastPlayTime = -999f;

    public bool IsCustom => Key == SoundKey.None;
    // 곡 전체가 아니라 반복 구간을 돌리는 BGM인가
    public bool HasLoopRegion => Loop && Channel == SoundChannel.Bgm && (LoopStart > 0f || LoopEnd > 0f);
    private bool ShowLoopRegion => Loop && Channel == SoundChannel.Bgm;

    // 클립 길이에 맞춘 반복 구간 (끝이 시작보다 1초 이상 뒤여야 한다)
    public bool TryGetLoopRegion(AudioClip clip, out float start, out float end)
    {
        start = LoopStart;
        end = LoopEnd > 0f ? Mathf.Min(LoopEnd, clip.length) : clip.length;
        return HasLoopRegion && end - start >= 1f;
    }
    public bool HasClip => PickClip() != null;
    public SoundChannel Channel => IsCustom ? CustomChannel : SoundKeys.ChannelOf(Key);

    // 리스트에서 항목 제목으로 쓴다
    public string DisplayName
    {
        get
        {
            string name = IsCustom ? (string.IsNullOrEmpty(Id) ? "(이름 없음)" : Id) : SoundKeys.NameOf(Key);
            return HasClip ? name : $"{name}   — 비어 있음";
        }
    }

    public AudioClip PickClip()
    {
        if (Clips == null || Clips.Length == 0) return null;
        if (Clips.Length == 1) return Clips[0];
        // 비어 있는 칸은 건너뛴다
        int start = Random.Range(0, Clips.Length);
        for (int i = 0; i < Clips.Length; i++)
        {
            var clip = Clips[(start + i) % Clips.Length];
            if (clip != null) return clip;
        }
        return null;
    }

    public float RollVolume() => Volume * (1f - Random.Range(0f, VolumeRandom));
    public float RollPitch() => Mathf.Clamp(Pitch + Random.Range(-PitchRandom, PitchRandom), 0.1f, 3f);

    public static SoundEntry Create(SoundKey key)
    {
        var entry = new SoundEntry { Key = key };
        if (SoundKeys.CategoryOf(key) == SoundCategory.Bgm)
        {
            entry.Loop = true;
            entry.Cooldown = 0f;
            entry.MaxInstances = 1;
        }
        else if (SoundKeys.CategoryOf(key) == SoundCategory.Ui)
        {
            entry.MaxInstances = 2;
        }
        return entry;
    }

    [HorizontalGroup("preview")]
    [Button("▶ 미리 듣기")]
    private void Preview()
    {
        if (Application.isPlaying)
        {
            if (Channel == SoundChannel.Bgm) AudioManager.PlayBgm(this);
            else AudioManager.Play(this);
            return;
        }
#if UNITY_EDITOR
        AudioPreview.Play(this);
#endif
    }

    [HorizontalGroup("preview")]
    [Button("▶ 반복 지점 듣기"), ShowIf(nameof(HasLoopRegion))]
    [Tooltip("반복 끝 4초 전부터 틀어, 반복 시작으로 넘어가는 순간을 들어 본다")]
    private void PreviewLoopPoint()
    {
        if (Application.isPlaying)
        {
            AudioManager.PreviewBgmLoopPoint(this, 4f);
            return;
        }
#if UNITY_EDITOR
        AudioPreview.PlayLoopPoint(this, 4f);
#endif
    }

    [HorizontalGroup("preview")]
    [Button("■ 정지")]
    private void StopPreview()
    {
        if (Application.isPlaying)
        {
            AudioManager.StopAll();
            return;
        }
#if UNITY_EDITOR
        AudioPreview.Stop();
#endif
    }
}

#if UNITY_EDITOR
// 플레이하지 않을 때 인스펙터에서 듣기 위한 숨은 AudioSource (지연·앞부분 자르기·길이·속도·음량 반영, 페이드는 생략)
internal static class AudioPreview
{
    private static AudioSource s_source;
    private static AudioSource s_loop;

    public static void Play(SoundEntry entry)
    {
        var clip = entry.PickClip();
        if (clip == null) return;
        if (s_source == null)
        {
            var go = new GameObject("[AudioPreview]") { hideFlags = HideFlags.HideAndDontSave };
            s_source = go.AddComponent<AudioSource>();
            s_source.playOnAwake = false;
        }
        s_source.Stop();
        s_source.clip = clip;
        s_source.volume = entry.RollVolume();
        s_source.pitch = entry.RollPitch();
        s_source.loop = entry.Loop;
        s_source.spatialBlend = 0f;
        s_source.time = Mathf.Min(entry.StartOffset, Mathf.Max(0f, clip.length - 0.01f));
        double start = AudioSettings.dspTime + 0.05 + entry.Delay;
        s_source.PlayScheduled(start);
        if (entry.MaxLength > 0f) s_source.SetScheduledEndTime(start + entry.MaxLength);
    }

    // 반복 끝 lead초 전부터 틀고, 반복 끝에서 반복 시작으로 넘어가 6초 더 듣는다 (겹침 없이 바로 이음)
    public static void PlayLoopPoint(SoundEntry entry, float lead)
    {
        var clip = entry.PickClip();
        if (clip == null || !entry.TryGetLoopRegion(clip, out float loopStart, out float loopEnd)) return;
        Play(entry);
        if (s_loop == null)
        {
            var go = new GameObject("[AudioPreview Loop]") { hideFlags = HideFlags.HideAndDontSave };
            s_loop = go.AddComponent<AudioSource>();
            s_loop.playOnAwake = false;
        }
        float from = Mathf.Max(0f, loopEnd - lead);
        double start = AudioSettings.dspTime + 0.1;
        double cut = start + (loopEnd - from) / Mathf.Max(0.01f, s_source.pitch);
        s_source.Stop();
        s_source.loop = false;
        s_source.time = from;
        s_source.PlayScheduled(start);
        s_source.SetScheduledEndTime(cut);
        s_loop.Stop();
        s_loop.clip = clip;
        s_loop.volume = s_source.volume;
        s_loop.pitch = s_source.pitch;
        s_loop.loop = false;
        s_loop.spatialBlend = 0f;
        s_loop.time = loopStart;
        s_loop.PlayScheduled(cut);
        s_loop.SetScheduledEndTime(cut + 6.0);
    }

    public static void Stop()
    {
        if (s_source != null) s_source.Stop();
        if (s_loop != null) s_loop.Stop();
    }
}
#endif
