using UnityEngine;
using UnityEngine.UI;

namespace Enemy
{
    /// <summary>
    /// 회피 예고 십자선(화면 공간). 적의 화면 위치를 지나는 가로선·세로선이 가운데에서 화면 끝까지 순간적으로 뻗고,
    /// 교차점에 빛이 맺힌다. 타격 순간(수명 끝)에 맞춰 꺼진다. <see cref="EnemyDodgeCue"/>가 만들고 위치와 수명을 넘긴다.
    /// 선은 같은 반쪽 선(교차점 쪽이 밝고 끝으로 흐려지는 텍스처) 네 개를 90도씩 돌려 놓은 것이다.
    /// 각 반쪽은 교차점에 기준점이 있어 길이(가로 크기)만 늘려 바깥으로 뻗게 한다(굵기와 빛은 그대로다).
    /// 위치는 카메라가 그 프레임의 최종 자세로 움직인 뒤에 구해야 하므로, CinemachineBrain(실행 순서 100)보다 늦게 LateUpdate를 돈다.
    /// 먼저 돌면 이전 프레임 카메라 기준으로 그려져 플레이어나 시점이 움직일 때 한 프레임씩 밀린다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [RequireComponent(typeof(Canvas))]
    public class DodgeCueCrosshair : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _group;
        // 교차점(적의 화면 위치)에 놓는 기준. 전체 화면을 덮는 부모 안에서 위치만 옮긴다
        [SerializeField] private RectTransform _center;
        // 반쪽 선. 순서는 오른(0도), 위(90도), 왼(180도), 아래(270도)이며 모두 기준점이 교차점 쪽 끝(왼쪽 가운데)이다
        [SerializeField] private RectTransform[] _lines = new RectTransform[4];
        [SerializeField] private Graphic _flare;

