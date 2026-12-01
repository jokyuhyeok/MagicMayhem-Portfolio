using System;
using UnityEngine;

// PlayerA의 대시 수치: 공통, 평화/전투 프로필, 타이밍 대시. 코드에서는 PlayerAStat.Dodge로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerADodgeStatData.asset 에서 고친다.
[CreateAssetMenu(fileName = "PlayerADodgeStatData", menuName = "PlayerA/Stat/Dodge")]
public class PlayerADodgeStatData : ScriptableObject
{
    // 타이밍 대시(아슬아슬하게 피했을 때) 보상. 대시 무적 구간에서 공격을 막았으면 대시 끝에 이어서 재생한다
    [Serializable]
    public class PerfectDodgeProfile
    {
        [Label("사용", "체크하면 타이밍 대시 성공 시 강화 상태가 된다. 강화 상태에서 좌클릭하면 아래 애니메이션 상태를 강화 공격으로 재생한다 (자동으로 재생되지 않는다)")]
        public bool Enabled = false;

        [Label("애니메이션 상태 이름", "Animator 기본 레이어에 있는 상태 이름. 끝나면 코드가 이동 모션으로 돌려보내므로 나가는 전환은 필요 없다", ShowIf = nameof(Enabled))]
        public string StateName = "PerfectDodge";

        [Label("전환 시간(초)", "대시 모션에서 이 모션으로 섞이는 시간", ShowIf = nameof(Enabled))]
        public float CrossFade = 0.1f;

        [Label("종료 시점(애니 %)", "이 모션의 몇 % 지점에서 끝낼지 (0.05~1)", ShowIf = nameof(Enabled))]
        public float EndNormalizedTime = 1f;

        [Label("이동 취소 시작(0~1)", "이 모션의 이 비율 이후부터 이동/공격 입력이 끊을 수 있다", ShowIf = nameof(Enabled))]
        public float MoveCancelStart = 0.7f;

        [Label("모션 중 무적", "체크하면 이 모션이 재생되는 동안도 공격을 막는다 (타이밍 대시는 다시 발동하지 않는다)", ShowIf = nameof(Enabled))]
        public bool Invincible = true;

        [Label("막는 순간 연출", "공격을 막은 그 순간 한 번 내는 연출 (슬로우 등). 비워 두면 없음", ShowIf = nameof(Enabled))]
        public GameFeelProfile EvadeFeel;

        [Label("강화 유지 시간(초)", "타이밍 대시 성공 뒤 좌클릭으로 강화 공격을 쓸 수 있는 시간. 이 시간 안에 좌클릭하지 않으면 강화 상태가 자연스럽게 사라진다 (실제 시간 기준)", ShowIf = nameof(Enabled))]
        public float EmpowerDuration = 3f;

        [Label("강화 공격 피해 배율", "강화 공격 모션 동안 쏘는 총알의 피해에 곱한다", ShowIf = nameof(Enabled))]
        public float EmpowerDamageMultiplier = 2f;

        [Label("판정 시간(초)", "대시를 시작한 순간부터 이 시간 안에 공격이 닿았을 때만 타이밍 대시 성공이다. 공격이 닿는 순간에 맞춰 눌러야 한다는 뜻이라 짧을수록 빡빡하다 (0.15 = 닿기 직전 눌러야 함). 이 뒤에 닿은 공격은 무적으로 피하기만 하고 보상(연출, 슬로우, 추가 모션)은 없다", ShowIf = nameof(Enabled))]
        public float PerfectWindow = 0.15f;

        [Label("월드 슬로우 사용", "체크하면 공격을 막은 순간 월드(적, 총알)만 느려진다. 플레이어는 정상 속도로 움직여 반격할 시간이 생긴다", ShowIf = nameof(Enabled))]
        public bool UseWorldSlow = true;

        [Label("월드 속도 배율", "0.2면 월드가 5분의 1 속도. 플레이어는 영향을 받지 않는다", ShowIf = nameof(UseWorldSlow))]
        public float WorldSlowScale = 0.2f;

