using UnityEngine;
using UnityEngine.UI;

// 전멸 후 체크포인트로 돌아갈 때 표시하는 화면.
// CheckpointManager가 넘기는 암전 진행도에 맞춰 배경, 제목, 안내 문구를 순서대로 표시한다.
// 씬에 따로 두지 않아도 된다. 처음 필요할 때 Resources/DeathScreen 프리팹을 불러와 만든다.
public class DeathScreenView : MonoBehaviour
{
    private const string ResourcePath = "DeathScreen";

    [SerializeField] private Canvas _canvas;
    [SerializeField] private Image _backdrop;
    [SerializeField] private Image _vignette;
    [SerializeField, Range(0f, 1f)] private float _backdropOpacity = 0.84f;
    [SerializeField, Range(0f, 1f)] private float _vignetteOpacity = 0.55f;
    [SerializeField] private CanvasGroup _content;
    [SerializeField] private CanvasGroup _subtitle;
    [SerializeField, Range(0f, 0.95f)] private float _contentStart = 0.32f;
    [SerializeField, Range(0f, 0.95f)] private float _subtitleStart = 0.52f;
    [SerializeField, Min(0f)] private float _contentRise = 12f;

    private static DeathScreenView s_instance;

    // 사망 화면이 조금이라도 보이는 중이면 true. 이 동안은 커서를 잠그고 일시정지를 열지 않는다
    public static bool IsShowing => s_instance != null && s_instance._amount > 0f;

    private float _amount;
    private RectTransform _contentRect;
    private Vector2 _contentPosition;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => s_instance = null;

    public static DeathScreenView Get()
    {
        if (s_instance != null) return s_instance;

        DeathScreenView prefab = Resources.Load<DeathScreenView>(ResourcePath);
        if (prefab == null)
        {
            Debug.LogWarning($"[DeathScreenView] Resources/{ResourcePath} 프리팹이 없습니다. 검은 화면만 표시됩니다.");
            return null;
        }

        s_instance = Instantiate(prefab);
        s_instance.name = prefab.name;
        return s_instance;
    }

    private void Awake()
    {
        if (s_instance != null && s_instance != this)
        {
            Destroy(gameObject);
            return;
        }

        s_instance = this;
        if (_content)
        {
            _contentRect = _content.transform as RectTransform;
            if (_contentRect) _contentPosition = _contentRect.anchoredPosition;
        }

        SetAmount(0f);
    }

    private void OnDestroy()
    {
        if (s_instance == this) s_instance = null;
    }

    // amount는 글자와 배경의 등장, checkpointCover는 위치를 바꾸는 동안의 추가 암전을 제어한다.
    public void SetAmount(float amount, float checkpointCover = 0f)
    {
        _amount = Mathf.Clamp01(amount);

        if (_canvas) _canvas.enabled = _amount > 0f;

        float fade = Mathf.SmoothStep(0f, 1f, _amount);
        float cover = Mathf.SmoothStep(0f, 1f, checkpointCover) * _amount;
        if (_backdrop) SetAlpha(_backdrop, Mathf.Lerp(_backdropOpacity * fade, 1f, cover));
        if (_vignette) SetAlpha(_vignette, _vignetteOpacity * fade);

        float content = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_contentStart, 1f, _amount));
        if (_content) _content.alpha = content;
        if (_contentRect) _contentRect.anchoredPosition = _contentPosition - Vector2.up * (_contentRise * (1f - content));

        float subtitleStart = Mathf.Max(_contentStart, _subtitleStart);
        if (_subtitle) _subtitle.alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(subtitleStart, 1f, _amount));
    }

    private static void SetAlpha(Graphic graphic, float alpha)
    {
        Color color = graphic.color;
        color.a = alpha;
        graphic.color = color;
    }
}
