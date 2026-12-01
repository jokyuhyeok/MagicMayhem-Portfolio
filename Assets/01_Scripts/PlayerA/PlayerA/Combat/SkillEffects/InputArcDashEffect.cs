using UnityEngine;

// 플레이어가 누른 이동 입력(W, A, S, D) 방향으로 기준점(타겟) 주위를 호를 그리며 아주 빠르게 달린다.
// ArcDashEffect의 "정해진 자리" 대신 "입력한 방향"으로 간다. 방향은 평소 이동처럼 카메라 기준이고, 거리는 이 에셋의 값이다.
// 이동 입력이 없으면 정해 둔 자리(입력 없을 때 자리)로 간다. 이동하는 동안 몸은 계속 기준점을 본다.
//
// 이동은 CharacterController로 하므로 벽에는 막힌다. 도착 자리는 기준점에서 막히는 곳 앞까지만 정한다 (SkillPlacement).
[CreateAssetMenu(fileName = "InputArcDash", menuName = "PlayerA/Skill Effect/Input Arc Dash")]
public class InputArcDashEffect : SkillEffect
{
    // 기준점과 이 거리보다 가까우면 호를 만들 수 없어 직선에 가깝게 간다
    private const float MinRadius = 0.3f;

    [Header("입력 방향 이동")]
    [Label("이동 거리(m)", "입력한 방향으로 시전 자리에서 이만큼 간다. 기준점(타겟)과의 거리는 아래 최소/최대로 제한된다")]
    [SerializeField] private float _distance = 6f;

    [Label("거리 랜덤(±m)", "이동 거리에 -값~+값 사이의 무작위 값을 더한다. 0이면 항상 같은 거리")]
    [SerializeField] private float _randomDistance = 0f;

    [Label("플레이어 자리 기준으로 이동", "켜면 입력 방향으로 지금 서 있는 자리에서 곧게 이동 거리만큼 간다 (타겟 주위를 도는 호도, 타겟과의 최소/최대 거리 제한도 쓰지 않는다). 몸은 계속 타겟을 본다. 벽에는 막힌다. 입력이 없을 때는 아래 자리를 그대로 쓴다")]
    [SerializeField] private bool _moveFromPlayer = false;

    [Label("타겟과의 최소 거리(m)", "도착 자리가 타겟에서 이보다 가까우면 바깥으로 밀어낸다 (타겟 몸 안으로 들어가지 않게). 0이면 제한 없음")]
    [SerializeField] private float _minAnchorDistance = 2f;

    [Label("타겟과의 최대 거리(m)", "도착 자리가 타겟에서 이보다 멀면 안쪽으로 당긴다 (멀리 도망가지 않게). 0이면 제한 없음")]
    [SerializeField] private float _maxAnchorDistance = 12f;

    [Label("도착 높이(Y)", "타겟 조준 위치 기준 도착 높이 (ArcDash 자리의 Y와 같다)")]
    [SerializeField] private float _height = 0f;

    [Header("입력이 없을 때")]
    [Label("입력 없을 때 자리(X 좌우, Y 높이, Z 앞뒤)", "이동 입력이 없으면 ArcDash처럼 이 자리로 간다. 시전 순간의 축 기준. X +오른쪽 / -왼쪽, Z +기준점 너머 / -이쪽")]
    [SerializeField] private Vector3 _fallbackOffset = new Vector3(0f, 0f, -6f);

    [Label("입력 없을 때 랜덤 범위(±)", "입력 없을 때 자리의 X, Y, Z에 더하는 무작위 값")]
    [SerializeField] private Vector3 _fallbackRandomRange = Vector3.zero;

    [Header("이동")]
    [Label("걸리는 시간(초)", "실제 시간 기준. 짧을수록 빠르다. 스킬 반복 구간에서 가속하면 그만큼 더 짧아진다")]
    [SerializeField] private float _duration = 0.5f;