        [Label("슬로우 유지 시간(초)", "실제 시간 기준. 막은 순간부터 이 시간 뒤에 풀기 시작한다", ShowIf = nameof(UseWorldSlow))]
        public float WorldSlowDuration = 0.8f;

        [Label("슬로우 복귀 시간(초)", "풀기 시작해서 정상 속도로 돌아오기까지의 시간 (실제 시간 기준)", ShowIf = nameof(UseWorldSlow))]
        public float WorldSlowBlendOut = 0.3f;

        [Label("슬로우 우선순위", "다른 시간 연출(히트스톱, 스킬 슬로우)과 겹칠 때 높은 쪽이 이긴다. 스킬 슬로우의 기본값은 10", ShowIf = nameof(UseWorldSlow))]
        public int WorldSlowPriority = 10;

        [Label("슬로우 중 화면 연출", "월드 슬로우가 유지되는 동안 켜 두는 연출 (후처리 채도, 비네트 등). 슬로우가 풀릴 때 서서히 사라진다. 비워 두면 없음", ShowIf = nameof(UseWorldSlow))]
        public GameFeelProfile SlowVisual;

        [Label("막는 순간 섬광", "공격을 막은 순간 몸 중심에서 터지는 빛 이펙트 프리팹. 월드 시간으로 재생되므로 슬로우 동안은 천천히 퍼진다. 비워 두면 없음", ShowIf = nameof(Enabled))]
        public GameObject FlashEffect;

        [Label("섬광 높이(m)", "발 기준으로 섬광을 낼 높이", ShowIf = nameof(Enabled))]
        public float FlashHeight = 1f;

        [Label("섬광 크기 배율", "프리팹 크기에 곱한다", ShowIf = nameof(Enabled))]
        public float FlashScale = 2.5f;

        [Label("섬광 지우는 시간(초)", "월드 시간 기준. 슬로우 동안은 그만큼 오래 남는다", ShowIf = nameof(Enabled))]
        public float FlashLifetime = 1.5f;

        [Label("강화 공격 중 월드 속도 배율", "강화 공격을 시작하면 월드를 이만큼 더 느리게 한다 (적이 거의 멈춘 채로 반격한다). 아래 횟수만큼 총알이 맞으면 슬로우가 풀린다", ShowIf = nameof(UseWorldSlow))]
        public float StrikeWorldSlowScale = 0.1f;

        [Label("슬로우가 풀리는 명중 횟수", "강화 공격 중 총알이 이만큼 터지면 슬로우를 푼다", ShowIf = nameof(UseWorldSlow))]
        public int StrikeSlowReleaseHits = 3;

        [Label("강화 공격 슬로우 최대 시간(초)", "명중이 없어도 이 시간(실제 시간)이 지나면 슬로우를 푼다", ShowIf = nameof(UseWorldSlow))]
        public float StrikeSlowMaxTime = 2.5f;

        [Label("뒤로 빠지는 추가 힘", "전투 중 타이밍 회피에 성공하면 구르는 방향으로 한 번 더 밀어 준다. 클수록 더 멀리 빠져서 실제로 피한 느낌이 난다 (0 = 추가 없음)", ShowIf = nameof(Enabled))]
        public float RollBoost = 14f;

        [Label("한 발마다 느려지는 배율", "강화 공격 슬로우 중 한 발이 터질 때마다 플레이어까지 이 배율로 잠깐 느려진다 (1 = 쓰지 않음). 낮을수록 한 발 한 발이 묵직하다", ShowIf = nameof(UseWorldSlow))]
        public float StrikeAccentScale = 0.35f;

        [Label("한 발마다 느려지는 시간(초)", "실제 시간 기준. 이 시간 안에 배율이 1로 돌아온다", ShowIf = nameof(UseWorldSlow))]
        public float StrikeAccentTime = 0.09f;

