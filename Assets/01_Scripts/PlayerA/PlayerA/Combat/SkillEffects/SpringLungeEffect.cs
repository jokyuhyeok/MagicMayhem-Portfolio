using UnityEngine;

// 용수철처럼 튕겨 나가 타겟 둘레의 옆자리(좌/우)까지 호를 그리며 미끄러지는 돌진 (강화 공격용).
// 세 구간으로 이어진다 (모두 플레이어 시간 기준, 월드가 슬로우여도 플레이어는 정상 속도).
//   1. 움츠림: 타겟 반대쪽으로 살짝 끌려 간다 (용수철을 누르는 구간). 이때부터 월드가 느려져 적이 거의 멈춘다
//   2. 튕김:   누른 자리에서 타겟 앞까지 처음이 가장 빠르고 지수적으로 줄어드는 속도로 미끄러진다.
//              끝에서 살짝 넘어갔다가
//   3. 안착:   정해진 자리로 되돌아와 선다. 도착하는 순간 슬로우를 풀고 범위 피해와 충격 연출을 낸다
// 이동은 CharacterController로 하므로 벽에는 막힌다. 이 효과가 있는 단계는 이동 방식을 Stationary로 둔다.
[CreateAssetMenu(fileName = "SpringLunge", menuName = "PlayerA/Skill Effect/Spring Lunge")]
public class SpringLungeEffect : SkillEffect
{
    public enum ArcSide
    {
        Random, // 시전할 때마다 좌/우 무작위
        Right,  // 돌진 방향 기준 오른쪽으로 휜다
        Left
    }

    private const float MinFlatDistance = 0.01f;
    private const float ArcFullDistance = 4f;   // 이 거리 이상 갈 때 호 폭이 설정값 그대로 나온다 (짧게 갈 때는 비례해 줄인다)

    [Header("목적지 (타겟 둘레)")]
    [Label("타겟과의 거리(m)", "도착해서 설 자리와 타겟 기준점 사이의 수평 거리")]
    [SerializeField] private float _stopDistance = 1.6f;

    [Label("옆으로 벌어지는 각도(도)", "플레이어→타겟 선에서 타겟을 중심으로 얼마나 돌아간 자리에 설지. 0이면 타겟 바로 앞(플레이어와 타겟 사이), 90이면 정확히 타겟의 옆, 180이면 타겟 뒤. 좌/우는 아래 '호 방향'을 따른다")]
    [SerializeField, Range(0f, 180f)] private float _sideAngle = 90f;

    [Label("움츠림 거리(m)", "타겟 반대쪽으로 끌려 가는 거리. 클수록 반동이 커 보인다")]
    [SerializeField] private float _coilDistance = 0.7f;

    [Label("넘어가는 거리(m)", "도착 자리를 지나쳐 갔다가 돌아오는 거리 (용수철 오버슈트)")]
    [SerializeField] private float _overshoot = 0.45f;

    [Header("호 (스타일리시하게 휘어서 간다)")]
    [Label("호 폭(m)", "직선에서 옆으로 가장 크게 벗어나는 거리. 0이면 직선. 몸은 계속 타겟을 보며 게걸음처럼 돈다")]
    [SerializeField] private float _arcWidth = 2.2f;

    [Label("호 방향", "Right는 타겟의 오른쪽(플레이어가 보는 기준) 자리로, Left는 왼쪽 자리로 간다. 호는 타겟을 피해 바깥쪽으로 휜다. Random은 매번 무작위")]
    [SerializeField] private ArcSide _arcSide = ArcSide.Random;

    [Label("호 높이(m)", "호의 가장 먼 지점에서 위로 뜨는 높이. 살짝 뛰어오르며 가로지르는 느낌. 0이면 지면 그대로")]
    [SerializeField] private float _arcHeight = 0.35f;

    [Header("시간 (초, 플레이어 시간)")]
    [Label("움츠림 시간(초)")]
    [SerializeField] private float _coilTime = 0.18f;

    [Label("튕김 시간(초)", "움츠린 자리에서 도착 자리 근처까지 미끄러지는 시간. 길수록 끝에서 오래 미끄러진다")]
    [SerializeField] private float _launchTime = 0.42f;

    [Label("안착 시간(초)", "넘어간 자리에서 도착 자리로 돌아오는 시간")]
    [SerializeField] private float _settleTime = 0.16f;

    [Label("미끄러짐 감속(1/초)", "클수록 처음에 훨씬 빠르고 끝에서 길게 미끄러진다. 작으면 일정한 속도에 가깝다")]
    [SerializeField, Range(1f, 14f)] private float _slideSharpness = 6f;

    [Header("월드 슬로우")]
    [Label("슬로우 사용", "움츠리는 순간 월드(적, 총알)를 느리게 하고 도착할 때 푼다. 플레이어는 정상 속도")]
    [SerializeField] private bool _useSlow = true;

    [Label("월드 속도 배율", "0.1이면 10분의 1 속도")]
    [SerializeField, Range(0.01f, 0.99f)] private float _slowScale = 0.12f;

