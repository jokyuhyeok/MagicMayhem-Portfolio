using TMPro;
using UnityEngine;

// 플로팅 데미지의 색, 크기, 연출 값. Resources/FloatingDamageSettings 에셋 하나에 모은다 (에셋이 없으면 아래 기본값으로 동작한다).
// 숫자는 적 한 명당 하나로 합쳐 보여 주고, 맞는 동안 숫자만 올라간다. 위치는 움직이지 않는다.
[CreateAssetMenu(fileName = "FloatingDamageSettings", menuName = "Combat/Floating Damage Settings")]
public class FloatingDamageSettings : ScriptableObject
{
    public const string ResourceName = "FloatingDamageSettings";

    [Header("글꼴")]
    [Tooltip("숫자와 문구에 쓸 TMP 폰트 에셋. 비워 두면 TMP 기본 폰트를 쓴다. 문구가 영어라 숫자와 알파벳이 있는 폰트면 된다")]
    [SerializeField] private TMP_FontAsset _font;

    [Header("속성별 색")]
    [SerializeField] private Color _noneColor = Color.white;
    [SerializeField] private Color _lightningColor = new Color(0.80f, 0.30f, 1f);
    [SerializeField] private Color _fireColor = new Color(1f, 0.55f, 0.10f);
    [Tooltip("주변 전체 방사 피해의 숫자 색 (일반 번개 보라보다 조금 진하고 차가운 보라)")]
    [SerializeField] private Color _areaColor = new Color(0.62f, 0.22f, 0.95f);
    [Tooltip("치명타일 때 숫자 색 (속성 색에서 이 색으로 섞였다가 돌아온다)")]
    [SerializeField] private Color _critColor = new Color(1f, 0.86f, 0.35f);
    [SerializeField, Min(0.05f)] private float _critTintTime = 0.5f;

    [Header("숫자 얼굴색 (피해가 작을수록 약한 색, 클수록 강한 색)")]
    [Tooltip("번개·속성 없음·방사 피해의 숫자 색. 약한 피해 쪽 (연보라)")]
    [SerializeField] private Color _faceWeakColor = new Color(0.86f, 0.76f, 1f);
    [Tooltip("번개·속성 없음·방사 피해의 숫자 색. 강한 피해 쪽 (진보라)")]
    [SerializeField] private Color _faceStrongColor = new Color(0.62f, 0.22f, 0.72f);
    [Tooltip("불 속성 피해의 숫자 색. 약한 피해 쪽 (밝은 주황)")]
    [SerializeField] private Color _fireFaceWeakColor = new Color(1f, 0.74f, 0.32f);
    [Tooltip("불 속성 피해의 숫자 색. 강한 피해 쪽 (진한 빨강)")]
    [SerializeField] private Color _fireFaceStrongColor = new Color(0.92f, 0.16f, 0.08f);

    [Header("크기 (합쳐진 총 피해량이 클수록 크게)")]
    [Tooltip("기본 크기의 숫자 높이가 화면 높이에서 차지하는 비율. 거리와 상관없이 화면에서 같은 크기로 보인다")]
    [SerializeField, Range(0.01f, 0.15f)] private float _screenHeightFraction = 0.03f;
    [Tooltip("총 피해가 이 값 이하면 가장 작은 크기")]
    [SerializeField, Min(0f)] private float _smallDamage = 8f;
    [Tooltip("총 피해가 이 값 이상이면 가장 큰 크기")]
    [SerializeField, Min(1f)] private float _largeDamage = 120f;
    [SerializeField, Min(0.1f)] private float _smallScale = 1f;
    [SerializeField, Min(0.1f)] private float _largeScale = 1.8f;
    [Tooltip("처치한 순간 숫자 크기에 곱하는 배율")]
    [SerializeField, Min(0.1f)] private float _killScale = 1.4f;

