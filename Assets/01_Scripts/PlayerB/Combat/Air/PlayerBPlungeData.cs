using UnityEngine;

// 급강하 베기 수치 한 세트 (모션, 착지 지점 고르기, 낙하 속도, 착지 충격)
// PlayerBPlunge가 이 에셋을 끼워 쓴다. 만들기: Create > PlayerB > Plunge Data
// 피해·범위는 임시값이다 (기획서에 수치 없음)
[CreateAssetMenu(fileName = "Plunge_PlayerB", menuName = "PlayerB/Plunge Data")]
public class PlayerBPlungeData : ScriptableObject
{
    [Header("Motion")]
    [Tooltip("공중에서 검을 치켜드는 모션 (재생하는 동안 공중에 멈춘다)")]
    [SerializeField] private string _inStateName = "Plunge_In";
    [SerializeField] private AnimationClip _inClip; // 길이를 읽어 InDuration에 맞춰 재생 속도를 정한다

    [Tooltip("내리꽂는 동안 반복하는 모션")]
    [SerializeField] private string _loopStateName = "Plunge_Loop";

    [Tooltip("착지 후 모션. 클립의 앞 OutPortion만 쓴다")]
    [SerializeField] private string _outStateName = "Plunge_Out";
    [SerializeField] private AnimationClip _outClip;

    [SerializeField, Min(0f)] private float _blendTime = 0.05f; // 앞 모션과 섞는 시간(초)

    [Header("Motion (한 클립으로)")]
    [Tooltip("채우면 위 상태 3개 대신 이 클립 하나를 구간으로 나눠 쓴다 (치켜들기 0~SlashStart, 돌진 SlashStart~SlashEnd, 착지 SlashEnd~OutEnd). 클립의 이동은 쓰지 않는다")]
    [SerializeField] private AnimationClip _attackClip;
    [Tooltip("클립에서 베기가 시작되는 지점 (0~1). 여기까지가 치켜들기")]
    [SerializeField, Range(0f, 1f)] private float _slashStart = 0.03f;
    [Tooltip("클립에서 베기가 끝나는 지점 (0~1). 돌진하는 동안 SlashStart~여기를 재생한다")]
    [SerializeField, Range(0f, 1f)] private float _slashEnd = 0.15f;
    [Tooltip("착지 뒤 재생을 끝낼 지점 (0~1)")]
    [SerializeField, Range(0f, 1f)] private float _outEnd = 0.25f;

    [Header("Pass Through")]
    [Tooltip("켜면 적 앞에 멈추지 않고 적을 통과해 적 뒤에 착지한다 (적을 등진 채로)")]
    [SerializeField] private bool _passThrough = false;
    [Tooltip("통과할 때 적 중심에서 이만큼(m) 지나간 자리에 착지한다")]
    [SerializeField, Min(0f)] private float _passDistance = 2f;

    [Header("Timing")]
    [Tooltip("검을 치켜드는 시간(초). 이 동안 공중에 멈춘다 (임시값)")]
    [SerializeField, Min(0.01f)] private float _inDuration = 0.25f;

    [Tooltip("착지 모션 클립 중 앞에서 몇 %만 쓸지 (0~1)")]
    [SerializeField, Range(0.05f, 1f)] private float _outPortion = 0.3f;

    [Tooltip("착지 모션의 이 지점(0~1)부터 후반 구간: 이동하면 끝나고, 다음 공격(2타)·회피로 끊을 수 있다")]
    [SerializeField, Range(0f, 1f)] private float _recoveryStart = 0.5f;

    [Header("Landing Point")]
    [Tooltip("휠 고정 대상이 없을 때 이 수평 거리(m) 안의 가장 가까운 적 쪽으로 내리꽂는다 (임시값)")]
    [SerializeField, Min(0f)] private float _searchRange = 8f;

    [Tooltip("적 쪽으로 갈 때 적 중심에서 이만큼(m) 앞에 내린다 (적 머리 위에 서지 않게)")]
    [SerializeField, Min(0f)] private float _stopDistance = 1.2f;

    [Tooltip("적이 없을 때 바로 아래에서 앞으로 이만큼(m) 나아가 내린다 (회피 거리 4.8보다 조금 길게)")]
    [SerializeField, Min(0f)] private float _forwardOffset = 6.5f;

    [Tooltip("수평으로 갈 수 있는 최대 거리(m). 휠 고정 대상이 멀면 이만큼만 간다")]
    [SerializeField, Min(0f)] private float _maxHorizontal = 8f;

    [Header("Dive")]
    [Tooltip("켜면 천천히 출발해 점점 빨라지며 착지한다 (E 검기처럼 가속이 붙어 \"팡\". 끝 속도가 평균의 2배)")]
    [SerializeField] private bool _accelerateDive = false;

    [Tooltip("높이와 상관없이 이 시간(초) 안에 착지한다 (높을수록 빨리 떨어진다)")]
    [SerializeField, Min(0.02f)] private float _maxDiveTime = 0.25f;