    [Label("도는 방향", "Shortest는 각도가 작은 쪽. 정반대 자리로 갈 때는 방향을 직접 정하는 것이 좋다")]
    [SerializeField] private SweepDirection _direction = SweepDirection.Shortest;

    [Tooltip("이동 진행 곡선 (가로 = 시간, 세로 = 진행)")]
    [SerializeField] private AnimationCurve _ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Label("발 ~ 조준 위치 높이(m)", "타겟의 조준 위치(보통 가슴)에서 발 높이까지의 차이")]
    [SerializeField] private float _feetBelowAim = 1f;

    [Label("장애물 레이어", "도착 자리를 정할 때 이 레이어에 막히면 그 앞에서 멈춘다. 플레이어 자신은 자동으로 제외된다")]
    [SerializeField] private LayerMask _obstacleMask = ~0;

    [Label("장애물 검사 반지름(m)", "플레이어 몸 굵기쯤으로 둔다")]
    [SerializeField] private float _clearanceRadius = 0.4f;

    public enum SweepDirection
    {
        Shortest,         // 각도가 작은 쪽으로 돈다
        Clockwise,        // 위에서 볼 때 시계 방향
        CounterClockwise  // 위에서 볼 때 반시계 방향
    }

    private void OnValidate()
    {
        _distance = Mathf.Max(0f, _distance);
        _randomDistance = Mathf.Max(0f, _randomDistance);
        _minAnchorDistance = Mathf.Max(0f, _minAnchorDistance);
        _maxAnchorDistance = Mathf.Max(0f, _maxAnchorDistance);
        _duration = Mathf.Max(0.02f, _duration);
        _clearanceRadius = Mathf.Max(0.05f, _clearanceRadius);
        _fallbackRandomRange = Vector3.Max(_fallbackRandomRange, Vector3.zero);
    }

    // 도착 발 위치를 정한다. 입력이 있으면 입력 방향으로, 없으면 정해 둔 자리로
    private Vector3 PickEnd(SkillContext context, Vector3 start)
    {
        if (!context.HasMoveInput)
        {
            Vector3 offset = _fallbackOffset + new Vector3(
                Random.Range(-_fallbackRandomRange.x, _fallbackRandomRange.x),
                Random.Range(-_fallbackRandomRange.y, _fallbackRandomRange.y),
                Random.Range(-_fallbackRandomRange.z, _fallbackRandomRange.z));

            return SkillPlacement.GetFeetAroundTarget(context, offset, _feetBelowAim, _obstacleMask, _clearanceRadius);
        }

        Vector3 anchor = context.AnchorPosition;
        Vector3 direction = Flatten(context.InputDirection).normalized;
        float distance = _distance + Random.Range(-_randomDistance, _randomDistance);

        // 시전 자리에서 입력 방향으로 간 지점을 기준점 둘레의 수평 위치로 바꾼다
        Vector3 desiredFlat = Flatten(start + direction * Mathf.Max(0f, distance) - anchor);

        float radius = desiredFlat.magnitude;
        Vector3 radial = radius >= 0.01f ? desiredFlat / radius : -context.Axis;

        if (_minAnchorDistance > 0f && radius < _minAnchorDistance)
            radius = _minAnchorDistance;

        if (_maxAnchorDistance > 0f && radius > _maxAnchorDistance)
            radius = _maxAnchorDistance;

        desiredFlat = radial * radius;

        // 자리(offset)는 축(오른쪽, 앞뒤) 기준이라 축 좌표로 바꿔서 넘긴다
        Vector3 axis = context.Axis;
        Vector3 right = Vector3.Cross(Vector3.up, axis);
        Vector3 axisOffset = new Vector3(Vector3.Dot(desiredFlat, right), _height, Vector3.Dot(desiredFlat, axis));

        return SkillPlacement.GetFeetAroundTarget(context, axisOffset, _feetBelowAim, _obstacleMask, _clearanceRadius);
    }

    public override void Execute(SkillContext context)
    {
        // 스킬이 중간에 끊기면 달리던 이동도 같이 멈춘다
        context.OnEnd(this, interrupted =>
        {
            if (interrupted)
                context.Motor.CancelPathMove();
        });

        Vector3 anchor0 = context.AnchorPosition;
        Vector3 start = context.Motor.transform.position;

        // 플레이어 자리 기준: 타겟과 상관없이 지금 자리에서 입력 방향으로 곧게 간다
        if (_moveFromPlayer && context.HasMoveInput)
        {
            ExecuteFromPlayer(context, start);
            return;
        }

        Vector3 end = PickEnd(context, start);

        // 기준점을 중심으로 한 수평 위치(반지름, 방향)로 바꿔서 호를 만든다
        Vector3 startFlat = Flatten(start - anchor0);
        Vector3 endFlat = Flatten(end - anchor0);
        float startRadius = startFlat.magnitude;
        float endRadius = endFlat.magnitude;

        Vector3 startDir = startRadius >= MinRadius ? startFlat / startRadius : (endRadius >= MinRadius ? endFlat / endRadius : context.Axis);
        Vector3 endDir = endRadius >= MinRadius ? endFlat / endRadius : startDir;

        float sweep = GetSweep(startDir, endDir);
        float startHeight = start.y - anchor0.y;
        float endHeight = end.y - anchor0.y;
        AnimationCurve ease = _ease;

        // 기준점이 움직이는 타겟이면 따라가며 돈다 (매 프레임 지금 기준점을 중심으로 계산한다)
        PlayerAMotor.PathProvider path = (float t, out Vector3 position) =>
        {
            Vector3 anchor = context.AnchorPosition;
            float k = ease.Evaluate(t);

            Vector3 direction = Quaternion.AngleAxis(sweep * k, Vector3.up) * startDir;
            position = anchor + direction * Mathf.Lerp(startRadius, endRadius, k);
            position.y = anchor.y + Mathf.Lerp(startHeight, endHeight, k);

            context.SetFacing(anchor - position);
            return true;
        };

        // 반복 구간에서 단계가 빨라지면 이동 시간도 같은 비율로 줄인다
        context.Motor.BeginPathMove(path, _duration / Mathf.Max(0.1f, context.StepSpeed));
    }

    // 지금 자리에서 입력 방향으로 곧게 간다. 높이는 지금 높이 그대로이고, 몸은 계속 기준점(타겟)을 본다
    private void ExecuteFromPlayer(SkillContext context, Vector3 start)
    {
        Vector3 direction = Flatten(context.InputDirection).normalized;
        float distance = _distance + Random.Range(-_randomDistance, _randomDistance);
        Vector3 end = SkillPlacement.GetFeetFromStart(context, start, direction, distance, _feetBelowAim, _obstacleMask, _clearanceRadius);
        end.y = start.y;

        AnimationCurve ease = _ease;

        PlayerAMotor.PathProvider path = (float t, out Vector3 position) =>
        {
            position = Vector3.Lerp(start, end, ease.Evaluate(t));
            context.SetFacing(context.AnchorPosition - position);
            return true;
        };

        context.Motor.BeginPathMove(path, _duration / Mathf.Max(0.1f, context.StepSpeed));
    }

    // from에서 to까지 위쪽 축 기준으로 도는 각도(도). +는 위에서 볼 때 시계 방향
    private float GetSweep(Vector3 from, Vector3 to)
    {
        float signed = Vector3.SignedAngle(from, to, Vector3.up);

        switch (_direction)
        {
            case SweepDirection.Clockwise: return signed >= 0f ? signed : signed + 360f;
            case SweepDirection.CounterClockwise: return signed <= 0f ? signed : signed - 360f;
            default: return signed;
        }
    }

    private static Vector3 Flatten(Vector3 v)
    {
        v.y = 0f;
        return v;
    }
}
