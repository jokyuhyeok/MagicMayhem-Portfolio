using System;
using System.Globalization;
using TMPro;
using UnityEngine;

// 대상 하나에게 들어간 피해를 합쳐 보여 주는 숫자 하나.
// 위치는 대상 머리 위에 두고(튀거나 떠오르지 않는다), 스윽 나타나 맞을 때마다 숫자만 올라가며 살짝 튕기고, 맞지 않으면 스윽 사라진다.
// 카메라를 향하고, 거리와 상관없이 화면에서 같은 크기로 보인다. 숫자 위에는 약점, 저항, 폭발 문구가 작게 붙는다.
public class FloatingDamageText : MonoBehaviour
{
    private const string OverlayMaterialName = "FloatingDamageOverlay";
    private const float BaseFontSize = 10f;
    private const float LabelScale = 0.42f;
    private const float LabelHeight = 0.95f;
    private const float FlashTime = 0.25f;
    private const float SizeSmoothing = 10f;
    private const float SizeVariationMin = 0.9f;
    private const float SizeVariationMax = 1.12f;

    private TextMeshPro _number;
    private TextMeshPro _label;
    // 숫자 대신 문구만 보이는 경우(면역)에 쓰는 글자. 한글 폰트를 따로 쓸 수 있게 숫자와 나눈다
    private TextMeshPro _message;
    private bool _textOnly;
    private Color _textColor;
    private Material _numberMaterial;
    private FloatingDamageSettings _settings;
    private Action<FloatingDamageText> _onFinished;
    private Transform _key;
    private Transform _target;
    private bool _single;
    private Vector3 _offset;
    private Vector3 _position;
    private DamageElement _element;
    private bool _area;
    private bool _isKill;
    private bool _hasLabel;
    private Color _labelColor;
    private float _total;
    private float _shown;
    private int _shownInt;
    private float _lastHitTime;
    private float _alpha;
    private float _punch;
    private float _punchStrength;
    private float _critBlend;
    private float _flash;
    private float _sizeScale;
    private float _variation = 1f;
    private bool _hasDamageQuality;
    private float _damageQuality = 0.5f;

    // 이 숫자를 가리키는 대상 (처치 연출과 합치기에 쓰는 키. 대상이 지워져도 같은 값)
    public Transform Key => _key;

    private float HoldTime => _isKill ? _settings.KillHoldTime : (_single ? _settings.SingleHoldTime : _settings.HoldTime);

    // 숫자를 새로 띄운다. anchor는 숫자가 놓일 월드 자리.
    // follow가 켜지면 대상을 따라다니고(합쳐 보이는 숫자), 꺼지면 그 자리에 가만히 있는다 (한 발씩 따로 보이는 숫자)
    public void Begin(FloatingDamageSettings settings, Transform key, bool follow, bool single, Vector3 anchor, Action<FloatingDamageText> onFinished)
    {
        _settings = settings;
        _key = key;
        _single = single;
        _target = follow ? key : null;
        _onFinished = onFinished;
        _position = anchor;
        _offset = _target != null ? anchor - _target.position : Vector3.zero;

        EnsureBuilt();

        _element = DamageElement.None;
        _area = false;
        _isKill = false;
        _hasLabel = false;
        _total = 0f;
        _shown = 0f;
        _shownInt = -1;
        _alpha = 0f;
        _punch = 0f;
        _punchStrength = 0f;
        _critBlend = 0f;
        _flash = 0f;
        _sizeScale = settings.GetScale(0f);
        _hasDamageQuality = false;
        _damageQuality = 0.5f;
        // 따로 보이는 숫자는 크기를 아주 조금씩 다르게 해서 기계적으로 보이지 않게 한다
        _variation = single ? UnityEngine.Random.Range(SizeVariationMin, SizeVariationMax) : 1f;
        _lastHitTime = Time.unscaledTime;

        _label.text = string.Empty;
        _message.text = string.Empty;
        _textOnly = false;
        transform.position = anchor;
        gameObject.SetActive(true);
        Apply(0f);
    }