        [Tooltip("선이 화면 끝까지 뻗는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.01f)] private float _extendTime = 0.12f;
        [Tooltip("처음 번쩍임이 기본 밝기로 돌아오는 시간(초)")]
        [SerializeField, Min(0.01f)] private float _flashTime = 0.2f;
        [Tooltip("수명 끝에서 이만큼(초) 동안 흐려지며 꺼진다")]
        [SerializeField, Min(0f)] private float _fadeTime = 0.06f;
        [Tooltip("번쩍임이 끝난 뒤 선과 교차점 빛의 밝기(0~1). 처음에는 1에서 시작해 이 값으로 내려온다")]
        [SerializeField, Range(0f, 1f)] private float _baseAlpha = 0.8f;
        [Tooltip("다 뻗은 뒤부터 수명 끝(타격 순간)까지 선이 easeOut으로 가늘어져 사라진다(처음에 빠르게, 끝으로 갈수록 천천히). 지수가 클수록 처음에 더 빨리 가늘어진다(3이면 easeOutCubic)")]
        [SerializeField, Min(1f)] private float _thinEaseExponent = 3f;
        [Tooltip("켜면 메인 카메라 화면에 그려 후처리(블룸)를 받는다. 머티리얼 색을 HDR(1 초과)로 두면 선 자체가 빛나 보인다")]
        [SerializeField] private bool _renderThroughCamera = true;
        [Tooltip("선 텍스처에서 교차점~화면 끝 구간에 쓸 가로 범위(0~1). 텍스처 끝의 어두운 부분을 빼야 선이 화면 끝까지 보인다")]
        [SerializeField, Range(0f, 1f)] private float _uvStart = 0.06f;
        [SerializeField, Range(0f, 1f)] private float _uvEnd = 0.45f;

        private Canvas _canvas;
        // 반쪽 선의 원래 굵기(세로 크기). 가늘어질 때 기준으로 쓴다
        private float[] _thickness;
        private RectTransform _root;
        private Transform _follow;
        private Vector3 _offset;
        private float _startTime;
        private float _duration;
        private bool _playing;

        public bool IsPlaying => _playing;

        private void Awake()
        {
            _canvas = GetComponent<Canvas>();
            _root = (RectTransform)_center.parent;
            _thickness = new float[_lines.Length];

            for (int i = 0; i < _lines.Length; i++)
            {
                _thickness[i] = _lines[i] != null ? _lines[i].sizeDelta.y : 0f;

                // 선 길이 방향으로 텍스처의 밝은 구간만 늘여 써서 화면 끝까지 빛이 닿게 한다
                if (_lines[i] != null && _lines[i].TryGetComponent(out RawImage raw))
                    raw.uvRect = new Rect(_uvStart, 0f, Mathf.Max(0.01f, _uvEnd - _uvStart), 1f);
            }

            Hide();
        }

        // follow 위치에서 offset만큼 떨어진 곳을 따라가며 duration초 동안 보인다
        public void Show(Transform follow, Vector3 offset, float duration)
        {
            _follow = follow;
            _offset = offset;
            _startTime = Time.time;
            _duration = Mathf.Max(0.02f, duration);
            _playing = true;

            // 카메라 화면 캔버스는 후처리(블룸)를 받아, HDR 밝기의 선이 스스로 빛나 보인다. 카메라 바로 앞에 그려 몸에 가려지지 않게 한다
            // (카메라가 비어 있으면 Canvas가 오버레이로 동작하므로 모드를 매번 직접 정한다)
            Camera cam = Camera.main;

            if (_renderThroughCamera && cam != null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = cam;
                _canvas.planeDistance = cam.nearClipPlane + 0.05f;
            }

            _canvas.enabled = true;
            LateUpdate();
        }

        public void Hide()
        {
            _playing = false;
            _follow = null;

            if (_canvas != null)
                _canvas.enabled = false;
        }

        private void LateUpdate()
        {
            if (!_playing)
                return;

            float age = Time.time - _startTime;
            Camera cam = Camera.main;

            if (age >= _duration || _follow == null || cam == null)
            {
                Hide();
                return;
            }

            // 카메라 뒤에 있으면 그리지 않는다
            Vector3 screen = cam.WorldToScreenPoint(_follow.position + _offset);
            _group.alpha = screen.z > 0f ? Fade(age) : 0f;

            if (screen.z <= 0f)
                return;

            // 교차점을 화면 좌표에서 부모(전체 화면) 좌표로 비율 환산한다.
            // ScreenPointToLocalPointInRectangle은 캔버스 평면에 광선을 쏘는데, 카메라 화면 캔버스의 평면은 렌더 직전에야
            // 카메라를 따라오므로 카메라가 움직인 이 시점에는 이전 프레임 자리에 있어 크게 어긋난다
            Rect rect = _root.rect;
            Rect pixels = cam.pixelRect;
            Vector2 local = new Vector2(
                rect.xMin + (screen.x - pixels.x) / pixels.width * rect.width,
                rect.yMin + (screen.y - pixels.y) / pixels.height * rect.height);
            _center.anchoredPosition = local;

            // 가운데에서 바깥으로 빠르게 뻗다가 끝에서 느려진다(easeOutCubic). 길이는 그 방향 화면 끝까지다
            float extend = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / _extendTime), 3f);
            float[] toEdge = { rect.xMax - local.x, rect.yMax - local.y, local.x - rect.xMin, local.y - rect.yMin };

            // 뻗는 순간 가장 밝았다가 기본 밝기로 돌아온다
            float flash = 1f - Mathf.Clamp01(age / _flashTime);
            float alpha = Mathf.Lerp(_baseAlpha, 1f, flash);

            // 다 뻗은 뒤부터 타격 순간까지 굵기를 easeOut으로 0까지 줄인다(길이는 화면 끝까지 그대로)
            float thinSpan = Mathf.Max(0.0001f, _duration - _extendTime);
            float thinProgress = Mathf.Clamp01((age - _extendTime) / thinSpan);
            float thin = 1f - Mathf.Pow(1f - thinProgress, _thinEaseExponent);
            float widthScale = 1f - thin;

            for (int i = 0; i < _lines.Length && i < toEdge.Length; i++)
            {
                RectTransform half = _lines[i];

                if (half == null)
                    continue;

                Vector2 size = half.sizeDelta;
                size.x = Mathf.Max(0f, toEdge[i]) * extend;
                size.y = _thickness[i] * widthScale;
                half.sizeDelta = size;
                SetAlpha(half.GetComponent<Graphic>(), alpha);
            }

            SetAlpha(_flare, alpha);
        }

        private float Fade(float age)
        {
            float remaining = _duration - age;
            return _fadeTime > 0f ? Mathf.Clamp01(remaining / _fadeTime) : 1f;
        }

        private static void SetAlpha(Graphic graphic, float alpha)
        {
            if (graphic == null)
                return;

            Color c = graphic.color;
            c.a = alpha;
            graphic.color = c;
        }
    }
}
