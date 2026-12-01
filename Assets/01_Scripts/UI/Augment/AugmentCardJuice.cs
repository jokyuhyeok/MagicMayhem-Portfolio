using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 증강 카드 게임필. AugmentCardView와 같은 오브젝트에 둔다 (없으면 AugmentPanelView가 실행 중에 붙인다)
//   호버: 살짝 커지며 떠오르고, 마우스 쪽으로 기울고, 오팔 무늬가 마우스를 따라 흐름. 등급별 호버 소리
//   누름: 눌린 동안 작아졌다가 떼면 튕기듯 커짐
//   후광: 카드 뒤에서 등급 색 빛이 숨 쉬듯 밝아졌다 어두워짐 (프리즘은 오팔 색으로 돎)
//   등장·선택·새로고침 연출은 AugmentPanelView가 아래 공개 함수로 부른다
// 증강 창은 게임을 멈춘 채 뜨므로 모든 연출은 unscaled 시간을 쓴다
[RequireComponent(typeof(AugmentCardView))]
public class AugmentCardJuice : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("호버")]
    [SerializeField] private float _hoverScale = 1.03f;
    [SerializeField] private float _hoverLift = 16f; // 위로 뜨는 거리(픽셀)
    [SerializeField] private float _tiltAngle = 8f; // 마우스 쪽으로 기우는 최대 각도
    [SerializeField] private float _holoShift = 70f; // 오팔 무늬가 마우스를 따라 밀리는 거리
    [SerializeField] private float _pressScale = 0.95f;
    [SerializeField] private float _releaseKick = 3f; // 손을 뗄 때 튕기는 세기
    [SerializeField] private float _springStiffness = 260f;
    [SerializeField] private float _springDamping = 15f;

    [Header("후광")]
    [SerializeField] private float _auraPadding = 70f; // 카드 바깥으로 퍼지는 거리
    [SerializeField, Range(0f, 1f)] private float _auraAlpha = 0.32f;
    [SerializeField, Range(0f, 1f)] private float _auraHoverAlpha = 0.75f;

    [Header("등장")]
    [SerializeField] private float[] _revealPunch = { 0.04f, 0.1f, 0.18f }; // 실버·골드·프리즘 순서로 커지는 정도
    [SerializeField] private int[] _revealSparks = { 0, 10, 22 };

    private AugmentCardView _view;
    private CanvasGroup _group;
    private Canvas _canvas;
    private Shader _auraShader;

    private bool _live; // 호버·누름에 반응하는 상태 (등장·선택 연출 중에는 꺼짐)
    private bool _hovered;
    private bool _pressed;
    private bool _baseCaptured;
    private Vector3 _basePosition;

    private float _scale = 1f, _scaleVelocity;
    private float _lift, _liftVelocity;
    private Vector2 _tilt;

    private Image _aura;
    private Material _auraMaterial;
    private bool _auraOn;
    private float _auraLevel;
    private float _auraBoost; // 등장·선택 순간 잠깐 세게 빛남

    private static readonly int s_opalId = Shader.PropertyToID("_Opal");

    public void Init(Shader auraShader)
    {
        _auraShader = auraShader;
        EnsureSetup();
    }

    private void Awake() => EnsureSetup();

    private void EnsureSetup()
    {
        if (_view != null) return;
        _view = GetComponent<AugmentCardView>();
        if (!TryGetComponent(out _group)) _group = gameObject.AddComponent<CanvasGroup>();
        _canvas = GetComponentInParent<Canvas>();
        CreateAura();
    }

    private void CreateAura()
    {
        Shader shader = _auraShader != null ? _auraShader : Shader.Find("UI/AugmentAura");
        if (shader == null || _aura != null) return;

        var go = new GameObject("GradeAura", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(transform, false);
        rect.SetSiblingIndex(0); // 카드보다 뒤에 그림
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-_auraPadding, -_auraPadding);
        rect.offsetMax = new Vector2(_auraPadding, _auraPadding);
        _aura = go.GetComponent<Image>();
        _aura.raycastTarget = false;
        _auraMaterial = new Material(shader);
        _aura.material = _auraMaterial;
        _aura.color = new Color(1, 1, 1, 0);
    }

    private void OnDestroy()
    {
        if (_auraMaterial != null) Destroy(_auraMaterial);
    }

    private void OnDisable()
    {
        _hovered = false;
        _pressed = false;
    }

    // ---------- 상태 ----------

    // 호버·누름 반응을 켜고 끔. 끌 때는 크기·기울기·높이를 원래대로 돌림
    public void SetLive(bool live)
    {
        if (live && !_baseCaptured)
        {
            _basePosition = transform.localPosition;
            _baseCaptured = true;
        }

        if (!live)
        {
            _scale = 1f;
            _scaleVelocity = 0f;
            _lift = 0f;
            _liftVelocity = 0f;
            _tilt = Vector2.zero;
            ApplyTransform();
            _view.SetHoloOffset(Vector2.zero);
        }

        _live = live;
    }

    // 패널을 새로 열 때 이전 선택 연출(흐려짐·이동)을 지움
    public void ResetVisual()
    {
        SetLive(false);
        _group.alpha = 1f;
        _auraOn = false;
        _auraLevel = 0f;
        _auraBoost = 0f;
    }

    public void SetAura(bool on) => _auraOn = on;

    // ---------- 입력 ----------

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
        if (!_live) return;
        SoundKey key = _view.Grade switch
        {
            AugmentGrade.Gold => SoundKey.UiAugmentHoverGold,
            AugmentGrade.Prism => SoundKey.UiAugmentHoverPrism,
            _ => SoundKey.UiAugmentHoverSilver,
        };
        AudioManager.PlayOr(key, SoundKey.UiHover);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        _pressed = false;
    }

    public void OnPointerDown(PointerEventData eventData) => _pressed = true;

    public void OnPointerUp(PointerEventData eventData)
    {
        if (_pressed && _live) _scaleVelocity += _releaseKick;
        _pressed = false;
    }

    // ---------- 매 프레임 ----------

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;

        UpdateAura(dt);
        if (!_live) return;

        float targetScale = _pressed ? _pressScale : _hovered ? _hoverScale : 1f;
        Spring(ref _scale, ref _scaleVelocity, targetScale, dt);
        Spring(ref _lift, ref _liftVelocity, _hovered ? _hoverLift : 0f, dt);
        Vector2 aim = _hovered ? MouseOnCard() : Vector2.zero;
        _tilt = Vector2.Lerp(_tilt, aim, 1f - Mathf.Exp(-12f * dt));

        ApplyTransform();
        _view.SetHoloOffset(_tilt * _holoShift);
    }

    private void ApplyTransform()
    {
        transform.localScale = Vector3.one * _scale;
        if (_baseCaptured) transform.localPosition = _basePosition + Vector3.up * _lift;
        transform.localRotation = Quaternion.Euler(-_tilt.y * _tiltAngle, _tilt.x * _tiltAngle, 0f);
    }

    private void Spring(ref float value, ref float velocity, float target, float dt)
    {
        velocity += (target - value) * _springStiffness * dt;
        velocity *= Mathf.Exp(-_springDamping * dt);
        value += velocity * dt;
    }

    // 카드 위 마우스 위치를 -1~1로 (가운데 0)
    private Vector2 MouseOnCard()
    {
        if (Mouse.current == null) return Vector2.zero;
        var rect = (RectTransform)transform;
        Camera cam = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, Mouse.current.position.ReadValue(), cam, out Vector2 local))
            return Vector2.zero;
        Vector2 half = rect.rect.size * 0.5f;
        Vector2 offset = local - rect.rect.center;
        return new Vector2(Mathf.Clamp(offset.x / Mathf.Max(1f, half.x), -1f, 1f), Mathf.Clamp(offset.y / Mathf.Max(1f, half.y), -1f, 1f));
    }

    private void UpdateAura(float dt)
    {
        if (_aura == null) return;
        float target = _auraOn ? (_live && _hovered ? _auraHoverAlpha : _auraAlpha) : 0f;
        _auraLevel = Mathf.Lerp(_auraLevel, target, 1f - Mathf.Exp(-8f * dt));
        _auraBoost = Mathf.MoveTowards(_auraBoost, 0f, dt * 2.5f);
        float breath = 0.78f + 0.22f * Mathf.Sin(Time.unscaledTime * 2.3f);
        Color color = _view.GradeColor;
        color.a = Mathf.Clamp01(_auraLevel * breath + _auraBoost);
        _aura.color = color;
        _auraMaterial.SetFloat(s_opalId, _view.Grade == AugmentGrade.Prism ? 1f : 0f);
    }

    // ---------- 연출 ----------

    private int GradeIndex => _view.Grade switch { AugmentGrade.Gold => 1, AugmentGrade.Prism => 2, _ => 0 };

    // 뒤집힌 직후: 등급이 높을수록 크게 튀어 오르고 빛 입자가 퍼짐
    public async UniTask PlayRevealPunchAsync(CancellationToken token)
    {
        int grade = GradeIndex;
        AudioManager.PlayOr(grade == 2 ? SoundKey.UiAugmentRevealPrism : SoundKey.UiAugmentReveal, grade == 2 ? SoundKey.UiRewardOpen : SoundKey.UiClick);
        _auraOn = true;
        _auraBoost = 0.35f + grade * 0.25f;
        SpawnBurst(_revealSparks[grade], 1f);
        await PunchScaleAsync(_revealPunch[grade], 0.36f, token);
    }

    // 확인창에서 예를 눌렀을 때: 크게 커지며 빛이 터짐
    public async UniTask PlaySelectImpactAsync(CancellationToken token)
    {
        AudioManager.PlayOr(SoundKey.UiAugmentSelect, SoundKey.UiRewardOpen);
        _auraOn = true;
        _auraBoost = 1f;
        SpawnBurst(28, 1.4f);
        await PunchScaleAsync(0.22f, 0.4f, token);
    }

    // 고르지 않은 카드: 아래로 떨어지며 사라짐
    public async UniTask PlayDismissAsync(CancellationToken token)
    {
        Vector3 start = transform.localPosition;
        const float Duration = 0.32f;
        for (float t = 0f; t < Duration; t += Time.unscaledDeltaTime)
        {
            float k = t / Duration;
            float ease = k * k;
            transform.localPosition = start + Vector3.down * (260f * ease);
            transform.localRotation = Quaternion.Euler(0f, 0f, (transform.GetSiblingIndex() % 2 == 0 ? 1f : -1f) * 12f * ease);
            _group.alpha = 1f - k;
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
        _group.alpha = 0f;
    }

    // 새로고침: 카드가 빠르게 한 바퀴 돎
    public async UniTask PlayRerollSpinAsync(float duration, CancellationToken token)
    {
        AudioManager.PlayOr(SoundKey.UiAugmentReroll, SoundKey.UiClick);
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float k = 1f - Mathf.Pow(1f - t / duration, 3f);
            transform.localRotation = Quaternion.Euler(0f, 360f * k, 0f);
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
        transform.localRotation = Quaternion.identity;
    }

    private async UniTask PunchScaleAsync(float amount, float duration, CancellationToken token)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float k = t / duration;
            // 빠르게 커졌다가 살짝 작아지며 돌아오는 곡선
            float s = Mathf.Sin(k * Mathf.PI) * (1f - k * 0.5f) - Mathf.Sin(k * Mathf.PI * 2f) * 0.15f * k;
            transform.localScale = Vector3.one * (1f + amount * s);
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }
        transform.localScale = Vector3.one;
    }

    // ---------- 빛 입자 ----------

    // 카드 가운데에서 등급 색 빛 조각이 사방으로 튐 (프리즘은 오팔 색이 섞임)
    public void SpawnBurst(int count, float power)
    {
        if (count <= 0) return;
        Transform parent = transform.parent != null ? transform.parent : transform;
        BurstAsync(parent, ((RectTransform)transform).position, count, power, this.GetCancellationTokenOnDestroy()).Forget();
    }

    private static readonly Color[] s_opalColors =
    {
        new Color(1f, 0.55f, 0.82f), new Color(1f, 0.7f, 0.4f), new Color(0.6f, 1f, 0.6f), new Color(0.5f, 0.9f, 1f), new Color(0.75f, 0.6f, 1f),
    };

    private async UniTaskVoid BurstAsync(Transform parent, Vector3 origin, int count, float power, CancellationToken token)
    {
        var sparks = new List<(RectTransform rect, Image image, Vector2 velocity, float life)>();
        bool prism = _view.Grade == AugmentGrade.Prism;
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("AugmentSpark", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.position = origin;
            float size = UnityEngine.Random.Range(6f, 13f);
            rect.sizeDelta = new Vector2(size, size);
            rect.localRotation = Quaternion.Euler(0, 0, 45f);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            Color color = prism ? s_opalColors[i % s_opalColors.Length] : Color.Lerp(_view.GradeColor, Color.white, 0.35f);
            image.color = color;
            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float speed = UnityEngine.Random.Range(260f, 560f) * power;
            sparks.Add((rect, image, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, UnityEngine.Random.Range(0.45f, 0.8f)));
        }

        float elapsed = 0f;
        try
        {
            while (elapsed < 0.8f && !token.IsCancellationRequested)
            {
                float dt = Time.unscaledDeltaTime;
                elapsed += dt;
                foreach (var spark in sparks)
                {
                    if (spark.rect == null) continue;
                    float k = Mathf.Clamp01(elapsed / spark.life);
                    spark.rect.anchoredPosition += spark.velocity * (1f - k) * dt;
                    spark.rect.localScale = Vector3.one * (1f - k);
                    Color c = spark.image.color;
                    c.a = 1f - k;
                    spark.image.color = c;
                }
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
        }
        finally
        {
            foreach (var spark in sparks)
                if (spark.rect != null) Destroy(spark.rect.gameObject);
        }
    }

    // ---------- HUD로 날아가기 ----------

    // 얻은 증강 빛이 카드 자리에서 HUD 증강 목록으로 곡선을 그리며 날아가고, 닿으면 목록이 한 번 튐
    // 증강 패널이 닫혀도 계속 날아가도록 HUD 캔버스 아래에 만든다
    public void FlyToHud()
    {
        var hud = FindFirstObjectByType<AugmentHudList>();
        if (hud == null) return;
        Canvas hudCanvas = hud.GetComponentInParent<Canvas>();
        if (hudCanvas == null) return;
        FlyAsync(hudCanvas.rootCanvas.transform, (RectTransform)hud.transform, ((RectTransform)transform).position, _view.GradeColor,
            _view.Grade == AugmentGrade.Prism, hud.GetCancellationTokenOnDestroy()).Forget();
    }

    private async UniTaskVoid FlyAsync(Transform layer, RectTransform target, Vector3 from, Color color, bool prism, CancellationToken token)
    {
        var orbGo = new GameObject("AugmentFlyOrb", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var orb = (RectTransform)orbGo.transform;
        orb.SetParent(layer, false);
        orb.SetAsLastSibling();
        orb.sizeDelta = new Vector2(90f, 90f);
        var orbImage = orbGo.GetComponent<Image>();
        orbImage.raycastTarget = false;
        Material orbMaterial = null;
        Shader shader = _auraShader != null ? _auraShader : Shader.Find("UI/AugmentAura");
        if (shader != null)
        {
            orbMaterial = new Material(shader);
            orbMaterial.SetFloat("_Inner", 0.05f);
            orbMaterial.SetFloat("_Softness", 0.9f);
            orbMaterial.SetFloat(s_opalId, prism ? 1f : 0f);
            orbImage.material = orbMaterial;
        }
        color.a = 1f;
        orbImage.color = color;

        var trail = new List<(RectTransform rect, Image image, float born)>();
        const float Duration = 0.6f;
        float elapsed = 0f, lastTrail = 0f;
        try
        {
            Vector3 control = Vector3.Lerp(from, target.position, 0.3f) + Vector3.up * 220f;
            while (elapsed < Duration && !token.IsCancellationRequested && target != null)
            {
                float dt = Time.unscaledDeltaTime;
                elapsed += dt;
                float k = Mathf.Clamp01(elapsed / Duration);
                float e = k * k * (3f - 2f * k);
                Vector3 to = target.position;
                Vector3 p = (1 - e) * (1 - e) * from + 2 * (1 - e) * e * control + e * e * to;
                orb.position = p;
                orb.localScale = Vector3.one * Mathf.Lerp(1f, 0.45f, e);

                if (elapsed - lastTrail > 0.016f)
                {
                    lastTrail = elapsed;
                    var dot = new GameObject("AugmentFlyTrail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    var dotRect = (RectTransform)dot.transform;
                    dotRect.SetParent(layer, false);
                    dotRect.position = p;
                    dotRect.sizeDelta = new Vector2(14f, 14f);
                    dotRect.localRotation = Quaternion.Euler(0, 0, 45f);
                    var dotImage = dot.GetComponent<Image>();
                    dotImage.raycastTarget = false;
                    dotImage.color = prism ? s_opalColors[trail.Count % s_opalColors.Length] : Color.Lerp(color, Color.white, 0.4f);
                    trail.Add((dotRect, dotImage, elapsed));
                }

                for (int i = 0; i < trail.Count; i++)
                {
                    var dot = trail[i];
                    if (dot.rect == null) continue;
                    float age = Mathf.Clamp01((elapsed - dot.born) / 0.3f);
                    dot.rect.localScale = Vector3.one * (1f - age);
                    Color c = dot.image.color;
                    c.a = 1f - age;
                    dot.image.color = c;
                }

                await UniTask.Yield(PlayerLoopTiming.Update);
            }

            AudioManager.PlayOr(SoundKey.UiAugmentFly, SoundKey.UiHover);
            if (orb != null) Destroy(orb.gameObject);
            if (target != null) await PunchHudAsync(target, token);
        }
        finally
        {
            if (orb != null) Destroy(orb.gameObject);
            foreach (var dot in trail)
                if (dot.rect != null) Destroy(dot.rect.gameObject);
            if (orbMaterial != null) Destroy(orbMaterial);
        }
    }

    private static async UniTask PunchHudAsync(RectTransform target, CancellationToken token)
    {
        Vector3 baseScale = target.localScale;
        const float Duration = 0.3f;
        for (float t = 0f; t < Duration && target != null && !token.IsCancellationRequested; t += Time.unscaledDeltaTime)
        {
            float k = t / Duration;
            target.localScale = baseScale * (1f + 0.18f * Mathf.Sin(k * Mathf.PI) * (1f - k * 0.4f));
            await UniTask.Yield(PlayerLoopTiming.Update);
        }
        if (target != null) target.localScale = baseScale;
    }
}
