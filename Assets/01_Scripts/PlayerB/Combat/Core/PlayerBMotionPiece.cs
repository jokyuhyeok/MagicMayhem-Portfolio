using System;
using UnityEngine;
using UnityEngine.Serialization;

// 조각 동안 B가 어떻게 움직이는지 (조각마다 하나만 고른다)
public enum PlayerBPieceMove
{
    RootMotion, // 애니메이션 발 움직임만큼 (RootMotionScale 배율, 0이면 제자리)
    Approach,   // 타겟과 정한 거리(Distance)가 되도록 곧장 다가가거나 물러난다 (스킬)
    Orbit,      // 타겟을 중심으로 타원을 그리며 돈다 (스킬)
    Dash,       // 타겟 옆(SideOffset)을 스치며 반대편으로 Distance만큼 지나간다 (스킬). 데이터에 번호로 저장되므로 새 방식은 맨 뒤에
    Backstep,   // 타겟에게서 지금 자리보다 Distance만큼 더 멀어진다 (스킬). 타겟을 본 채로
    BackstepTo, // 타겟에게서 Distance 거리에 착지하도록 물러난다 (어디서 쓰든 같은 거리. 이미 멀면 MinBackstep만큼만, E: 뒤로 점프)
    Blink       // Blinks의 시점마다 타겟 주변 정한 자리로 순간이동한다 (스킬. E: 돌진 베기, 납도 자리로 점프)
}

// 판정 구간 동안 무엇으로 맞히는지
public enum PlayerBPieceHitShape
{
    Sword, // 칼날 캡슐 (칼이 실제로 닿아야 맞는다)
    Path,  // B가 지나간 길 캡슐 (돌진처럼 빠르게 지나가며 베는 조각용. 굵기 PathRadius)
    Sector // B 앞 부채꼴 (판정 구간마다 반경·각도). 칼이 닿지 않아도 범위 안이면 맞는다. 데이터에 번호로 저장되므로 새 값은 맨 뒤에
}

// 조각이 시작될 때 몸 방향
public enum PlayerBPieceFacing
{
    Keep,           // 그대로
    Target,         // 타겟을 본다
    AwayFromTarget  // 타겟을 등진다
}

// 모션 조각 하나 = Animator 상태 하나를 어디부터 어디까지, 얼마나 빠르게 재생할지
// 일반 공격의 한 타, 스킬 하나는 이 조각 여러 개를 이어 붙여 만든다 (재생은 PlayerBPiecePlayer)
//
// 비율 값(ClipStart, ClipEnd, 판정 구간, 연출 시점)은 모두 "클립 전체 길이 기준 0~1"이다
// → Animator 미리보기의 % 위치와 같다
// 속도: Speed 하나로 일정하게, 또는 SpeedCurve로 조각 안에서 빨라졌다 느려졌다 하게 (준비는 느리게, 베기는 빠르게)
[Serializable]
public class PlayerBMotionPiece
{
    // --------------------- 재생 ------------------------------------------------------

    [Tooltip("(예비) Animator 상태 이름. 보통은 아래 Clip을 공용 상태 ActionSlot_0~2에 끼워 재생하므로 쓰지 않는다. Animator에 공용 상태가 없을 때만 이 이름으로 재생한다 (11/25)")]
    public string StateName = "Attack1_A";

    [Tooltip("재생할 클립. 여기 넣기만 하면 Animator를 고치지 않아도 재생된다 (공용 상태에 끼워 재생). 길이도 여기서 읽는다")]
    public AnimationClip Clip;

    [FormerlySerializedAs("StartTime")]
    [Tooltip("클립의 몇 % 지점부터 재생할지 (준비 동작 건너뛰기, 앞 조각과 자세 맞추기)")]
    [Range(0f, 0.95f)] public float ClipStart = 0f;

    [FormerlySerializedAs("EndTime")]
    [Tooltip("클립의 몇 % 지점에서 이 조각을 끝내고 다음 조각으로 넘길지")]
    [Range(0.05f, 1f)] public float ClipEnd = 1f;

    [FormerlySerializedAs("CrossFade")]
    [Tooltip("앞 모션과 섞는 시간(초)")]
    [Min(0f)] public float BlendTime = 0.05f;

