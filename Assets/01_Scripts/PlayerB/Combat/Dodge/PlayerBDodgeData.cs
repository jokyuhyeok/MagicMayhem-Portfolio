using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

// 회피 수치 한 세트 (모션, 거리, 시간, 횟수, 쿨타임)
// PlayerBDodge가 이 에셋을 끼워 쓴다. 만들기: Create > PlayerB > Dodge Data
// 시간 비율 칸(0~1)은 모두 회피 한 번의 길이(Duration 또는 BackDuration) 대비 비율이다
[CreateAssetMenu(fileName = "Dodge_PlayerB", menuName = "PlayerB/Dodge Data")]
public class PlayerBDodgeData : ScriptableObject
{
    // 극한 회피 수치 (흐름은 PlayerBPerfectDodge)
    // 회피 무적 구간에서 공격을 막으면 → 빛 터짐 + 월드 슬로우 + 회피를 "뒤로 한 바퀴 도는" 모션으로 바꾼다 (B도 같이 느리게 → 잔상이 흐르는 게 보인다)
    // → 회피가 끝나면 B만 실제 시간, 슬로우가 풀릴 때까지가 유효 시간. 그 안에 좌클릭하면 강화 공격, 끝나면 다음 좌클릭은 2타
    [Serializable]
    public class PerfectDodge
    {
        [Tooltip("켜면 무적 구간에서 공격을 막았을 때 극한 회피가 된다")]
        public bool Enabled = true;

        [Tooltip("월드 시간 배율 (0.3 = 30% 속도). B는 실제 시간으로 움직인다")]
        [Range(0f, 1f)] public float WorldSlowScale = 0.3f;

        [Tooltip("슬로우 우선순위. 높을수록 다른 시간 연출(히트스톱)을 이긴다")]
        public int SlowPriority = 20;

        [Tooltip("강화 공격 동안의 월드 시간 배율. 더 낮추면 적이 거의 멈춘 채로 B만 빠르게 베는 대비가 커진다 (B는 계속 실제 시간)")]
        [Range(0f, 1f)] public float CounterWorldSlowScale = 0.1f;

        [Tooltip("강화 유효 시간(초, 실제 시간, 막은 순간부터). 이 동안 몸이 빛나고 좌클릭하면 강화 공격 (A의 '강화 유지 시간')")]
        [Min(0.1f)] public float WindowTime = 3f;

        [Tooltip("월드 슬로우 유지 시간(초, 실제 시간, 막은 순간부터). 지나면 ResumeTime 동안 원래 속도로 (A의 '슬로우 유지 시간')")]
        [Min(0f)] public float SlowDuration = 1.5f;

        [Tooltip("슬로우가 풀릴 때 원래 속도로 돌아오는 시간(초, 실제 시간)")]
        [Min(0f)] public float ResumeTime = 0.2f;

        [Header("Flip (막은 순간 바뀌는 모션)")]
        [Tooltip("막은 순간 회피를 이 Animator 상태로 바꾼다 (뒤로 한 바퀴 돌며 물러나 착지). 비우면 원래 회피 그대로")]
        public string FlipStateName = "Dodge_PerfectFlip";

        [Tooltip("뒤로 도는 클립 (jump01_inplace를 거꾸로 저장한 것). 길이를 읽어 FlipDuration에 맞춰 재생 속도를 정한다")]
        public AnimationClip FlipClip;

        [Tooltip("클립의 이 지점(0~1)부터 재생")]
        [Range(0f, 1f)] public float FlipClipStart = 0f;

        [Tooltip("클립의 이 지점(0~1)에서 끝 (착지)")]
        [Range(0f, 1f)] public float FlipClipEnd = 1f;

        [Tooltip("회피 모션에서 도는 모션으로 섞는 시간(초)")]
        [Min(0f)] public float FlipBlendTime = 0.05f;

        [Tooltip("도는 모션 길이(초, 월드 시간: 슬로우 동안 B도 같이 느리므로 실제로는 이 값 / WorldSlowScale)")]
        [Min(0.05f)] public float FlipDuration = 0.45f;

        [Tooltip("도는 동안 몸 뒤쪽으로 물러나는 거리(m)")]
        [Min(0f)] public float FlipDistance = 2.5f;

