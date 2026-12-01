using UnityEngine;
using UnityEngine.Audio;

// 설정 값 저장·적용. PlayerPrefs에 저장하고 게임 시작 때 자동으로 적용한다.
//
// 볼륨
//   마스터 = AudioListener.volume (믹서 없이도 동작)
//   BGM / SFX = AudioManager가 자기 AudioSource 음량에 곱한다. (선택) Resources/GameAudioMixer.mixer가 있으면 그 믹서의 노출 파라미터 "BgmVolume", "SfxVolume"(dB)에도 반영
//               믹서는 AudioManager를 거치지 않는 소리(예: GameFeel 효과음)까지 묶고 싶을 때만 필요하다
// 마우스 감도 = PlayerALook, PlayerBLook이 마우스 입력에 곱한다
public static class GameSettings
{
    private const string KeyMaster = "settings.masterVolume";
    private const string KeyBgm = "settings.bgmVolume";
    private const string KeySfx = "settings.sfxVolume";
    private const string KeySensitivity = "settings.mouseSensitivity";
    private const string KeyQuality = "settings.quality";
    private const string KeyFullscreen = "settings.fullscreen";
    private const string KeyResolutionW = "settings.resolutionWidth";
    private const string KeyResolutionH = "settings.resolutionHeight";
    private const string KeyVSync = "settings.vsync";

    public const float MinSensitivity = 0.1f;
    public const float MaxSensitivity = 3f;

    public static float MasterVolume { get; private set; } = 1f;
    public static float BgmVolume { get; private set; } = 1f;
    public static float SfxVolume { get; private set; } = 1f;
    public static float MouseSensitivity { get; private set; } = 1f;
    public static bool VSync { get; private set; } = true;

    private static AudioMixer s_mixer;
    private static bool s_mixerLoaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void LoadAndApply()
    {
        MasterVolume = PlayerPrefs.GetFloat(KeyMaster, 1f);
        BgmVolume = PlayerPrefs.GetFloat(KeyBgm, 1f);
        SfxVolume = PlayerPrefs.GetFloat(KeySfx, 1f);
        MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(KeySensitivity, 1f), MinSensitivity, MaxSensitivity);
        VSync = PlayerPrefs.GetInt(KeyVSync, 1) == 1;

        ApplyVolumes();
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        if (PlayerPrefs.HasKey(KeyQuality))
            QualitySettings.SetQualityLevel(Mathf.Clamp(PlayerPrefs.GetInt(KeyQuality), 0, QualitySettings.names.Length - 1), true);
#if !UNITY_EDITOR
        if (PlayerPrefs.HasKey(KeyResolutionW))
        {
            bool full = PlayerPrefs.GetInt(KeyFullscreen, 1) == 1;
            Screen.SetResolution(PlayerPrefs.GetInt(KeyResolutionW), PlayerPrefs.GetInt(KeyResolutionH),
                full ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
#endif
    }

    public static void SetMasterVolume(float value) { MasterVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(KeyMaster, MasterVolume); ApplyVolumes(); }
    public static void SetBgmVolume(float value) { BgmVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(KeyBgm, BgmVolume); ApplyVolumes(); }
    public static void SetSfxVolume(float value) { SfxVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(KeySfx, SfxVolume); ApplyVolumes(); }

    public static void SetMouseSensitivity(float value)
    {
        MouseSensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        PlayerPrefs.SetFloat(KeySensitivity, MouseSensitivity);
    }

    public static void SetQuality(int level)
    {
        level = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
        QualitySettings.SetQualityLevel(level, true);
        QualitySettings.vSyncCount = VSync ? 1 : 0; // 품질 단계를 바꾸면 vSync가 그 단계 값으로 돌아가므로 다시 적용
        PlayerPrefs.SetInt(KeyQuality, level);
    }

    public static void SetVSync(bool on)
    {
        VSync = on;
        QualitySettings.vSyncCount = on ? 1 : 0;
        PlayerPrefs.SetInt(KeyVSync, on ? 1 : 0);
    }

    public static void SetFullscreen(bool on)
    {
        Screen.fullScreenMode = on ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        PlayerPrefs.SetInt(KeyFullscreen, on ? 1 : 0);
    }

    public static void SetResolution(int width, int height)
    {
        Screen.SetResolution(width, height, Screen.fullScreenMode);
        PlayerPrefs.SetInt(KeyResolutionW, width);
        PlayerPrefs.SetInt(KeyResolutionH, height);
    }

    public static void ResetToDefaults()
    {
        SetMasterVolume(1f);
        SetBgmVolume(1f);
        SetSfxVolume(1f);
        SetMouseSensitivity(1f);
        SetVSync(true);
    }

    public static void Save() => PlayerPrefs.Save();

    private static void ApplyVolumes()
    {
        AudioListener.volume = MasterVolume;
        if (!s_mixerLoaded)
        {
            s_mixer = Resources.Load<AudioMixer>("GameAudioMixer");
            s_mixerLoaded = true;
        }
        if (s_mixer == null) return;
        s_mixer.SetFloat("BgmVolume", ToDecibel(BgmVolume));
        s_mixer.SetFloat("SfxVolume", ToDecibel(SfxVolume));
    }

    private static float ToDecibel(float linear) => linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
}