    [Tooltip("재생 속도 배율. 1 = 원래 속도, 1.5 = 1.5배 빠르게")]
    [Min(0.1f)] public float Speed = 1f;

    [Tooltip("조각 안에서 속도를 오르내리는 곡선 (리듬). 가로 = 조각 진행 0~1 (ClipStart~ClipEnd), 세로 = Speed에 곱하는 배율. 비워 두면 Speed 그대로")]
    public AnimationCurve SpeedCurve = new AnimationCurve();

    [Tooltip("ClipEnd에 닿은 뒤 그 자세를 유지하는 시간(초). 0이면 바로 다음 조각으로 (돌진 뒤 자세 잡기 등)")]
    [Min(0f)] public float HoldTime = 0f;

    [Tooltip("자세를 유지하는 동안의 재생 속도 (Speed에 곱한다). 0 = 완전히 멈춤, 0.1 = 아주 느리게 이어서 움직인다")]
    [Range(0f, 1f)] public float HoldSpeed = 0.1f;

    // --------------------- 이동 ------------------------------------------------------

    [FormerlySerializedAs("Move")]
    [Tooltip("이 조각 동안 어떻게 움직일지. RootMotion = 발 움직임만큼 / Approach·Orbit·Dash = 타겟 기준으로 코드가 움직임(스킬)")]
    public PlayerBPieceMove Movement = PlayerBPieceMove.RootMotion;

    [Tooltip("RootMotion: 발 움직임 배율. 0 = 제자리, 1 = 클립 그대로, 0.5 = 절반만")]
    [Min(0f)] public float RootMotionScale = 1f;

    [Tooltip("RootMotion: 켜면 옆으로 밀리는 이동은 버리고 앞뒤로만 간다 (옆으로 새서 적을 빗나가는 것 방지)")]
    public bool RootMotionForwardOnly = false;

    [Tooltip("켜면 모션 속 좌우 회전을 몸 방향에 그대로 적용한다 (클립의 Root Transform Rotation이 Bake Into Pose가 아니어야 한다). 모션이 몸을 돌려 놓은 만큼 실제로도 돌아서, 다음 조각이 다시 돌지 않는다 (E: slash4 역재생)")]
    public bool UseRootRotation = false;

    // --------------------- 판정·연출 ---------------------------------------------------

    [Tooltip("칼 판정 구간들 (한 번 베기 = 구간 하나). 구간마다 피해량과 타격 연출을 따로 정한다")]
    public PlayerBHitWindow[] HitWindows;

    [Tooltip("판정 구간 동안 무엇으로 맞히는지. Sword = 칼날 / Path = B가 지나간 길 (돌진 조각) / Sector = B 앞 부채꼴 (판정 구간의 Sector 칸)")]
    public PlayerBPieceHitShape HitShape = PlayerBPieceHitShape.Sword;

    [Tooltip("Path: 지나간 길 판정의 굵기(반지름, m). SideOffset보다 커야 옆으로 스친 적이 맞는다")]
    [Min(0.1f)] public float PathRadius = 1.2f;

    [FormerlySerializedAs("Cues")]
    [Tooltip("맞히지 않아도 정한 시점에 낼 연출 (착지 흔들림 등)")]
    public FeelCue[] TimedFeels;

    [Tooltip("정한 시점에 낼 이펙트들 (휘두르는 순간의 불꽃 베기 등). B 몸 기준 위치·회전")]
    public PlayerBEffectCue[] Effects;

    // --------------------- 스킬 전용 (일반 공격은 쓰지 않음) -----------------------------

    [Header("Skill Only")]
    [Tooltip("조각이 시작될 때 몸 방향. Keep = 그대로 / Target = 타겟을 본다 / AwayFromTarget = 타겟을 등진다")]
    public PlayerBPieceFacing Facing = PlayerBPieceFacing.Keep;

    [Tooltip("Facing 방향으로 도는 속도(도/초). 0 = 조각이 시작될 때 바로 돈다 / 360 = 1초에 한 바퀴 빠르기로 서서히 돈다 (E: 물러난 뒤 적을 등지며 검 넣기)")]
    [Min(0f)] public float TurnSpeed = 0f;