    [Label("슬로우 우선순위")]
    [SerializeField] private int _slowPriority = 12;

    [Label("슬로우 연출", "슬로우 동안 켜 둘 눈에 보이는 연출(후처리 등). 비워 두면 없음")]
    [SerializeField] private GameFeelProfile _slowVisual;

    [Label("슬로우 풀리는 시간(초)", "도착 순간 정상 속도로 돌아오는 시간")]
    [SerializeField] private float _slowBlendOut = 0.25f;

    [Header("게임필 (비우면 그 순간 연출 없음)")]
    [Label("움츠림 연출", "시작 순간. 예: FOV를 좁혀 당기는 느낌, 약한 진동")]
    [SerializeField] private GameFeelProfile _coilFeel;

    [Label("튕김 연출", "발사 순간. 예: FOV 확 벌어짐, 진행 방향 흔들림")]
    [SerializeField] private GameFeelProfile _launchFeel;

    [Label("충격 연출", "도착 순간. 예: 히트스톱, 강한 흔들림, 충격 VFX")]
    [SerializeField] private GameFeelProfile _impactFeel;

    [Label("안착 연출", "넘어갔다 돌아와 서는 순간. 예: 약한 흔들림, 먼지")]
    [SerializeField] private GameFeelProfile _settleFeel;

    [Header("충격 효과")]
    [Label("도착 시 효과", "도착 순간 함께 실행할 스킬 효과. 범위 피해(AreaPulse)를 넣으면 도착하는 자리에서 주변 적이 한꺼번에 맞는다")]
    [SerializeField] private SkillEffect _onImpact;

    [Header("충돌")]
    [Label("발 ~ 조준 위치 높이(m)", "타겟 조준 위치(보통 가슴)에서 발까지의 차이. 도착 높이를 정할 때 쓴다")]
    [SerializeField] private float _feetBelowAim = 1f;

    [Label("장애물 레이어", "돌진 도중 이 레이어에 막히면 그 앞에서 멈춘다")]
    [SerializeField] private LayerMask _obstacleMask = ~0;

    [Label("장애물 검사 반지름(m)", "플레이어 몸 굵기쯤으로 둔다")]
    [SerializeField] private float _clearanceRadius = 0.4f;

    private void OnValidate()
    {
        _stopDistance = Mathf.Max(0f, _stopDistance);
        _coilDistance = Mathf.Max(0f, _coilDistance);
        _overshoot = Mathf.Max(0f, _overshoot);
        _arcWidth = Mathf.Max(0f, _arcWidth);
        _arcHeight = Mathf.Max(0f, _arcHeight);
        _coilTime = Mathf.Max(0.01f, _coilTime);
        _launchTime = Mathf.Max(0.05f, _launchTime);
        _settleTime = Mathf.Max(0.01f, _settleTime);
        _slowBlendOut = Mathf.Max(0f, _slowBlendOut);
        _clearanceRadius = Mathf.Max(0.05f, _clearanceRadius);
    }