        [Label("게임필 큐", "이 모션의 몇 % 지점에서 어떤 연출을 낼지. 비워 두면 연출 없음", ShowIf = nameof(Enabled))]
        public FeelCue[] Cues;

        public void Clamp()
        {
            RollBoost = Mathf.Max(0f, RollBoost);
            StrikeAccentScale = Mathf.Clamp(StrikeAccentScale, 0.05f, 1f);
            StrikeAccentTime = Mathf.Max(0f, StrikeAccentTime);
            CrossFade = Mathf.Max(0f, CrossFade);
            PerfectWindow = Mathf.Max(0f, PerfectWindow);
            EmpowerDuration = Mathf.Max(0.1f, EmpowerDuration);
            EmpowerDamageMultiplier = Mathf.Max(0f, EmpowerDamageMultiplier);
            WorldSlowScale = Mathf.Clamp(WorldSlowScale, 0.01f, 0.99f);
            WorldSlowDuration = Mathf.Max(0f, WorldSlowDuration);
            WorldSlowBlendOut = Mathf.Max(0f, WorldSlowBlendOut);
            StrikeWorldSlowScale = Mathf.Clamp(StrikeWorldSlowScale, 0.01f, 0.99f);
            StrikeSlowReleaseHits = Mathf.Max(1, StrikeSlowReleaseHits);
            StrikeSlowMaxTime = Mathf.Max(0.1f, StrikeSlowMaxTime);
            EndNormalizedTime = Mathf.Clamp(EndNormalizedTime, 0.05f, 1f);
            MoveCancelStart = Mathf.Clamp01(MoveCancelStart);
        }
    }

    // 평화/전투 공통 대시 설정
    [Serializable]
    public class DodgeProfile
    {
        [Label("종료 시점(애니 %)", "애니메이션의 몇 % 지점에서 대시를 끝낼지 (0.05~1). Animator의 Exit Time과 맞춘다")]
        public float EndNormalizedTime = 1f;

        [Label("쿨타임(초)", "대시가 끝난 뒤 다시 쓸 수 있을 때까지의 시간")]
        public float Cooldown = 0.2f;

        [Label("이동 취소 시작(0~1)", "끝나기까지의 시간 중 이 비율 이후부터 이동/공격 입력이 대시를 끊는다")]
        public float MoveCancelStart = 0.7f;

        [Label("무적 시작(0~1)", "대시 진행도의 이 지점부터 공격을 맞지 않는다")]
        public float InvincibleStart = 0f;

        [Label("무적 끝(0~1)", "이 지점까지 공격을 맞지 않는다. 이 구간에서 막으면 회피 성공이고, 타이밍 대시는 아래 '판정 시간' 안에 닿았을 때만 성공한다")]
        public float InvincibleEnd = 0.5f;

        [Label("타이밍 대시", "무적 구간에서 공격을 막았을 때 대시 끝에 이어 재생할 추가 모션")]
        public PerfectDodgeProfile Perfect = new PerfectDodgeProfile();

        [Label("추가 이동(AddForce) 사용", "체크하면 대시가 시작되는 순간 대시 방향으로 한 번 더 밀려난다")]
        public bool UseAddForce = false;

        [Label("추가 이동 힘", "시작 속도(m/s). 이동 거리는 대략 힘 / 감속값(스탯의 '공격 추가 이동 감속')", ShowIf = nameof(UseAddForce))]
        public float AddForceStrength = 8f;

        [Label("추가 이동 곡선 각도(도)", "0이면 직선. 멈출 때까지 이 각도만큼 휘어서 간다. +는 오른쪽, -는 왼쪽", ShowIf = nameof(UseAddForce))]
        public float AddForceCurveAngle = 0f;

        [Label("구르기 거리 배율", "전투 대시(루트모션 구르기)가 이동하는 거리에 곱한다. 1.5면 1.5배 멀리 구른다. 평화 대시는 이동 거리를 따로 정하므로 쓰이지 않는다")]
        public float RollDistanceScale = 1f;