    [Tooltip("낮을 때도 이 속도(m/s)보다 느리게 떨어지지 않는다")]
    [SerializeField, Min(1f)] private float _minDiveSpeed = 20f;

    [Header("Impact")]
    [Tooltip("착지 순간 주변 적을 맞히는 반지름(m) (임시값)")]
    [SerializeField, Min(0f)] private float _impactRadius = 2.5f;

    [Tooltip("착지 피해 (임시값)")]
    [SerializeField, Min(0f)] private float _impactDamage = 20f;

    [Tooltip("착지에 맞은 적마다 쌓을 불 (일반 공격과 같이 10)")]
    [SerializeField, Min(0f)] private float _impactElementAmount = 10f;

    [Tooltip("벽으로 볼 레이어. 착지 중심과 적 사이에 벽이 있으면 맞지 않는다 (벽 레이어가 없어서 지금은 전부)")]
    [SerializeField] private LayerMask _impactWallMask = ~0;

    [Tooltip("착지 연출 (흔들림·멈칫). 비우면 연출 없음")]
    [SerializeField] private GameFeelProfile _impactFeel;

    [Tooltip("착지 지점에 만드는 이펙트. 비우면 만들지 않는다")]
    [SerializeField] private GameObject _impactEffect;

    [Tooltip("이펙트를 지우는 시간(초)")]
    [SerializeField, Min(0.1f)] private float _impactEffectLifetime = 2f;

    [Tooltip("내려꽂는 순간 낼 소리 (AudioManager 사용자 정의 탭의 이름). 비우면 없음")]
    [SerializeField] private string _impactSound = "B 급강하";

    [Tooltip("급강하하는 동안 B 몸에 붙어 따라다니는 이펙트 (교체 퇴장 때와 같은 불꽃). 착지하면 떼어 내고 서서히 꺼진다. 비우면 없음")]
    [SerializeField] private GameObject _bodyEffect;

    [Tooltip("몸 이펙트를 떼어 낸 뒤 지우기까지의 시간(초) (남은 불꽃이 사라질 시간)")]
    [SerializeField, Min(0.1f)] private float _bodyEffectLifetime = 1f;

    [Tooltip("착지 피해에 맞은 적마다 몸 가운데에 만드는 피격 이펙트 (Fire hit). 비우면 만들지 않는다")]
    [SerializeField] private GameObject _hitEffect;

    [Tooltip("피격 이펙트 크기 배율")]
    [SerializeField, Min(0.01f)] private float _hitEffectScale = 1f;

    [Tooltip("피격 이펙트를 지우는 시간(초)")]
    [SerializeField, Min(0.1f)] private float _hitEffectLifetime = 1.5f;

    public string InStateName => _inStateName;
    public AnimationClip InClip => _inClip;
    public string LoopStateName => _loopStateName;
    public string OutStateName => _outStateName;
    public AnimationClip OutClip => _outClip;
    public float BlendTime => _blendTime;
    public AnimationClip AttackClip => _attackClip;
    public float SlashStart => _slashStart;
    public float SlashEnd => _slashEnd;
    public bool PassThrough => _passThrough;
    public bool AccelerateDive => _accelerateDive;
    public float PassDistance => _passDistance;
    public float InDuration => _inDuration;
    public float OutPortion => _outPortion;
    public float RecoveryStart => _recoveryStart;
    public float SearchRange => _searchRange;
    public float StopDistance => _stopDistance;
    public float ForwardOffset => _forwardOffset;
    public float MaxHorizontal => _maxHorizontal;
    public float MaxDiveTime => _maxDiveTime;
    public float MinDiveSpeed => _minDiveSpeed;
    public float ImpactRadius => _impactRadius;
    public float ImpactDamage => _impactDamage;
    public float ImpactElementAmount => _impactElementAmount;
    public LayerMask ImpactWallMask => _impactWallMask;
    public GameFeelProfile ImpactFeel => _impactFeel;
    public GameObject ImpactEffect => _impactEffect;
    public float ImpactEffectLifetime => _impactEffectLifetime;
    public string ImpactSound => _impactSound;
    public GameObject BodyEffect => _bodyEffect;
    public float BodyEffectLifetime => _bodyEffectLifetime;
    public GameObject HitEffect => _hitEffect;
    public float HitEffectScale => _hitEffectScale;
    public float HitEffectLifetime => _hitEffectLifetime;

    // 착지 모션을 실제로 재생하는 시간(초). 한 클립이면 SlashEnd~OutEnd, 아니면 착지 클립의 앞 OutPortion. 클립이 없으면 0.5초
    public float OutDuration
    {
        get
        {
            if (_attackClip != null) return Mathf.Max(0.05f, (_outEnd - _slashEnd) * _attackClip.length);

            return _outClip != null ? _outClip.length * _outPortion : 0.5f;
        }
    }

    // 세 모션의 상태 이름이 채워져 있는가
    public bool IsValid()
    {
        return !string.IsNullOrEmpty(_inStateName)
            && !string.IsNullOrEmpty(_loopStateName)
            && !string.IsNullOrEmpty(_outStateName);
    }
}
