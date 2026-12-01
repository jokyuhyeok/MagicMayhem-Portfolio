using Cysharp.Threading.Tasks;
using System;
using System.Threading;
using TMPro;
using UI.Common;
using UnityEngine;
using UnityEngine.UI;
using Michsky.UI.Shift;

public class AugmentCardView : MonoBehaviour
{
    [SerializeField] private Button _button;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _description;
    [SerializeField] private Image _icon; // 증강 아이콘. 리롤 때 빛이 카드를 덮은 순간 Bind로 함께 바뀜
    [SerializeField] private Graphic[] _gradeTinted; // 등급 색으로 칠할 아이콘·테두리 등. 알파는 애니메이터와 연출이 다루므로 RGB만 바꿈
    [SerializeField] private GameObject _back; // 뒷면. 90도 넘어가는 순간 숨김
    [SerializeField] private Button _reroll;
    [SerializeField] private UIRevealEffect _rerollEffect; // 리롤 시 빛으로 덮었다 걷어 새 증강을 공개함
    [SerializeField] private AugmentCardSkin _skin; // 새 카드 디자인의 수치·등급·아이콘 표시. 비워 두면 건너뜀
    [SerializeField] private AugmentCardArtFx _artFx; // 아이콘 뒤 빛. 스킨이 능력치 색으로 칠한 뒤 등급 색으로 덮어씀. 비워 두면 건너뜀

    [Header("Grade Panel")]
    [SerializeField] private Graphic[] _gradePanels; // 새 카드 패널·배지·궤도. 프리즘은 원본 그림 그대로, 실버·골드는 등급 색으로 다시 칠함
    [SerializeField] private Shader _gradeShader; // UI/AugmentGradeRecolor. 비워 두면 패널 색을 바꾸지 않음
    [SerializeField] private Shader _gradeFacetShader; // UI/AugmentGradeRecolorFacet. 호버 면 빛(PrismFacetGlow 셰이더)용
    [SerializeField] private bool _prismHologram = true; // 프리즘 카드 판을 분홍·하늘·보라로 흐르는 홀로그램으로 칠함. 끄면 원본 그림 그대로

    [Header("Prism Text")]
    [Tooltip("프리즘(오팔) 카드는 바탕이 밝아 흰 글씨가 묻히므로 이 색으로 글씨를 바꾼다")]
    [SerializeField] private Color _prismTextColor = new Color(0.24f, 0.14f, 0.40f, 1f);

    private static readonly int s_holoTimeId = Shader.PropertyToID("_AugmentHoloTime");

    private TMP_Text[] _texts; // 카드 안 글씨 (제목·설명·등급 등)
    private Color[] _textColors; // 원래 글씨 색

    private Material[] _panelOriginals; // 프리즘일 때 되돌릴 원래 머티리얼
    private Material[] _panelGraded; // 카드마다 따로 쓰는 등급 색 머티리얼

    private static readonly int s_holoOffsetId = Shader.PropertyToID("_HoloOffset");

    public AugmentGrade Grade { get; private set; } // 지금 보여 주는 증강의 등급 (AugmentCardJuice가 소리·후광에 씀)
    public Color GradeColor { get; private set; } = Color.white; // 등급 그라디언트 가운데 색

    // 오팔 무늬를 마우스 쪽으로 밀어 카드를 기울여 보는 것처럼 보이게 함
    public void SetHoloOffset(Vector2 offset)
    {
        if (_panelGraded == null) return;
        foreach (Material material in _panelGraded)
        {
            if (material != null) material.SetVector(s_holoOffsetId, offset);
        }
    }

    public event Action Clicked;
    public event Action RerollClicked;

    private void Awake()
    {
        _button.onClick.AddListener(() => Clicked?.Invoke());
        _reroll.onClick.AddListener(() => RerollClicked?.Invoke());
    }

    // 증강 창이 떠 있는 동안 게임이 멈춰 있어도 홀로그램이 흐르도록 실제 시간을 셰이더에 넘김
    private void Update()
    {
        Shader.SetGlobalFloat(s_holoTimeId, Time.unscaledTime);
    }