    public void AddHit(float amount, DamageElement element, DamageHitFlags flags,
        bool hasDamageQuality = false, float damageQuality = 0.5f)
    {
        _total += amount;
        if (hasDamageQuality)
        {
            _hasDamageQuality = true;
            _damageQuality = Mathf.Clamp01(damageQuality);
        }
        _element = element;
        _area = (flags & DamageHitFlags.Area) != 0;
        _lastHitTime = Time.unscaledTime;

        float strength = _settings.GetPunch(amount);

        if ((flags & DamageHitFlags.Critical) != 0)
        {
            _critBlend = 1f;
            strength = Mathf.Max(strength, _settings.CritPunch);
        }

        if ((flags & DamageHitFlags.Burst) != 0)
        {
            strength = Mathf.Max(strength, _settings.BurstPunch);
            SetLabel(_settings.BurstLabel, _settings.GetColor(element));
        }
        else if ((flags & DamageHitFlags.Weak) != 0)
        {
            SetLabel(_settings.WeakLabel, _settings.WeakColor);
        }
        else if ((flags & DamageHitFlags.Resist) != 0)
        {
            SetLabel(_settings.ResistLabel, _settings.ResistColor);
        }

        _punch = 1f;
        _punchStrength = strength;

        // 따로 보이는 숫자는 올라가는 연출 없이 바로 그 값으로 보인다
        if (_single)
            _shown = _total;
    }

    // 숫자 없이 문구만 띄운다 (면역). 한 발씩 따로 보이는 자리에 놓고 살짝 튕긴 뒤 사라진다
    public void ShowText(string message, Color color)
    {
        _textOnly = true;
        _textColor = color;
        _message.text = message;
        _number.text = string.Empty;
        _lastHitTime = Time.unscaledTime;
        _punch = 1f;
        _punchStrength = _settings.BurstPunch;
    }

    // 이 피해로 대상이 쓰러졌다. 더 크게 튕기고 하얗게 번쩍인 뒤 조금 더 오래 보인다
    public void MarkKill()
    {
        _isKill = true;
        _lastHitTime = Time.unscaledTime;
        _punch = 1f;
        _punchStrength = _settings.KillPunch;
        _flash = 1f;
    }

    private void SetLabel(string label, Color color)
    {
        _hasLabel = !string.IsNullOrEmpty(label);
        _label.text = _hasLabel ? label : string.Empty;
        _labelColor = color;
    }

    private void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        float sinceHit = Time.unscaledTime - _lastHitTime;
        bool fading = sinceHit > HoldTime;

        float rate = 1f / (fading ? _settings.FadeOutTime : _settings.FadeInTime);
        _alpha = Mathf.MoveTowards(_alpha, fading ? 0f : 1f, rate * dt);

        if (fading && _alpha <= 0f)
        {
            _onFinished?.Invoke(this);
            return;
        }

        _punch = Mathf.MoveTowards(_punch, 0f, dt / _settings.PunchTime);
        _critBlend = Mathf.MoveTowards(_critBlend, 0f, dt / _settings.CritTintTime);
        _flash = Mathf.MoveTowards(_flash, 0f, dt / FlashTime);

        // 숫자는 총합을 향해 빠르게 따라붙는다
        _shown = Mathf.Lerp(_shown, _total, 1f - Mathf.Exp(-dt * _settings.CountSpeed));

        if (Mathf.Abs(_total - _shown) < 0.5f)
            _shown = _total;

        int value = Mathf.RoundToInt(_shown);

        if (!_textOnly && value != _shownInt)
        {
            _shownInt = value;
            _number.text = value.ToString("0", CultureInfo.InvariantCulture) + (_isKill || _critBlend > 0f ? "!!" : string.Empty);
        }

        float qualityScale = _hasDamageQuality ? Mathf.Lerp(0.82f, 1.24f, _damageQuality) : 1f;
        float sizeTarget = _settings.GetScale(_total) * qualityScale * (_isKill ? _settings.KillScale : 1f);
        _sizeScale = Mathf.Lerp(_sizeScale, sizeTarget, 1f - Mathf.Exp(-dt * SizeSmoothing));