    [Header("등장과 사라짐 (위치는 움직이지 않는다)")]
    [Tooltip("나타나는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.01f)] private float _fadeInTime = 0.1f;
    [Tooltip("나타날 때 시작 크기 (1이면 크기 변화 없음)")]
    [SerializeField, Range(0.3f, 1f)] private float _appearScale = 0.75f;
    [Tooltip("마지막으로 맞은 뒤 숫자가 그대로 보이는 시간(초). 이 안에 또 맞으면 합쳐진다")]
    [SerializeField, Min(0.1f)] private float _holdTime = 0.7f;
    [Tooltip("사라지는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float _fadeOutTime = 0.4f;
    [Tooltip("사라질 때 끝 크기")]
    [SerializeField, Range(0.3f, 1.2f)] private float _fadeOutScale = 0.92f;
    [Tooltip("한 발씩 따로 보이는 숫자가 그대로 보이는 시간(초)")]
    [SerializeField, Min(0.1f)] private float _singleHoldTime = 0.55f;
    [Tooltip("처치했을 때 숫자가 그대로 보이는 시간(초)")]
    [SerializeField, Min(0.1f)] private float _killHoldTime = 1.1f;
    [Tooltip("숫자가 올라가는 빠르기 (클수록 빨리 따라붙는다)")]
    [SerializeField, Min(1f)] private float _countSpeed = 20f;

    [Header("맞을 때마다 튕기는 정도")]
    [Tooltip("작은 피해, 큰 피해일 때 튕김 크기 (0.1이면 10% 커졌다 돌아온다)")]
    [SerializeField, Min(0f)] private float _punchMin = 0.06f;
    [SerializeField, Min(0f)] private float _punchMax = 0.22f;
    [SerializeField, Min(0.02f)] private float _punchTime = 0.14f;
    [SerializeField, Min(0f)] private float _critPunch = 0.4f;
    [SerializeField, Min(0f)] private float _burstPunch = 0.35f;
    [SerializeField, Min(0f)] private float _killPunch = 0.6f;

    [Header("표시 문구 (숫자 위에 작게)")]
    [SerializeField] private string _weakLabel = "WEAK";
    [SerializeField] private string _resistLabel = "RESIST";
    [SerializeField] private string _burstLabel = "BURST";
    [SerializeField] private Color _weakColor = new Color(1f, 0.62f, 0.2f);
    [SerializeField] private Color _resistColor = new Color(0.6f, 0.7f, 0.85f);

    [Header("면역 문구 (약점 속성이 아닌 명중)")]
    [SerializeField] private string _immuneLabel = "면역";
    [SerializeField] private Color _immuneColor = new Color(0.75f, 0.78f, 0.85f);
    [Tooltip("면역 문구에 쓸 TMP 폰트. 한글이 있는 폰트를 넣는다. 비워 두면 숫자 폰트를 쓴다")]
    [SerializeField] private TMP_FontAsset _immuneFont;
    [Tooltip("같은 대상에게 면역 문구를 다시 띄우기까지의 최소 간격(초). 연사할 때 문구가 쌓이지 않게 한다")]
    [SerializeField, Min(0f)] private float _immuneInterval = 0.35f;

    [Header("위치")]
    [Tooltip("적 머리 꼭대기에서 위로 띄우는 높이(m)")]
    [SerializeField, Min(0f)] private float _headOffset = 0.2f;
    [Tooltip("한 발씩 따로 보이는 숫자를 처음 놓을 때 맞은 곳에서 흩는 폭(m). 놓인 뒤에는 움직이지 않는다. 연사해도 숫자가 겹치지 않게 한다")]
    [SerializeField, Min(0f)] private float _singleSpread = 0.25f;

    [Header("게임필")]
    [Tooltip("한 대가 이 피해량 이상이거나 치명타이면 큰 피해 게임필을 낸다")]
    [SerializeField, Min(1f)] private float _bigHitDamage = 40f;
    [Tooltip("큰 피해일 때 낼 게임필 (카메라 흔들림 등). 비워 두면 없다")]
    [SerializeField] private GameFeelProfile _bigHitFeel;
    [Tooltip("속성 폭발이 났을 때 낼 게임필. 비워 두면 없다")]
    [SerializeField] private GameFeelProfile _burstFeel;
    [Tooltip("적을 처치했을 때 낼 게임필 (짧은 멈춤과 흔들림 등). 비워 두면 없다")]
    [SerializeField] private GameFeelProfile _killFeel;

    public TMP_FontAsset Font => _font;
    public Color CritColor => _critColor;
    public Color AreaColor => _areaColor;
    public float CritTintTime => _critTintTime;
    public float ScreenHeightFraction => _screenHeightFraction;
    public float KillScale => _killScale;
    public float FadeInTime => _fadeInTime;
    public float AppearScale => _appearScale;
    public float HoldTime => _holdTime;
    public float FadeOutTime => _fadeOutTime;
    public float FadeOutScale => _fadeOutScale;
    public float KillHoldTime => _killHoldTime;
    public float SingleHoldTime => _singleHoldTime;
    public float SingleSpread => _singleSpread;
    public float CountSpeed => _countSpeed;
    public float PunchTime => _punchTime;
    public float CritPunch => _critPunch;
    public float BurstPunch => _burstPunch;
    public float KillPunch => _killPunch;
    public string WeakLabel => _weakLabel;
    public string ResistLabel => _resistLabel;
    public string BurstLabel => _burstLabel;
    public Color WeakColor => _weakColor;
    public Color ResistColor => _resistColor;
    public string ImmuneLabel => _immuneLabel;
    public Color ImmuneColor => _immuneColor;
    public TMP_FontAsset ImmuneFont => _immuneFont != null ? _immuneFont : _font;
    public float ImmuneInterval => _immuneInterval;
    public float HeadOffset => _headOffset;
    public float BigHitDamage => _bigHitDamage;
    public GameFeelProfile BigHitFeel => _bigHitFeel;
    public GameFeelProfile BurstFeel => _burstFeel;
    public GameFeelProfile KillFeel => _killFeel;

    public Color GetColor(DamageElement element)
    {
        switch (element)
        {
            case DamageElement.Lightning: return _lightningColor;
            case DamageElement.Fire: return _fireColor;
            default: return _noneColor;
        }
    }

    // 속성에 따른 숫자 얼굴색 한 쌍. 불 속성은 주황에서 빨강, 나머지는 연보라에서 진보라. 방사 피해는 속성과 상관없이 보라 쪽을 쓴다
    public void GetFaceColors(DamageElement element, bool area, out Color weak, out Color strong)
    {
        if (element == DamageElement.Fire && !area)
        {
            weak = _fireFaceWeakColor;
            strong = _fireFaceStrongColor;
            return;
        }

        weak = _faceWeakColor;
        strong = _faceStrongColor;
    }

    // 합쳐진 총 피해량에 따른 크기 배율 (작을수록 작게, 클수록 크게)
    public float GetScale(float total)
    {
        float t = Mathf.InverseLerp(_smallDamage, Mathf.Max(_smallDamage + 1f, _largeDamage), total);
        return Mathf.Lerp(_smallScale, _largeScale, t);
    }

    // 한 대의 피해량에 따른 튕김 크기
    public float GetPunch(float amount)
    {
        return Mathf.Lerp(_punchMin, _punchMax, Mathf.InverseLerp(0f, _bigHitDamage, amount));
    }
}
