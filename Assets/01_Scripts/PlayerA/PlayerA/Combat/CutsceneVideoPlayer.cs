using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

// 컷신 영상을 화면 맨 위에 전체 화면으로 재생하는 오버레이. 처음 부를 때 스스로 만들어지고 장면이 바뀌어도 남는다.
// 게임 시간(Time.timeScale)과 상관없이 영상 자체 속도로 재생된다. 영상이 끝나면 오버레이가 꺼진다.
// 요청하면 영상이 재생되는 동안 게임을 멈춘다 (보상 선택창과 같은 방식: Time.timeScale 0 + PlayerTime.RewardPaused).
// 영상이 오류로 안 나오거나 끝 이벤트가 안 와도 영상 길이를 넘기면 스스로 풀어서 게임이 영원히 멈추지 않는다.
public class CutsceneVideoPlayer : MonoBehaviour
{
    private const int SortingOrder = 5000;   // 다른 UI보다 위
    private const float FlashSeconds = 0.08f; // 영상이 끝난 뒤 하얀 화면이 사라지는 시간

    private static CutsceneVideoPlayer s_instance;

    private VideoPlayer _player;
    private RawImage _image;
    private CanvasGroup _group;
    private AspectRatioFitter _fitter;
    private RenderTexture _texture;
    private GameObject _backdropObject;
    private Image _flash;       // 영상이 끝나면 하얗게 덮었다가 걷히는 화면
    private float _flashAlpha;
    private bool _flashing;
    private bool _endFlash = true;

    private float _fadeSeconds;
    private float _alphaTarget;
    private bool _playing;

    private bool _pausing;          // 이 영상이 게임을 멈춰 둔 상태인지
    private float _previousScale;   // 멈추기 전 시간 배율
    private float _pauseElapsed;    // 멈춘 뒤 지난 실제 시간(초)
    private float _pauseLimit;      // 이 시간(초)을 넘기면 강제로 푼다 (영상 길이 + 여유)
    private bool _pausePending;     // 게임을 멈추기 전에 영상 뒤에서 먼저 흐르는 중인지
    private float _pauseDelay;      // 멈추기까지 남은 실제 시간(초)
    private float _clipLength;

    // 영상을 재생한다. 이미 재생 중이면 새 영상으로 바꾼다
    // opacity는 영상 전체의 불투명도(1이면 완전 불투명, 낮추면 뒤의 게임 화면이 비친다). backdrop이 false면 검은 배경을 깔지 않는다
    // endFlash가 false면 영상이 끝날 때 하얀 번쩍임 없이 바로 꺼진다
    public static void Play(VideoClip clip, float fadeSeconds, float volume, bool pauseGame = false, float pauseDelay = 0f, float opacity = 1f, bool backdrop = true, bool endFlash = true)
    {
        if (clip == null)
            return;

        GetInstance().Begin(clip, fadeSeconds, volume, pauseGame, pauseDelay, opacity, backdrop, endFlash);
    }

    // 영상을 바로 끈다 (재생 중이 아니면 아무 일도 없다)
    public static void Stop()
    {
        if (s_instance != null)
            s_instance.End(true);
    }

    public static bool IsPlaying => s_instance != null && s_instance._playing;

    // 영상이 지금 게임을 멈춰 두고 있는지 (실제 시간으로 흐르는 연출, 예: 스킬 카메라가 같이 멈추는 데 쓴다)
    public static bool IsPausingGame => s_instance != null && s_instance._pausing;

    private static CutsceneVideoPlayer GetInstance()
    {
        if (s_instance != null)
            return s_instance;

        GameObject root = new GameObject("CutsceneVideoPlayer");
        DontDestroyOnLoad(root);
        s_instance = root.AddComponent<CutsceneVideoPlayer>();
        s_instance.Build();
        return s_instance;
    }

    private void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        _group = gameObject.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        // 검은 배경 (영상 비율이 화면과 달라도 여백이 비치지 않게)
        GameObject backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        backdrop.transform.SetParent(transform, false);
        _backdropObject = backdrop;
        Image backdropImage = backdrop.GetComponent<Image>();
        backdropImage.color = Color.black;
        backdropImage.raycastTarget = false;
        Stretch(backdrop.GetComponent<RectTransform>());

        GameObject video = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        video.transform.SetParent(transform, false);
        _image = video.GetComponent<RawImage>();
        _image.raycastTarget = false;
        _fitter = video.GetComponent<AspectRatioFitter>();
        _fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        Stretch(video.GetComponent<RectTransform>());

        GameObject flash = new GameObject("Flash", typeof(RectTransform), typeof(Image));
        flash.transform.SetParent(transform, false);
        _flash = flash.GetComponent<Image>();
        _flash.color = new Color(1f, 1f, 1f, 0f);
        _flash.raycastTarget = false;
        Stretch(flash.GetComponent<RectTransform>());

        _player = gameObject.AddComponent<VideoPlayer>();
        _player.playOnAwake = false;
        _player.isLooping = false;
        _player.renderMode = VideoRenderMode.RenderTexture;
        _player.audioOutputMode = VideoAudioOutputMode.Direct;
        _player.loopPointReached += OnFinished;
        _player.errorReceived += OnError;