        Apply(Mathf.SmoothStep(0f, 1f, _alpha));
    }

    private void Apply(float alpha)
    {
        if (_target != null)
            _position = _target.position + _offset;

        transform.position = _position;

        float scale = 1f;
        Camera cam = Camera.main;

        if (cam != null)
        {
            Transform camTransform = cam.transform;
            transform.rotation = camTransform.rotation;

            float distance = Mathf.Max(0.5f, Vector3.Dot(_position - camTransform.position, camTransform.forward));
            float worldHeight = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _settings.ScreenHeightFraction;

            bool fading = Time.unscaledTime - _lastHitTime > HoldTime;
            float edgeScale = fading ? _settings.FadeOutScale : _settings.AppearScale;
            float punch = 1f + _punchStrength * Mathf.Sin(_punch * Mathf.PI * 0.5f);

            scale = worldHeight * _sizeScale * _variation * Mathf.Lerp(edgeScale, 1f, alpha) * punch;
        }

        transform.localScale = Vector3.one * scale;

        Color element = _area ? _settings.AreaColor : _settings.GetColor(_element);
        float highDamageBlend = Mathf.Pow(
            Mathf.InverseLerp(8f, Mathf.Max(16f, _settings.BigHitDamage), _total), 0.65f);
        _settings.GetFaceColors(_element, _area, out Color weakDamageColor, out Color strongDamageColor);
        weakDamageColor.a = element.a;
        strongDamageColor.a = element.a;
        Color face = Color.Lerp(weakDamageColor, strongDamageColor, highDamageBlend);
        if (_hasDamageQuality)
        {
            float brightness = Mathf.Lerp(-0.16f, 0.18f, _damageQuality);
            face = brightness >= 0f
                ? Color.Lerp(face, Color.white, brightness)
                : Color.Lerp(face, Color.black, -brightness);
        }
        face = Color.Lerp(face, _settings.CritColor, _critBlend);
        face = Color.Lerp(face, Color.white, _flash * 0.8f);
        face.a = alpha;
        _number.color = face;

        // 위는 밝고 아래는 짙은 세로 그라데이션으로 금속처럼 입체감을 준다
        float highlightBlend = Mathf.Lerp(0.62f, 0.3f, highDamageBlend);
        Color top = Color.Lerp(face, new Color(1f, 0.97f, 0.8f), highlightBlend);
        Color bottom = new Color(face.r * 0.9f, face.g * 0.65f, face.b * 0.55f, face.a);
        top.a = alpha;
        bottom.a = alpha;
        _number.enableVertexGradient = true;
        _number.colorGradient = new VertexGradient(top, top, bottom, bottom);

        if (_numberMaterial != null)
        {
            Color shadow = new Color(element.r * 0.3f, element.g * 0.3f, element.b * 0.3f, 0.7f * alpha);
            _numberMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, shadow);

            Color edge = new Color(element.r * 0.18f, element.g * 0.12f, element.b * 0.12f, alpha);
            _numberMaterial.SetColor(ShaderUtilities.ID_OutlineColor, edge);
        }

        if (_textOnly)
        {
            Color message = _textColor;
            message.a = alpha;
            _message.color = message;
        }

        if (_hasLabel)
        {
            Color label = _labelColor;
            label.a = alpha;
            _label.color = label;
        }
    }

    private void EnsureBuilt()
    {
        if (_number != null)
            return;

        _number = CreateText(gameObject, 100, out _numberMaterial);

        var labelObject = new GameObject("Label");
        labelObject.transform.SetParent(transform, false);
        labelObject.transform.localScale = Vector3.one * LabelScale;
        labelObject.transform.localPosition = new Vector3(0f, LabelHeight, 0f);
        _label = CreateText(labelObject, 101, out _);

        var messageObject = new GameObject("Message");
        messageObject.transform.SetParent(transform, false);
        _message = CreateText(messageObject, 102, out _, _settings.ImmuneFont);
    }

    // 항상 위에 그려지는 오버레이 셰이더를 쓰고, 글자 뒤에 옅은 그림자(언더레이)를 깐다 (가는 어두운 외곽선으로 금속 느낌의 경계를 만든다)
    private TextMeshPro CreateText(GameObject go, int sortingOrder, out Material material, TMP_FontAsset font = null)
    {
        var text = go.AddComponent<TextMeshPro>();

        if (font == null)
            font = _settings.Font;

        if (font != null)
            text.font = font;

        text.alignment = TextAlignmentOptions.Center;
        text.fontStyle = FontStyles.Bold | FontStyles.Italic;
        text.fontSize = BaseFontSize;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.sortingOrder = sortingOrder;

        material = null;
        Material overlay = Resources.Load<Material>(OverlayMaterialName);

        if (overlay != null)
        {
            ShaderUtilities.GetShaderPropertyIDs();

            material = new Material(text.fontSharedMaterial);
            material.shader = overlay.shader;
            material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.5f);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.5f);
            material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.1f);
            material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.4f);
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.16f);
            material.SetFloat(ShaderUtilities.ID_OutlineSoftness, 0.05f);
            text.fontSharedMaterial = material;
        }

        return text;
    }
}