        [Tooltip("시간(0~1)에 따라 거리의 몇 %를 왔는지. 마지막 값이 1이어야 FlipDistance만큼 간다")]
        public AnimationCurve FlipMoveCurve = new AnimationCurve(new Keyframe(0f, 0f, 1.5f, 1.5f), new Keyframe(1f, 1f, 0.3f, 0.3f));

        [Tooltip("이 지점(0~1)부터 착지로 보고 끊을 수 있다 → 기억해 둔 좌클릭이 있으면 여기서 바로 돌진한다")]
        [Range(0f, 1f)] public float FlipRecoveryStart = 0.9f;

        // 도는 모션을 쓸 수 있는가
        public bool HasFlip => !string.IsNullOrEmpty(FlipStateName);

        [Tooltip("막은 순간 회피 방향으로 한 번 더 밀어 주는 속도(m/s, A의 '뒤로 빠지는 추가 힘'). 0이면 없음. 도는 모션(Flip)을 쓸 때는 쓰지 않는다")]
        [Min(0f)] public float RollBoost = 14f;

        [Tooltip("추가로 미는 속도가 줄어드는 시간(초). 대략 RollBoost × 이 값만큼(m) 더 밀린다")]
        [Min(0.01f)] public float RollBoostTime = 0.15f;

        [Tooltip("유효 시간 동안 이동 속도 배율")]
        [Min(1f)] public float MoveSpeedBoost = 1.3f;

        [Tooltip("막는 순간 한 번 내는 흔들림·시야각 연출. 시간 연출은 위 슬로우가 맡으므로 이 에셋의 시간은 0으로 둔다. 비우면 없음")]
        public GameFeelProfile EvadeFeel;

        [Tooltip("슬로우 동안 화면 표시 (채도·비네트 등 후처리 Volume Profile). 회피 때 최대 → 유효 시간 끝·강화 공격이 맞는 순간으로 갈수록 서서히 원래대로. 비우면 없음 (B 카메라의 Post Processing이 켜져 있어야 보인다)")]
        public VolumeProfile SlowScreenProfile;

        [Tooltip("유효 시간 동안 칼에 켜지는 빛 색 (좌클릭하면 강화 공격이라는 표시)")]
        public Color GlowColor = new Color(1f, 0.45f, 0.1f, 1f);

        [Tooltip("칼 빛 세기")]
        [Min(0f)] public float GlowIntensity = 6f;

        [Tooltip("칼 빛이 닿는 거리(m)")]
        [Min(0.1f)] public float GlowRange = 2.5f;

        [Tooltip("막는 순간 B 몸에서 터지는 빛 이펙트. 비우면 없음")]
        public GameObject FlashEffect;

        [Tooltip("빛 이펙트를 낼 높이(m, B 발 기준)")]
        public float FlashHeight = 1f;

        [Tooltip("빛 이펙트 크기 배율")]
        [Min(0.01f)] public float FlashScale = 1f;

        [Tooltip("빛 이펙트를 지우는 시간(초, 실제 시간)")]
        [Min(0.1f)] public float FlashLifetime = 1.5f;
    }

    [Header("Motion")]
    [Tooltip("이동 입력이 있을 때: 그 방향으로 몸을 돌리고 이 Animator 상태를 재생한다")]
    [SerializeField] private string _frontStateName = "Dodge_Front";
    [SerializeField] private AnimationClip _frontClip; // 길이를 읽어 Duration에 맞춰 재생 속도를 정한다

    [Tooltip("이동 입력이 없을 때 (뒤로 회피) 재생할 Animator 상태")]
    [SerializeField] private string _backStateName = "Dodge_Back";
    [SerializeField] private AnimationClip _backClip;

    [Tooltip("켜면: 뒤로 회피할 때 먼저 뒤돌아 미끄러지고, 모션의 회전으로 다시 앞을 본다 (뒤돌기 클립용. 클립의 회전 Bake Into Pose가 꺼져 있어야 한다)\n끄면: 몸 방향 그대로 뒤로 물러난다 (뒷걸음 클립용)")]
    [SerializeField] private bool _backTurnAround = true;

    [SerializeField, Min(0f)] private float _blendTime = 0.05f; // 앞 모션과 섞는 시간(초)

    [Header("Move")]
    [Tooltip("앞 회피 한 번의 길이(초). 모션도 이 시간에 맞춰 빨라지거나 느려진다 (임시값)")]
    [SerializeField, Min(0.05f)] private float _duration = 0.5f;