        gameObject.SetActive(false);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void Begin(VideoClip clip, float fadeSeconds, float volume, bool pauseGame, float pauseDelay, float opacity, bool backdrop, bool endFlash)
    {
        _endFlash = endFlash;
        EndPause();
        _pausePending = false;
        ReleaseTexture();

        _fadeSeconds = Mathf.Max(0f, fadeSeconds);
        _texture = new RenderTexture((int)clip.width, (int)clip.height, 0, RenderTextureFormat.ARGB32);
        _texture.Create();

        _image.texture = _texture;
        _fitter.aspectRatio = clip.height > 0 ? (float)clip.width / clip.height : 16f / 9f;

        gameObject.SetActive(true);
        _flashing = false;
        _flashAlpha = 0f;
        _flash.color = new Color(1f, 1f, 1f, 0f);
        _backdropObject.SetActive(backdrop);
        _image.enabled = true;
        float target = Mathf.Clamp01(opacity);
        _group.alpha = _fadeSeconds > 0f ? 0f : target;
        _alphaTarget = target;

        _player.Stop();
        _player.clip = clip;
        _player.targetTexture = _texture;

        for (ushort track = 0; track < clip.audioTrackCount; track++)
            _player.SetDirectAudioVolume(track, Mathf.Clamp01(volume));

        _player.Play();
        _playing = true;

        if (pauseGame)
        {
            _clipLength = (float)clip.length;

            if (pauseDelay > 0f)
            {
                _pausePending = true;
                _pauseDelay = pauseDelay;
            }
            else
            {
                BeginPause(_clipLength);
            }
        }
    }

    // 게임을 멈춘다. 이미 다른 곳(보상 선택창)이 멈춰 두었으면 건드리지 않는다
    private void BeginPause(float clipLength)
    {
        if (PlayerTime.RewardPaused)
            return;

        _previousScale = Time.timeScale;
        PlayerTime.RewardPaused = true;
        Time.timeScale = 0f;

        _pausing = true;
        _pauseElapsed = 0f;
        _pauseLimit = Mathf.Max(0f, clipLength) + 2f;
    }

    // 이 영상이 멈춘 게임을 푼다 (멈춘 적이 없으면 아무 일도 없다)
    private void EndPause()
    {
        if (!_pausing)
            return;

        _pausing = false;
        PlayerTime.RewardPaused = false;
        // 멈추기 전 배율(히트스톱/슬로우 값일 수 있다)을 그대로 되돌리면 그 요청이 끝난 뒤에도 느린 채로 남는다.
        // 아직 남은 시간 요청은 GameFeelRunner가 다음 프레임에 다시 적용하므로 여기서는 1로 돌린다
        Time.timeScale = 1f;
    }

    private void OnError(VideoPlayer source, string message)
    {
        Debug.LogWarning($"컷신 영상을 재생하지 못해 끕니다: {message}", this);
        End(true);
    }

    private void OnFinished(VideoPlayer source)
    {
        End(false);
    }

    // 끝내기. immediate가 아니면 영상이 바로 하얀 화면으로 바뀌었다가 서서히 걷힌다
    private void End(bool immediate)
    {
        if (!_playing)
            return;

        _playing = false;
        _pausePending = false;
        _player.Stop();
        EndPause();

        if (immediate || !_endFlash)
        {
            Hide();
            return;
        }

        _backdropObject.SetActive(false);
        _image.enabled = false;
        _group.alpha = 1f;
        _alphaTarget = 1f;
        _flashing = true;
        _flashAlpha = 1f;
        _flash.color = Color.white;
    }

    private void Update()
    {
        // 영상 뒤에서 게임이 먼저 흐르다가 정해진 시간이 지나면 멈춘다
        if (_pausePending && _playing)
        {
            _pauseDelay -= Time.unscaledDeltaTime;

            if (_pauseDelay <= 0f)
            {
                _pausePending = false;
                BeginPause(_clipLength);
            }
        }

        if (_pausing && _playing)
        {
            _pauseElapsed += Time.unscaledDeltaTime;

            if (_pauseElapsed > _pauseLimit)
            {
                Debug.LogWarning("컷신 영상이 길이를 넘겨도 끝나지 않아 강제로 끄고 게임을 다시 진행합니다.", this);
                End(true);
            }
        }

        if (_flashing)
        {
            _flashAlpha = Mathf.MoveTowards(_flashAlpha, 0f, Time.unscaledDeltaTime / FlashSeconds);
            _flash.color = new Color(1f, 1f, 1f, _flashAlpha);

            if (_flashAlpha <= 0f)
                Hide();

            return;
        }

        if (_fadeSeconds > 0f)
            _group.alpha = Mathf.MoveTowards(_group.alpha, _alphaTarget, Time.unscaledDeltaTime / _fadeSeconds);
        else
            _group.alpha = _alphaTarget;

        if (!_playing && _group.alpha <= 0f)
            Hide();
    }

    private void Hide()
    {
        _flashing = false;
        _flashAlpha = 0f;
        _group.alpha = 0f;
        _image.texture = null;
        ReleaseTexture();
        gameObject.SetActive(false);
    }

    private void ReleaseTexture()
    {
        if (_texture == null)
            return;

        _player.targetTexture = null;
        _texture.Release();
        Destroy(_texture);
        _texture = null;
    }

    private void OnDisable()
    {
        EndPause();
    }

    private void OnDestroy()
    {
        EndPause();

        if (s_instance == this)
            s_instance = null;

        ReleaseTexture();
    }
}