    public void Bind(AugmentOffer offer, RerollEffectSettings effect)
    {
        _title.text = offer.Data.DisplayName;
        _description.text = offer.Description;
        _icon.sprite = offer.Data.Icon;
        _icon.enabled = offer.Data.Icon != null;

        // 스킨이 등급 마름모와 빛을 고정색으로 칠하므로 스킨을 먼저 적용하고 그 위에 등급 색을 덮음
        if (_skin != null)
        {
            _skin.Bind(offer);
        }

        Gradient gradient = effect.GetGradient(offer.Grade);
        Color tint = gradient.Evaluate(0.5f);
        Grade = offer.Grade;
        GradeColor = tint;
        if (_artFx != null)
        {
            _artFx.GlowColor = tint; // 알파는 ArtFx가 이미지마다 원래 값을 유지함
        }

        foreach (Graphic graphic in _gradeTinted)
        {
            ApplyGradeTint(graphic, gradient, offer.Grade);
        }
        ApplyGradeTint(_icon, gradient, offer.Grade);
        ApplyPanelGrade(offer.Grade == AugmentGrade.Prism, tint);
        ApplyPrismTextColor(offer.Grade == AugmentGrade.Prism && _prismHologram);
    }

    // 프리즘 카드일 때만 글씨를 진한 보라로 바꿈. 나머지 등급은 원래 색으로 되돌림 (알파는 연출이 다루므로 유지)
    private void ApplyPrismTextColor(bool prism)
    {
        if (_texts == null)
        {
            _texts = GetComponentsInChildren<TMP_Text>(true);
            _textColors = new Color[_texts.Length];
            for (int i = 0; i < _texts.Length; i++)
            {
                _textColors[i] = _texts[i].color;
            }
        }

        for (int i = 0; i < _texts.Length; i++)
        {
            if (_texts[i] == null) continue;
            Color color = prism ? _prismTextColor : _textColors[i];
            color.a = _texts[i].color.a;
            _texts[i].color = color;
        }
    }

    // 패널 그림이 프리즘(보라) 색으로 그려져 있으므로 프리즘은 원래 머티리얼을 그대로 쓰고, 나머지 등급만 등급 색 머티리얼로 바꿈
    private void ApplyPanelGrade(bool prism, Color tint)
    {
        if (_gradeShader == null || _gradePanels == null)
        {
            return;
        }

        if (_panelGraded == null)
        {
            _panelOriginals = new Material[_gradePanels.Length];
            _panelGraded = new Material[_gradePanels.Length];
            for (int i = 0; i < _gradePanels.Length; i++)
            {
                if (_gradePanels[i] == null) continue;
                _panelOriginals[i] = _gradePanels[i].material;
                // 호버 면 빛은 면 모양으로 자르는 셰이더를 쓰므로 같은 기능의 등급 색 셰이더로 바꿈
                bool facet = _gradeFacetShader != null && _panelOriginals[i].shader.name == "UI/PrismFacetGlow";
                _panelGraded[i] = new Material(_panelOriginals[i]) { shader = facet ? _gradeFacetShader : _gradeShader };
            }
        }

        for (int i = 0; i < _gradePanels.Length; i++)
        {
            if (_gradePanels[i] == null) continue;
            // 오팔(홀로그램)은 카드 유리판에만 씀. 배지·궤도·반짝이는 글씨 위에 겹쳐 있어서 밝게 칠하면 글씨를 덮으므로 프리즘 원래 그림을 씀
            bool hologram = prism && _prismHologram && _panelOriginals[i].shader.name == "UI/PrismTwoGlintsGlass";
            _panelGraded[i].SetFloat("_Holo", hologram ? 1f : 0f);
            if (!prism)
            {
                _panelGraded[i].SetColor("_GradeTint", tint);
            }
            _gradePanels[i].material = prism && !hologram ? _panelOriginals[i] : _panelGraded[i];
        }
    }