    [Tooltip("뒤 회피 한 번의 길이(초). 뒤돌기가 들어가 앞 회피보다 길게 둔다 (임시값)")]
    [SerializeField, Min(0.05f)] private float _backDuration = 0.75f;

    [Tooltip("회피로 움직이는 거리(m) (임시값)")]
    [SerializeField, Min(0f)] private float _distance = 3.5f;

    [Tooltip("시간(0~1)에 따라 거리의 몇 %를 왔는지. 마지막 값이 1이어야 Distance만큼 간다")]
    [SerializeField] private AnimationCurve _moveCurve = new AnimationCurve(new Keyframe(0f, 0f, 2f, 2f), new Keyframe(1f, 1f, 0f, 0f));

    [Header("Air")]
    [Tooltip("공중 회피 때 재생할 Animator 상태. 입력 방향(없으면 정면)으로 몸을 돌리고 이 모션으로 미끄러진다")]
    [SerializeField] private string _airStateName = "Dodge_Air";
    [SerializeField] private AnimationClip _airClip; // 길이를 읽어 AirDuration에 맞춰 재생 속도를 정한다

    [Tooltip("공중 회피 한 번의 길이(초) (임시값)")]
    [SerializeField, Min(0.05f)] private float _airDuration = 0.45f;

    [Tooltip("공중 회피로 움직이는 수평 거리(m). 땅보다 짧게 둔다 (임시값)")]
    [SerializeField, Min(0f)] private float _airDistance = 3.5f;

    [Header("Timing (0~1)")]
    [Tooltip("이 지점부터 후반 구간: 이동하면 끝나고, 공격·다음 회피로 끊을 수 있다")]
    [SerializeField, Range(0f, 1f)] private float _recoveryStart = 0.65f;

    [Tooltip("공격을 맞지 않는 구간 (피격 시스템이 IsInvincible로 읽는다)")]
    [SerializeField, Range(0f, 1f)] private float _invincibleStart = 0.05f;
    [SerializeField, Range(0f, 1f)] private float _invincibleEnd = 0.6f;

    [Header("Chain")]
    [Tooltip("연속으로 쓸 수 있는 횟수. 이만큼 쓰면 마지막 회피가 끝난 뒤 대기(Cooldown)가 시작된다")]
    [FormerlySerializedAs("_charges")] // 예전 이름(칸 방식). 에셋에 넣어 둔 값을 그대로 가져온다
    [SerializeField, Min(1)] private int _maxChain = 2;

    [Tooltip("회피가 끝난 뒤 이 시간(초) 안에 다시 피하면 연속으로 센다. 지나면 횟수가 처음으로 돌아간다 (임시값)")]
    [SerializeField, Min(0f)] private float _chainWindow = 0.4f;

    [Tooltip("연속 횟수를 다 쓴 뒤의 대기 시간(초). 마지막 회피가 끝나는 순간부터 센다 (임시값)")]
    [SerializeField, Min(0f)] private float _cooldown = 0.8f;

    [Header("Perfect Dodge")]
    [Tooltip("극한 회피: 무적 구간에서 공격을 막으면 슬로우 연출 + 회피 끝에 추가 모션")]
    [SerializeField] private PerfectDodge _perfect = new PerfectDodge();

    public string FrontStateName => _frontStateName;
    public AnimationClip FrontClip => _frontClip;
    public string BackStateName => _backStateName;
    public AnimationClip BackClip => _backClip;
    public bool BackTurnAround => _backTurnAround;
    public string AirStateName => _airStateName;
    public AnimationClip AirClip => _airClip;
    public float AirDuration => _airDuration;
    public float AirDistance => _airDistance;
    public float BlendTime => _blendTime;
    public float Duration => _duration;
    public float BackDuration => _backDuration;
    public float Distance => _distance;
    public AnimationCurve MoveCurve => _moveCurve;
    public float RecoveryStart => _recoveryStart;
    public float InvincibleStart => _invincibleStart;
    public float InvincibleEnd => _invincibleEnd;
    public int MaxChain => _maxChain;
    public float ChainWindow => _chainWindow;
    public float Cooldown => _cooldown;
    public PerfectDodge Perfect => _perfect;

    // 두 모션의 상태 이름과 이동 커브가 채워져 있는가
    public bool IsValid()
    {
        if (string.IsNullOrEmpty(_frontStateName) || string.IsNullOrEmpty(_backStateName)) return false;

        return _moveCurve != null && _moveCurve.length > 0;
    }
}