    public override void Execute(SkillContext context)
    {
        // 스킬이 중간에 끊기면 달리던 이동도 같이 멈춘다 (슬로우는 SkillContext.End가 풀어 준다)
        context.OnEnd(this, interrupted =>
        {
            if (interrupted)
                context.Motor.CancelPathMove();
        });

        PlayerAMotor motor = context.Motor;
        Vector3 start = motor.transform.position;
        Vector3 toAnchor = context.AnchorPosition - start;
        toAnchor.y = 0f;

        // 타겟이 바로 위나 발밑이면 몸이 보던 쪽을 기준으로 쓴다
        Vector3 toTarget = toAnchor.sqrMagnitude > MinFlatDistance ? toAnchor.normalized : context.Axis;
        float pivotOffset = start.y - motor.FeetPosition.y;

        // 목적지는 타겟 둘레의 옆자리다 (좌/우는 시전할 때 한 번 정한다). 이동 방향은 시작 자리에서 그 목적지를 향한다
        float side = _arcSide == ArcSide.Right ? 1f : _arcSide == ArcSide.Left ? -1f : (Random.value < 0.5f ? -1f : 1f);
        Vector3 toDestination = GetDestination(context.AnchorPosition, toTarget, side) - start;
        toDestination.y = 0f;

        Vector3 dir = toDestination.sqrMagnitude > MinFlatDistance ? toDestination.normalized : toTarget;
        context.TravelDirection = dir;

        // 벽에 막히는 최대 거리는 시작할 때 한 번만 본다
        float wantDistance = toDestination.magnitude;
        Vector3 clampedFeet = SkillPlacement.GetFeetFromStart(context, motor.FeetPosition, dir, wantDistance, _feetBelowAim, _obstacleMask, _clearanceRadius);
        Vector3 clampedFlat = clampedFeet - motor.FeetPosition;
        clampedFlat.y = 0f;
        float maxDistance = clampedFlat.magnitude;

        float total = _coilTime + _launchTime + _settleTime;
        float coilEnd = _coilTime / total;
        float launchEnd = (_coilTime + _launchTime) / total;
        float k = _slideSharpness;
        float slideNorm = 1f - Mathf.Exp(-k);

        float startY = start.y;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        bool launched = false;
        bool impacted = false;
        bool settled = false;

        if (_useSlow)
            context.BeginSlow(_slowScale, _slowPriority, _slowVisual);

        Play(context, _coilFeel, -dir);

        PlayerAMotor.PathProvider path = (float t, out Vector3 position) =>
        {
            // 타겟이 움직이면 따라간다: 목적지는 지금 기준점으로 다시 구하고, 이동 방향 기준의 거리는 시작할 때 구한 벽 한계를 넘지 않는다.
            // 목적지가 이동 선에서 옆으로 벗어나면(타겟이 움직였을 때) 가는 비율만큼 서서히 그쪽으로 보정한다
            Vector3 anchor = context.AnchorPosition;
            Vector3 toEnd = GetDestination(anchor, toTarget, side) - start;
            toEnd.y = 0f;
            float distance = Mathf.Clamp(Vector3.Dot(toEnd, dir), 0f, maxDistance);
            float lateral = Vector3.Dot(toEnd, right);

            float offset;

            if (t < coilEnd)
            {
                // 움츠림: 처음에 빠르게 끌려가다 멈춘다
                float u = t / coilEnd;
                offset = -_coilDistance * (1f - (1f - u) * (1f - u));
            }
            else if (t < launchEnd)
            {
                // 튕김: 지수 감속. 움츠린 자리(-coil)에서 넘어가는 자리(distance + overshoot)까지
                if (!launched)
                {
                    launched = true;
                    Play(context, _launchFeel, dir);
                }

                float w = (t - coilEnd) / (launchEnd - coilEnd);
                float slide = (1f - Mathf.Exp(-k * w)) / slideNorm;
                offset = Mathf.Lerp(-_coilDistance, distance + _overshoot, slide);
            }
            else
            {
                if (!impacted)
                {
                    impacted = true;
                    Impact(context, dir);
                }

                // 안착: 넘어간 자리에서 도착 자리로 부드럽게 돌아온다
                float v = (t - launchEnd) / (1f - launchEnd);
                offset = Mathf.Lerp(distance + _overshoot, distance, Mathf.SmoothStep(0f, 1f, v));

                if (!settled && v >= 1f)
                {
                    settled = true;
                    Play(context, _settleFeel, dir);
                }
            }

            // 호: 움츠린 자리에서 도착 자리까지 가는 거리 비율로 옆 이탈량을 정한다 (양 끝 0, 한가운데 최대).
            // 시간이 아니라 위치 기준이라 앞쪽이 빠른 지수 감속에서도 호가 매끈하다
            float span = Mathf.Max(0.01f, distance + _coilDistance);
            float reach = Mathf.Clamp01((offset + _coilDistance) / span);
            float arc = Mathf.Sin(Mathf.PI * reach);
            float widthScale = Mathf.Clamp01(distance / ArcFullDistance);

            position = start + dir * offset + right * (side * _arcWidth * widthScale * arc + lateral * reach);

            // 높이: 튕기는 동안 타겟 발 높이로 내려오거나 올라간다 (공중에서 시작해도 타겟 앞 바닥에 선다). 호 위에서는 살짝 뜬다
            float targetY = anchor.y - _feetBelowAim + pivotOffset;
            float yK = Mathf.Clamp01((t - coilEnd) / (launchEnd - coilEnd));
            position.y = Mathf.Lerp(startY, targetY, yK) + _arcHeight * widthScale * arc;

            context.SetFacing(anchor - position);
            return true;
        };

        motor.BeginPathMove(path, total / Mathf.Max(0.1f, context.StepSpeed));
    }

    // 도착 자리 (타겟 둘레). 플레이어→타겟 선에서 side 쪽으로 _sideAngle만큼 돌아간 곳이고, 0도면 플레이어와 타겟 사이다
    private Vector3 GetDestination(Vector3 anchor, Vector3 toTarget, float side)
    {
        Vector3 right = Vector3.Cross(Vector3.up, toTarget);
        float angle = _sideAngle * Mathf.Deg2Rad;
        Vector3 offset = (-toTarget * Mathf.Cos(angle) + right * (side * Mathf.Sin(angle))) * _stopDistance;

        return anchor + offset;
    }

    // 도착: 슬로우를 풀고, 충격 연출(히트스톱 등)과 범위 피해를 낸다
    private void Impact(SkillContext context, Vector3 dir)
    {
        if (_useSlow)
            context.EndSlow(_slowBlendOut);

        Play(context, _impactFeel, dir);

        if (_onImpact != null)
            _onImpact.Execute(context);
    }

    private static void Play(SkillContext context, GameFeelProfile profile, Vector3 shakeDirection)
    {
        if (profile != null)
            GameFeel.Play(context.FeelSource, profile, shakeDirection, context.FeelScale, target: context.VfxTarget);
    }
}