        [Label("게임필 큐", "대시의 몇 % 지점에서 어떤 연출을 낼지 (히트스톱, 카메라 흔들림 등). 비워 두면 연출 없음")]
        public FeelCue[] Cues;

        public virtual void Clamp()
        {
            RollDistanceScale = Mathf.Max(0.1f, RollDistanceScale);
            EndNormalizedTime = Mathf.Clamp(EndNormalizedTime, 0.05f, 1f);
            Cooldown = Mathf.Max(0f, Cooldown);
            MoveCancelStart = Mathf.Clamp01(MoveCancelStart);
            InvincibleStart = Mathf.Clamp01(InvincibleStart);
            InvincibleEnd = Mathf.Clamp(InvincibleEnd, InvincibleStart, 1f);
            AddForceStrength = Mathf.Max(0f, AddForceStrength);
            Perfect?.Clamp();
        }
    }

    // 평화 대시: 코드가 속도 커브대로 이동시킨다 (전투 대시는 루트모션이라 거리/커브가 없다)
    [Serializable]
    public class PeaceDodgeProfile : DodgeProfile
    {
        [Label("이동 거리(m)", "대시로 이동하는 총 거리. 커브 모양과 상관없이 이 거리를 이동한다")]
        public float Distance = 4f;

        [Label("속도 커브", "시간(0~1)에 따른 속도의 상대적 모양. 평균이 아니라 모양만 중요하다")]
        public AnimationCurve SpeedCurve = DefaultCurve();

        public static AnimationCurve DefaultCurve()
        {
            // 빠르게 튀어나가서 서서히 줄어드는 곡선
            return new AnimationCurve(
                new Keyframe(0f, 1.8f, 0f, -1.6f),
                new Keyframe(1f, 0.2f, -1.6f, 0f));
        }

        public override void Clamp()
        {
            base.Clamp();
            Distance = Mathf.Max(0f, Distance);
        }
    }

    // ───────── 대시 ─────────
    [Header("대시 - 공통")]
    [Label("정면 판정 각도(도)", "평화 대시에서 직전 바라보던 방향과 이 각도 이내면 정면 대시로 본다 (0~90)")]
    public float ForwardAngle = 45f;

    [Label("공중 대시 횟수", "착지하기 전까지 공중에서 대시할 수 있는 횟수 (0이면 불가)")]
    public int MaxAirDodges = 1;

    [Label("연속 대시 횟수", "연속으로 쓸 수 있는 횟수. 이만큼 쓰면 마지막 대시가 끝난 뒤 아래 '연속 소진 대기'가 시작된다")]
    public int MaxChain = 2;

    [Label("연속 인정 시간(초)", "대시가 끝난 뒤 이 시간 안에 다시 대시하면 연속으로 센다. 지나면 횟수가 처음으로 돌아간다")]
    public float ChainWindow = 0.8f;

    [Label("연속 소진 대기(초)", "연속 횟수를 다 쓴 뒤의 대기 시간. 마지막 대시가 끝나는 순간부터 센다")]
    public float ChainCooldown = 1.5f;

    [Header("대시 - 평화 상태")]
    public PeaceDodgeProfile Peace = new PeaceDodgeProfile
    {
        EndNormalizedTime = 0.7f,
        Cooldown = 0.2f,
        MoveCancelStart = 0.6f,
        Distance = 4f
    };

    [Header("대시 - 전투 상태")]
    public DodgeProfile Combat = new DodgeProfile
    {
        EndNormalizedTime = 1f,
        Cooldown = 0.6f,
        MoveCancelStart = 0.7f
    };

    private void OnValidate()
    {
        ForwardAngle = Mathf.Clamp(ForwardAngle, 0f, 90f);
        MaxAirDodges = Mathf.Max(0, MaxAirDodges);
        MaxChain = Mathf.Max(1, MaxChain);
        ChainWindow = Mathf.Max(0f, ChainWindow);
        ChainCooldown = Mathf.Max(0f, ChainCooldown);

        Peace?.Clamp();
        Combat?.Clamp();
    }
}