    private void OnDestroy()
    {
        if (_panelGraded == null) return;
        foreach (Material material in _panelGraded)
        {
            if (material != null) Destroy(material);
        }
    }

    // HUD 증강 아이콘(AugmentHudList)도 카드와 같은 등급 색을 쓰도록 공개함
    public static void ApplyGradeTint(Graphic graphic, Gradient gradient, AugmentGrade grade)
    {
        if (graphic == null) return;

        bool prism = grade == AugmentGrade.Prism;
        var meshGradient = graphic.GetComponent<GradientEffect>();
        if (prism && meshGradient == null)
            meshGradient = graphic.gameObject.AddComponent<GradientEffect>();

        if (meshGradient != null)
        {
            meshGradient.enabled = prism;
            if (prism)
            {
                meshGradient.DirectionMain = GradientEffect.Direction.Diagonal;
                meshGradient.Color1 = gradient.Evaluate(1f);
                meshGradient.Color2 = gradient.Evaluate(0.5f);
                meshGradient.Color3 = gradient.Evaluate(0.2f);
                meshGradient.Color4 = gradient.Evaluate(0f);
            }
        }

        Color color = prism ? Color.white : gradient.Evaluate(0.5f);
        color.a = graphic.color.a;
        graphic.color = color;
        graphic.SetVerticesDirty();
    }

    public void SetInteractable(bool value)
    {
        _button.interactable = value;
    }

    public void SetRerollInteractable(bool value)
    {
        _reroll.interactable = value;
    }

    // 뒷면(180도)에서 앞면(0도)으로 뒤집히며 등장. delay로 카드마다 순차 등장
    public async UniTask PlayOpenAsync(float delay, CancellationToken token)
    {
        const float Duration = 0.3f;
        SetInteractable(false);
        _back.SetActive(true);
        transform.localRotation = Quaternion.Euler(0, 180, 0);
        await UniTask.Delay(TimeSpan.FromSeconds(delay), true, cancellationToken: token);

        for (float t = 0; t < Duration; t += Time.unscaledDeltaTime)
        {
            float k = 1 - Mathf.Pow(1 - t / Duration, 3); // ease out
            float y = Mathf.Lerp(180, 0, k);
            transform.localRotation = Quaternion.Euler(0, y, 0);
            _back.SetActive(y > 90);
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }

        transform.localRotation = Quaternion.identity;
        _back.SetActive(false);
    }

    // 이전 내용을 숨기고, 등급 색 빛이 왼쪽부터 카드를 채운 뒤 걷히면서 새 증강이 드러남
    public async UniTask PlayRerollAsync(AugmentOffer offer, RerollEffectSettings effect, CancellationToken token)
    {
        await UIRevealEffect.TweenAsync(effect.HideDuration, k => SetContentAlpha(1 - k), token);

        // 빛이 카드를 다 덮은 순간에 내용을 바꿔서 교체되는 모습이 보이지 않게 함
        await _rerollEffect.PlayAsync(effect.GetGradient(offer.Grade), effect.Timing, () =>
        {
            Bind(offer, effect);
            SetContentAlpha(1);
        }, token, prism: offer.Grade == AugmentGrade.Prism);
    }

    private void SetContentAlpha(float alpha)
    {
        _title.alpha = alpha;
        _description.alpha = alpha;
        Color color = _icon.color;
        color.a = alpha;
        _icon.color = color;
        if (_skin != null)
        {
            _skin.SetTextAlpha(alpha);
        }
    }

    // 등급 연출 설정. 패널 한 곳에서 세 카드에 같은 값을 적용함
    [Serializable]
    public class RerollEffectSettings
    {
        public Gradient Silver = new();
        public Gradient Gold = new();
        public Gradient Prism = new();
        [Min(0)] public float HideDuration = 0.1f;
        public UIRevealEffect.Timing Timing = new();

        public Gradient GetGradient(AugmentGrade grade)
        {
            switch (grade)
            {
                case AugmentGrade.Gold:
                    return Gold;
                case AugmentGrade.Prism:
                    return Prism;
                default:
                    return Silver;
            }
        }
    }
}
