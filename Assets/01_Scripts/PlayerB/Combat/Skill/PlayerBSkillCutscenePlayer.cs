using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

// 컷씬 재생 도우미 (R): 화면을 덮고 영상을 틀고, 그동안 게임 시간을 멈춘다 (PlayerBSkill이 new로 만들어 들고 있는다)
// 시간: GameFeel.HoldTime(0)으로 월드와 B를 멈춘다. 영상과 진행은 실제 시간으로 센다
// 화면: 맨 위에 그려지는 캔버스 + 검은 바탕 + 영상(RawImage). 처음 쓸 때 한 번 만들고 다시 쓴다
// 순서: 시작 → (영상이 아직 준비되지 않았으면 기다림) → 영상 → 섬광으로 끊고 게임 화면 + 피해(DamageTime) → 섬광이 사라지면 끝
//       영상과 게임 화면을 겹치지 않는다 (11/26: 반투명 겹치기는 두 화면이 어긋나 보여 어색했다)
// 영상이 화면을 덮으면 Covered를 알린다 (스킬이 그 사이 카메라를 영상 끝 구도로 옮겨 둔다)
// 미리 불러오기: 게임을 시작할 때와 컷씬이 끝날 때 영상을 미리 준비해 둔다 (누르는 순간 검은 화면이 깜빡이지 않게)
// 소리: 영상 속 소리는 끈다 (효과음은 게임 쪽에서 따로 낸다)
public class PlayerBSkillCutscenePlayer
{
    private const int TimePriority = 1000; // 다른 시간 연출보다 항상 이긴다
    private const int SortingOrder = 1000; // HUD보다 위
    private const float FirstFrameWait = 0.1f; // 영상 첫 장면을 기다리는 최대 시간(초). 넘으면 검은 바탕이라도 덮는다

    private GameObject _root;       // 영상 재생기를 들고 있는 오브젝트 (늘 켜 둔다. 꺼져 있으면 미리 불러오기가 안 된다)
    private Canvas _canvas;         // 화면을 덮는 캔버스 (꺼 두었다가 영상 첫 장면이 나오면 켠다)
    private RawImage _image;        // 영상이 그려지는 곳
    private Image _background;      // 영상 뒤 바탕 (영상이 끝나면 섬광 색으로 바뀐다)
    private CanvasGroup _group;     // 화면 전체 진하기 (섬광이 사라질 때 옅게)
    private VideoPlayer _video;
    private RenderTexture _texture;

    private PlayerBSkillCutsceneData _data;
    private bool _screenStarted;    // 영상(또는 검은 화면)을 틀었나
    private float _elapsed;         // 영상을 튼 뒤 흐른 시간
    private float _duration;
    private int _timeHold;
    private bool _flashing;         // 영상이 끝나고 섬광이 사라지는 중인가
    private float _flashElapsed;    // 섬광이 시작된 뒤 흐른 시간

    public bool IsPlaying { get; private set; }

    // 영상이 끝나 게임 화면으로 넘어온 순간 한 번 (스킬이 앞쪽 피해를 낸다)
    public event Action DamageTime;

    // 영상(또는 검은 화면)이 게임 화면을 덮었을 때 한 번 (이때부터 카메라를 옮겨도 보이지 않는다)
    public event Action Covered;

    // 게임을 시작할 때 한 번: 화면을 만들고 영상을 미리 불러 둔다
    public void Preload(PlayerBSkillCutsceneData data)
    {
        _data = data;

        if (data.Video == null) return;

        CreateScreen();
        PrepareVideo();
    }

    // 컷씬을 시작한다
    public void Begin(PlayerBSkillCutsceneData data)
    {
        _data = data;
        _screenStarted = false;
        _elapsed = 0f;
        _flashing = false;
        IsPlaying = true;

        CreateScreen();
        _canvas.enabled = false; // 영상 첫 장면이 나올 때까지는 게임 화면을 보여 준다

        _timeHold = GameFeel.HoldTime(0f, TimePriority);

        // 미리 불러 두지 못했으면 지금이라도 불러 둔다 (준비되면 Tick에서 튼다)
        PrepareVideo();

        if (IsVideoReady()) StartScreen();
    }

    // 매 프레임 (실제 시간). 끝나면 true
    public bool Tick(float unscaledDeltaTime)
    {
        if (!IsPlaying) return true;

        // 4. 섬광이 사라지는 중: 다 사라지면 끝
        if (_flashing) return TickFlash(unscaledDeltaTime);

        // 1. 영상이 아직 준비되지 않았으면 준비될 때까지 기다린다
        if (!_screenStarted)
        {
            if (!IsVideoReady()) return false;

            StartScreen();
            return false;
        }

        _elapsed += unscaledDeltaTime;

        // 2. 영상 첫 장면이 그려지면 화면을 덮는다 (그 전에 덮으면 검은 화면이 깜빡인다)
        //    첫 장면이 늦게 나와도 FirstFrameWait가 지나면 덮는다 (게임 화면이 멈춘 채로 보이지 않게)
        if (!_canvas.enabled && (IsFirstFrameShown() || _elapsed >= FirstFrameWait)) Cover();

        if (_elapsed < _duration) return false;

        // 3. 영상 끝: 섬광으로 끊고 게임 화면으로 넘어오자마자 피해
        StartFlash();
        DamageTime?.Invoke();

        if (_flashing) return false;

        Stop();
        return true;
    }

