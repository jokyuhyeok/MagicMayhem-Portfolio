using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 조작 중인 캐릭터(PlayerA·B 공통)가 노리는 대상 위에 화면 UI로 락온 표식을 띄운다. 두 겹이다.
    //   자동 락온: 안쪽 표식만 (작은 노란 원 + 그 둘레의 반투명 검은 원). PlayerA는 공격이 자동으로 잡은 락온, PlayerB는 공격 중 자동 조준 대상
    //   하드 락온: 안쪽 표식 + 바깥 노란 링. 휠 클릭으로 직접 잡은 락온 (A는 IsManualLock, B는 휠 고정)
    // 노란 원과 바깥 링은 HDR 가산 머티리얼로 그리고, 캔버스를 메인 카메라 화면에 둬서 블룸을 받아 스스로 빛나 보이게 한다
    // (회피 예고 십자선과 같은 방식. 검은 원은 가산으로는 보이지 않으므로 기본 UI 머티리얼로 그린다).
    // 안쪽 표식은 나타날 때 크게 시작해 빠르게 제자리로 줄어들고, 바깥 링은 하드 락온이 걸릴 때 크게 시작해
    // easeOutBack으로 줄어든다(살짝 더 작아졌다가 제자리로 돌아온다).
    // 화면 위에 그려 몸·벽에 가리지 않고, 대상이 카메라 뒤에 있으면 숨긴다.
    // 위치는 카메라가 그 프레임의 최종 자세로 움직인 뒤(CinemachineBrain 실행 순서 100 이후)에 구한다.
    // 그림은 Resources/LockOnMarker 프리팹에 연결해 두고, 락온이 처음 걸릴 때 Ensure로 하나 만든다.
    [DefaultExecutionOrder(200)]
    public class LockOnMarkerView : MonoBehaviour
    {
        private const string PrefabPath = "LockOnMarker";

        [Header("Textures")]
        [SerializeField] private Texture _innerTexture;     // 안쪽 원 (작은 노란 원과 그 뒤 검은 원이 같이 쓴다)
        [SerializeField] private Texture _ringTexture;      // 바깥 얇은 링
        [Tooltip("노란 원과 바깥 링에 쓰는 HDR 가산 머티리얼. 블룸을 받아 빛나 보인다. 비워 두면 기본 UI로 그린다")]
        [SerializeField] private Material _emissiveMaterial;

        [Header("Size (px, 1920x1080 기준)")]
        [SerializeField, Min(2f)] private float _innerDotSize = 10f;
        [SerializeField, Min(4f)] private float _innerBackSize = 22f;
        [SerializeField, Min(8f)] private float _ringSize = 40f;

        [Header("Color")]
        [SerializeField] private Color _innerDotColor = new Color(0.93f, 0.68f, 0.2f, 1f);
        [SerializeField] private Color _innerBackColor = new Color(0f, 0f, 0f, 0.5f);
        [SerializeField] private Color _ringColor = new Color(0.9f, 0.66f, 0.22f, 0.85f);

        [Header("Animation (실제 시간 기준)")]
        [Tooltip("안쪽 표식이 나타날 때 이 배율에서 1로 줄어든다")]
        [SerializeField, Min(1f)] private float _innerAppearScale = 1.8f;
        [SerializeField, Min(0.01f)] private float _innerAppearTime = 0.12f;
        [Tooltip("하드 락온이 걸릴 때 바깥 링이 이 배율에서 1로 줄어든다")]
        [SerializeField, Min(1f)] private float _ringAppearScale = 2.2f;
        [SerializeField, Min(0.01f)] private float _ringAppearTime = 0.3f;
        [Tooltip("easeOutBack의 넘침 정도. 클수록 1보다 더 작아졌다가 돌아온다")]
        [SerializeField, Min(0f)] private float _ringOvershoot = 1.70158f;

        private static LockOnMarkerView s_instance;

        private Canvas _canvas;
        private RectTransform _root;
        private RectTransform _outer;
        private RectTransform _inner;
        private RawImage _innerBack;
        private RawImage _innerDot;
        private RawImage _ring;
        private PartyManager _party;
        private Transform _body;        // 마지막으로 본 조작 캐릭터 (바뀌면 락온 컴포넌트를 다시 찾는다)
        private PlayerATarget _targetA;
        private PlayerBLockOn _lockB;
        private PlayerBAttack _attackB;
        private ITargetable _shown;     // 지금 표식을 띄운 대상
        private float _shownAt;         // 그 대상에 안쪽 표식이 나타난 시각
        private bool _hardShown;        // 바깥 링을 띄운 상태인가
        private float _hardAt;          // 바깥 링이 나타난 시각

        // 락온 쪽이 대상을 잡을 때 부른다. 아직 없으면 프리팹(없으면 빈 오브젝트)으로 하나 만든다
        public static void Ensure()
        {
            if (s_instance != null)
                return;

            LockOnMarkerView prefab = Resources.Load<LockOnMarkerView>(PrefabPath);
            s_instance = prefab != null ? Instantiate(prefab) : new GameObject("LockOnMarker").AddComponent<LockOnMarkerView>();
            s_instance.name = "LockOnMarker";
        }

        private void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(gameObject);
                return;
            }

            s_instance = this;

            var canvasObject = new GameObject("LockOnMarkerCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 카메라가 잡히면 LateUpdate에서 카메라 화면 캔버스로 바꾼다
            _canvas.sortingOrder = 5; // 락온 가능 힌트(4)보다 위
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var group = canvasObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            _root = NewRect("Marker", canvasObject.transform, Vector2.zero);
            _root.anchorMin = _root.anchorMax = Vector2.zero;

            _outer = NewRect("Outer", _root, Vector2.zero);
            _ring = NewImage("Ring", _outer, _ringTexture, _ringSize);
            _ring.material = _emissiveMaterial;
            _inner = NewRect("Inner", _root, Vector2.zero);
            _innerBack = NewImage("InnerBack", _inner, _innerTexture, _innerBackSize);
            _innerDot = NewImage("InnerDot", _inner, _innerTexture, _innerDotSize);
            _innerDot.material = _emissiveMaterial;

            if (_innerTexture == null || _ringTexture == null)
                Debug.LogWarning("LockOnMarkerView: 안쪽 원이나 링 텍스처가 비어 있습니다 (Resources/LockOnMarker 프리팹 확인).", this);

            _root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (s_instance == this)
                s_instance = null;
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            return rect;
        }

        private static RawImage NewImage(string name, Transform parent, Texture texture, float size)
        {
            RectTransform rect = NewRect(name, parent, new Vector2(size, size));
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            image.enabled = texture != null;
            return image;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            ITargetable target = null;
            bool hard = false;

            if (cam != null)
                target = CurrentTarget(out hard);

            if (target == null)
            {
                Hide();
                return;
            }

            // 메인 카메라 화면에 그려 블룸을 받는다. 카메라 바로 앞에 둬서 몸에 가려지지 않게 한다 (조작 캐릭터가 바뀌면 카메라도 바뀔 수 있다)
            if (_canvas.worldCamera != cam)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = cam;
                _canvas.planeDistance = cam.nearClipPlane + 0.05f;
            }

            Vector3 viewport = cam.WorldToViewportPoint(target.AimPosition);

            // 카메라 뒤에 있으면 그리지 않는다 (락온은 유지된다)
            if (viewport.z <= 0f)
            {
                _root.gameObject.SetActive(false);
                return;
            }

            float now = Time.unscaledTime;

            // 새 대상이면 안쪽 표식 연출을 다시 하고, 바깥 링은 하드 락온이 새로 걸릴 때 다시 한다
            if (!ReferenceEquals(target, _shown))
            {
                _shown = target;
                _shownAt = now;
                _hardShown = false;
            }

            if (hard && !_hardShown)
                _hardAt = now;

            _hardShown = hard;

            // 캔버스 크기는 처음 만든 프레임에 아직 화면에 맞춰지지 않았을 수 있어서, 화면 크기를 캔버스 배율로 나눠 쓴다
            Vector2 size = new Vector2(Screen.width, Screen.height) / Mathf.Max(0.0001f, _canvas.scaleFactor);
            _root.anchoredPosition = new Vector2(viewport.x * size.x, viewport.y * size.y);

            // 안쪽 표식: 크게 나타났다가 빠르게 줄어든다(easeOutCubic). 투명도도 함께 차오른다
            float d = Mathf.Clamp01((now - _shownAt) / _innerAppearTime);
            float dEase = 1f - Mathf.Pow(1f - d, 3f);
            _inner.localScale = Vector3.one * Mathf.Lerp(_innerAppearScale, 1f, dEase);
            SetColor(_innerBack, _innerBackColor, dEase);
            SetColor(_innerDot, _innerDotColor, dEase);

            // 바깥 링: 하드 락온에서만. 크게 시작해 easeOutBack으로 줄어든다 (투명도는 앞 절반에서 차오른다)
            _outer.gameObject.SetActive(hard);

            if (hard)
            {
                float r = Mathf.Clamp01((now - _hardAt) / _ringAppearTime);
                _outer.localScale = Vector3.one * Mathf.LerpUnclamped(_ringAppearScale, 1f, EaseOutBack(r, _ringOvershoot));
                float fade = Mathf.Clamp01(r * 2f);
                SetColor(_ring, _ringColor, fade);
            }

            _root.gameObject.SetActive(true);
        }

        // 0→1. 끝 무렵 1을 살짝 넘었다가 1로 돌아온다 (배율로 쓰면 목표보다 조금 더 작아졌다가 돌아온다)
        private static float EaseOutBack(float x, float overshoot)
        {
            float c3 = overshoot + 1f;
            float t = x - 1f;
            return 1f + c3 * t * t * t + overshoot * t * t;
        }

        private static void SetColor(RawImage image, Color color, float alphaScale)
        {
            image.color = new Color(color.r, color.g, color.b, color.a * alphaScale);
        }

        private void Hide()
        {
            _shown = null;
            _hardShown = false;
            _root.gameObject.SetActive(false);
        }

        // 조작 중인 캐릭터가 노리는 대상과 하드 락온인지.
        //   A: PlayerATarget (휠 클릭으로 잡았으면 하드, 공격이 자동으로 잡았으면 자동)
        //   B: 휠 고정이면 하드, 아니면 공격 중 자동 조준 대상이면 자동
        // 파티가 없는 씬에서는 켜져 있는 쪽을 쓴다
        private ITargetable CurrentTarget(out bool hard)
        {
            hard = false;

            if (_party == null)
                _party = FindFirstObjectByType<PartyManager>();

            Transform body = _party != null && _party.Current != null ? _party.Current.Transform : null;

            if (body != _body || (_targetA == null && _lockB == null))
            {
                _body = body;
                _targetA = body != null ? body.root.GetComponentInChildren<PlayerATarget>() : FindFirstObjectByType<PlayerATarget>();
                _lockB = null;
                _attackB = null;

                if (_targetA == null)
                {
                    _lockB = body != null ? body.GetComponentInChildren<PlayerBLockOn>() : FindFirstObjectByType<PlayerBLockOn>();
                    _attackB = _lockB != null ? _lockB.GetComponent<PlayerBAttack>() : null;
                }
            }

            if (_targetA != null)
            {
                if (!_targetA.isActiveAndEnabled || !_targetA.HasTarget)
                    return null;

                hard = _targetA.IsManualLock;
                return _targetA.Current;
            }

            if (_lockB == null || !_lockB.isActiveAndEnabled)
                return null;

            if (_lockB.HasTarget)
            {
                hard = true;
                return _lockB.Current;
            }

            ITargetable auto = _attackB != null ? _attackB.AutoAimTarget : null;
            return PlayerBTargetFinder.IsValid(auto) ? auto : null;
        }
    }
}
