using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 일시정지 메뉴가 열릴 때 지금 게임 화면을 한 장 찍어 흐리게 만든 뒤 메뉴 뒤에 깐다.
    // 게임은 멈춰 있으므로 한 번만 찍으면 된다. 찍는 한 프레임 동안은 메뉴를 숨겨 메뉴가 같이 찍히지 않게 한다.
    // 일시정지 메뉴 화면(PauseMenu)에 두고, _display에는 그 맨 앞 자식(가장 뒤에 그려지는) RawImage를 넣는다.
    [RequireComponent(typeof(CanvasGroup))]
    public class PauseBackgroundBlur : MonoBehaviour
    {
        [SerializeField] private RawImage _display;
        [SerializeField] private Shader _blurShader; // Hidden/UI/PauseBlur

        [Header("블러")]
        [Tooltip("화면을 몇 분의 1 크기로 줄여서 흐리게 할지. 클수록 더 흐리고 가볍다.")]
        [SerializeField, Range(1, 8)] private int _downsample = 4;

        [Tooltip("흐리게 하는 횟수. 많을수록 넓게 번진다.")]
        [SerializeField, Range(1, 8)] private int _iterations = 4;

        [Tooltip("흐린 화면에 곱할 색. 어둡게 하면 캐릭터와 메뉴가 더 잘 보인다.")]
        [SerializeField] private Color _tint = new Color(0.7f, 0.68f, 0.78f, 1f);

        private CanvasGroup _group;
        private Material _material;
        private RenderTexture _result;
        private Coroutine _routine;

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();

            if (_blurShader != null && _blurShader.isSupported)
            {
                _material = new Material(_blurShader) { hideFlags = HideFlags.HideAndDontSave };
            }
        }

        private void OnEnable()
        {
            if (_display == null)
            {
                return;
            }

            _display.enabled = false;
            _routine = StartCoroutine(Capture());
        }

        private void OnDisable()
        {
            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }

            _group.alpha = 1f;
            ReleaseResult();
        }

        private void OnDestroy()
        {
            if (_material != null)
            {
                Destroy(_material);
            }
        }

        private IEnumerator Capture()
        {
            // 메뉴를 숨긴 채로 이번 프레임이 다 그려지기를 기다렸다가 찍는다
            _group.alpha = 0f;

            yield return new WaitForEndOfFrame();

            int width = Screen.width;
            int height = Screen.height;
            RenderTexture screen = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);

            ReleaseResult();
            _result = Blur(screen, width, height);
            RenderTexture.ReleaseTemporary(screen);

            _display.texture = _result;
            _display.color = _tint;
            // 화면 캡처는 그래픽 API에 따라 위아래가 뒤집혀 들어온다
            _display.uvRect = SystemInfo.graphicsUVStartsAtTop ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
            _display.enabled = true;

            _group.alpha = 1f;
            _routine = null;
        }

        private RenderTexture Blur(RenderTexture source, int width, int height)
        {
            int w = Mathf.Max(1, width / _downsample);
            int h = Mathf.Max(1, height / _downsample);
            RenderTexture a = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            Graphics.Blit(source, a);

            if (_material == null)
            {
                return a; // 셰이더가 없으면 줄였다 늘린 것만으로 살짝 흐리게 둔다
            }

            RenderTexture b = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            b.filterMode = FilterMode.Bilinear;

            for (int i = 0; i < _iterations; i++)
            {
                _material.SetFloat("_Offset", i);
                Graphics.Blit(a, b, _material);
                _material.SetFloat("_Offset", i + 0.5f);
                Graphics.Blit(b, a, _material);
            }

            RenderTexture.ReleaseTemporary(b);

            return a;
        }

        private void ReleaseResult()
        {
            if (_display != null && _display.texture == _result)
            {
                _display.texture = null;
            }

            if (_result != null)
            {
                _result.Release();
                Destroy(_result);
                _result = null;
            }
        }
    }
}