    [Tooltip("TurnSpeed로 서서히 돌 때 켜면 왼쪽이 더 가까워도 항상 오른쪽(시계 방향)으로 돈다 (E: 오른쪽으로 몸을 연 채 물러났으니 그대로 오른쪽으로 돌아서기)")]
    public bool TurnRight = false;

    [Tooltip("Approach: 조각이 끝날 때 타겟과의 거리(m) / Orbit: 타원의 옆(좌우) 반지름(m) / Dash: 타겟을 지나 반대편으로 더 가는 거리(m) / Backstep: 뒤로 물러날 거리(m) / BackstepTo: 착지할 때 타겟과의 거리(m) / Blink: 순간이동할 자리의 타겟과의 거리(m, 줄마다 따로 정할 수 있다)")]
    [Min(0.5f)] public float Distance = 1.8f;

    [Tooltip("BackstepTo: 이미 Distance보다 멀리 있을 때 최소로 물러날 거리(m) (앞으로 끌려가지 않게)")]
    [Min(0f)] public float MinBackstep = 2f;

    [Tooltip("Dash: 타겟 중심에서 옆으로 비켜 지나가는 거리(m). 0이면 타겟을 정면으로 뚫고 지나간다 (몸에 막힌다)")]
    [Min(0f)] public float SideOffset = 1f;

    [Tooltip("Dash: 적 옆 지점에서 거의 멈추는 길이 (돌진 진행 0~1 중). 0이면 멈추지 않고 한 번에 쭉 간다. 0.25 = 돌진 시간의 1/4 동안 브레이크 (Q: 두 박자 대시)")]
    [Range(0f, 0.6f)] public float DashBrakeTime = 0f;

    [Tooltip("Dash: 돌진 진행 몇 % 지점에 적 옆에 닿아 브레이크를 거는가 (0~1). 그 전까지는 감속하며 다가가고, 브레이크 뒤에는 바로 최고 속도로 빠져나간다")]
    [Range(0.1f, 0.9f)] public float DashBrakeAt = 0.45f;

    [Tooltip("Orbit: 타원의 앞뒤 반지름(m). 0이면 조각이 시작될 때의 거리 그대로")]
    [Min(0f)] public float OrbitDepth = 0f;

    [FormerlySerializedAs("DistanceReach")]
    [Tooltip("조각 진행 중 몇 % 지점에 목표 거리에 도착할지 (0~1). 그 뒤로는 거리 유지")]
    [Range(0.05f, 1f)] public float ReachAt = 1f;

    [Tooltip("Approach·Backstep·BackstepTo: 이동 빠르기 곡선. 1 = 처음부터 끝까지 같은 빠르기, 클수록 처음에 확 튀어나가고 도착할 때 서서히 멈춘다 (3 = 촤아악 밀려나는 느낌)")]
    [Range(1f, 6f)] public float MoveEase = 1f;

    [Tooltip("Orbit: 도는 각도. 360 = 왼쪽으로 한 바퀴, 음수 = 오른쪽")]
    public float OrbitAngle = 360f;

    [Tooltip("Blink: 순간이동할 시점과 자리들 (시점 순서대로)")]
    public PlayerBBlinkCue[] Blinks;

    [FormerlySerializedAs("CameraCues")]
    [Tooltip("이 조각 동안 카메라 구도를 바꿀 시점들. 비워 두면 앞 구도 그대로")]
    public PlayerBCameraShotCue[] CameraShots;

    [Tooltip("이 조각 동안 시간을 느리게 하거나 풀 시점들 (월드와 B가 함께 느려진다). 비워 두면 앞 상태 그대로")]
    public PlayerBSlowCue[] SlowCues;

    [Tooltip("켜면 이 조각 동안 칼을 납도 각도로 고쳐 잡는다 (PlayerBSwordGrip. E: Power_Attack 납도 구간)")]
    public bool SheatheGrip = false;

    [Tooltip("켜면 이 조각 동안 중력을 끄고 높이를 코드가 정한다 (공중으로 뛰어오르기, 내리꽂기, 올라가며 돌기, 착지)")]
    public bool UseHeight = false;