    // 끝나거나 끊겼을 때: 화면을 끄고 시간을 되돌린다. 다음 번을 위해 영상을 다시 불러 둔다
    public void Stop()
    {
        if (!IsPlaying) return;

        IsPlaying = false;
        _flashing = false;

        if (_canvas != null)
        {
            _canvas.enabled = false;
            ResetScreen();
        }

        if (_video != null)
        {
            _video.Stop();
            ClearTexture(); // 다음 번에 지난 마지막 장면이 비치지 않게
            PrepareVideo();
        }

        ReleaseTime();
    }

    // 멈춰 둔 게임 시간을 되돌린다 (섬광에서 이미 풀었으면 다시 풀지 않는다)
    private void ReleaseTime()
    {
        if (_timeHold != 0) GameFeel.ReleaseTime(_timeHold, 0f);

        _timeHold = 0;
    }

    // B가 사라질 때 (컴포넌트 OnDestroy)
    public void Destroy()
    {
        Stop();

        if (_root != null) Object.Destroy(_root);
        if (_texture != null) _texture.Release();
    }

    // ---------------- 내부 처리 ---------------------------------------------------------

    // 영상(없으면 검은 화면)을 튼다
    private void StartScreen()
    {
        _screenStarted = true;
        _elapsed = 0f;

        if (_data.Video != null)
        {
            // 끝의 멈춘 장면은 잘라 낸다 (너무 많이 잘라도 최소 0.1초는 튼다)
            _duration = Mathf.Max(0.1f, (float)_data.Video.length - _data.EndTrim);
            _image.enabled = true;
            // 영상 소리는 AudioListener를 거치지 않으므로 설정 창의 볼륨을 직접 곱한다
            _video.SetDirectAudioVolume(0, _data.Volume * GameSettings.MasterVolume * GameSettings.SfxVolume);
            _video.Play();
        }
        else
        {
            _duration = _data.PlaceholderTime;
            _image.enabled = false; // 검은 바탕만
            Cover();
        }
    }

    // 화면을 덮고 알린다
    private void Cover()
    {
        _group.alpha = 1f;
        _canvas.enabled = true;
        Covered?.Invoke();
    }

    // 영상을 미리 불러 둔다 (이미 불러 두었으면 그대로)
    private void PrepareVideo()
    {
        if (_data == null || _data.Video == null || _video == null) return;

        if (_video.clip != _data.Video) _video.clip = _data.Video;
        if (!_video.isPrepared) _video.Prepare();
    }

    // 영상을 틀 수 있나 (영상이 없으면 검은 화면이라 늘 된다)
    private bool IsVideoReady()
    {
        if (_data.Video == null) return true;

        return _video.isPrepared;
    }

    // 영상 첫 장면이 화면에 그려졌나 (영상이 없으면 이미 덮었다)
    private bool IsFirstFrameShown()
    {
        if (_data.Video == null) return true;

        return _video.isPlaying && _video.frame >= 0;
    }

    private void ClearTexture()
    {
        RenderTexture before = RenderTexture.active;
        RenderTexture.active = _texture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = before;
    }

    // 영상 끝: 영상을 끄고 화면을 섬광 색 한 장으로 덮은 뒤, 게임 시간을 다시 흘린다 (섬광 너머로 게임 화면이 드러난다)
    private void StartFlash()
    {
        ReleaseTime();

        if (_data.FlashTime <= 0f) return;

        _image.enabled = false;
        _background.color = _data.FlashColor;
        _group.alpha = 1f;
        _canvas.enabled = true;
        _flashing = true;
        _flashElapsed = 0f;
    }

    // 섬광을 FlashTime 동안 빠르게(처음에 많이) 사라지게 한다. 다 사라지면 끝
    private bool TickFlash(float unscaledDeltaTime)
    {
        _flashElapsed += unscaledDeltaTime;
        float t = Mathf.Clamp01(_flashElapsed / _data.FlashTime);
        _group.alpha = (1f - t) * (1f - t);

        if (t < 1f) return false;

        Stop();
        return true;
    }

    // 화면을 처음 상태로 (진하게, 검은 바탕 + 영상)
    private void ResetScreen()
    {
        _group.alpha = 1f;
        _background.color = Color.black;
        _image.enabled = _data != null && _data.Video != null;
    }

    // 화면 가득 검은 바탕 + 영상 칸. 영상은 RenderTexture에 그려 RawImage로 보여 준다
    private void CreateScreen()
    {
        if (_root != null) return;

        _root = new GameObject("PlayerB_Cutscene");
        Object.DontDestroyOnLoad(_root);

        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = SortingOrder;
        _canvas.enabled = false;
        _group = _root.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;

        GameObject background = new GameObject("Background");
        background.transform.SetParent(_root.transform, false);
        _background = background.AddComponent<Image>();
        _background.color = Color.black;
        Stretch(_background.rectTransform);

        GameObject screen = new GameObject("Video");
        screen.transform.SetParent(_root.transform, false);
        _image = screen.AddComponent<RawImage>();
        Stretch(_image.rectTransform);

        _texture = new RenderTexture(1920, 1080, 0);
        _image.texture = _texture;

        _video = _root.AddComponent<VideoPlayer>();
        _video.playOnAwake = false;
        _video.isLooping = false;
        _video.waitForFirstFrame = true;
        _video.renderMode = VideoRenderMode.RenderTexture;
        _video.targetTexture = _texture;
        _video.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime; // 멈춘 게임 시간과 상관없이 재생
        _video.audioOutputMode = VideoAudioOutputMode.Direct;         // 영상 속 소리(컷씬 효과음)를 그대로 낸다
        _video.controlledAudioTrackCount = 1;
        _video.EnableAudioTrack(0, true);

        ClearTexture();
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