    [Tooltip("UseHeight: 조각이 끝날 때(ReachAt 지점) 땅에서의 높이(m). 0 = 땅. 시작 높이에서 서서히 바뀐다")]
    [Min(0f)] public float Height = 0f;

    [Tooltip("이 조각 동안 스킬 중심 주변 원 안의 적을 한 번씩 칠 시점들 (내려꽂는 순간, 원을 다 그린 순간 등)")]
    public PlayerBAreaHitCue[] AreaHits;

    [Tooltip("이 조각 동안 검기를 날릴 시점들 (검을 크게 내려치는 순간 등)")]
    public PlayerBWaveCue[] Waves;

    [Tooltip("이 조각 동안 낼 소리들 (검기 소리, 납도 폭발음 등)")]
    public PlayerBSoundCue[] Sounds;

    [Tooltip("이 조각 동안 스킬 중심 주변 적을 멈출 시점들 (E: 납도하는 동안 맞지 않게)")]
    public PlayerBHoldEnemiesCue[] HoldEnemies;

    [Tooltip("돌진 조각: 지나간 길에 빛줄기 + 후속 피해 여러 번 (Q). Enabled로 켠다")]
    public PlayerBPathCue Path = new PlayerBPathCue();

    [Tooltip("켜면 공격(좌클릭) 입력을 기다린다. 끝 지점(ClipEnd)에 닿은 뒤 자세를 유지하는 HoldTime 동안 기다린다. 스킬이 시작된 뒤 누른 적이 있으면 다음 조각으로, 끝까지 안 누르면 남은 조각 없이 스킬을 끝낸다 (교체지원 패링의 지원 돌격)")]
    public bool WaitForAttack = false;

    // --------------------- 계산 ------------------------------------------------------

    private const float MinCurveScale = 0.05f; // 곡선이 0이 되어 영영 멈추지 않게 하는 최소 배율
    private const int TimeSteps = 64;          // 곡선을 따라 시간을 잴 때 나누는 칸 수

    public bool HasSpeedCurve => SpeedCurve != null && SpeedCurve.length > 0;

    // 진행도(클립 기준 0~1)에서의 재생 속도 (Speed × 곡선 배율)
    public float GetSpeedAt(float progress)
    {
        if (!HasSpeedCurve) return Speed;

        float span = ClipEnd - ClipStart;
        float local = span > 0f ? Mathf.Clamp01((progress - ClipStart) / span) : 0f;
        return Speed * Mathf.Max(MinCurveScale, SpeedCurve.Evaluate(local));
    }

    // progress에서 time초 동안 재생한 뒤의 진행도. 곡선이 있으면 시간을 잘게 나눠 그때그때 속도로 쌓는다 (가운데 값 사용)
    public float Advance(float progress, float time)
    {
        if (!HasSpeedCurve) return progress + time * Speed / Clip.length;

        const int Steps = 8;
        float step = time / Steps;

        for (int i = 0; i < Steps; i++)
        {
            float half = progress + step * GetSpeedAt(progress) / Clip.length * 0.5f;
            progress += step * GetSpeedAt(half) / Clip.length;
        }

        return progress;
    }

    // ClipStart부터 progress까지 재생하는 데 걸리는 시간(초). 곡선이 있으면 구간을 잘게 나눠 더한다
    public float GetTimeAt(float progress)
    {
        progress = Mathf.Clamp(progress, ClipStart, ClipEnd);

        if (!HasSpeedCurve) return Clip.length * (progress - ClipStart) / Speed;

        float step = (ClipEnd - ClipStart) / TimeSteps;
        float time = 0f;

        for (float p = ClipStart; p < progress - 0.00001f; p += step)
        {
            float next = Mathf.Min(p + step, progress);
            time += Clip.length * (next - p) / GetSpeedAt((p + next) * 0.5f);
        }

        return time;
    }

    // 조각 전체 시간(초) = 끝 지점까지 재생 + 끝 자세 유지
    public float GetDuration()
    {
        return GetTimeAt(ClipEnd) + HoldTime;
    }

    // 재생할 수 있는 조각인가 (클립이 없거나 속도가 0이면 진행도 계산이 0으로 나눠진다)
    public bool IsValid()
    {
        return Clip != null && Speed > 0f;
    }
}
