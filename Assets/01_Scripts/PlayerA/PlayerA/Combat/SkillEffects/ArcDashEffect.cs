using UnityEngine;

// 기준점(타겟, 없으면 가상 지점) 주위를 호를 그리며 정해진 자리까지 아주 빠르게 달린다 (순간이동의 달리기 버전).
// 자리 값(offset)과 장애물 처리는 TeleportAroundTarget과 같다. 이동하는 동안 몸은 계속 기준점을 본다.
//
// 이동은 CharacterController로 하므로 벽에는 막힌다. 막히면 그 자리에서 멈춘다.
// 이 효과가 있는 단계는 이동 방식을 Stationary로 두는 것이 좋다 (루트모션과 겹치지 않게 호 이동 중에는 루트모션을 무시하지만,
// 호 이동이 끝난 뒤의 남은 시간에 클립이 몸을 밀면 어색할 수 있다).
[CreateAssetMenu(fileName = "ArcDash", menuName = "PlayerA/Skill Effect/Arc Dash")]
public class ArcDashEffect : SkillEffect
{
    public enum SweepDirection
    {
        Shortest,         // 각도가 작은 쪽으로 돈다
        Clockwise,        // 위에서 볼 때 시계 방향
        CounterClockwise  // 위에서 볼 때 반시계 방향
    }

    // 기준점과 이 거리보다 가까우면 호를 만들 수 없어 직선에 가깝게 간다
    private const float MinRadius = 0.3f;

    // 원 둘레 모드에서 최소 이동 거리를 만족하는 자리를 찾아볼 최대 횟수
    private const int MaxRingTries = 16;

    [Label("도착 자리(X 좌우, Y 높이, Z 앞뒤)", "시전 순간의 축 기준. X +오른쪽 / -왼쪽, Y +위, Z +기준점 너머 / -이쪽")]
    [SerializeField] private Vector3 _offset = new Vector3(3f, 1.5f, 0f);

    [Label("자리 랜덤 범위(±)", "자리의 X, Y, Z에 매번 -값~+값 사이의 무작위 값을 더한다. 0이면 항상 같은 자리")]
    [SerializeField] private Vector3 _randomRange = new Vector3(0.5f, 0.3f, 0.5f);

    [Label("원 둘레에서만 도착", "켜면 도착 자리를 기준점(타겟) 둘레의 원 위에서만 뽑는다. 이때 자리의 X, Z는 방향의 중심만 정하고(둘 다 0이면 정면), X, Z 랜덤 범위는 쓰지 않고 Y 랜덤만 적용된다")]
    [SerializeField] private bool _onRing = false;

    [Label("원 둘레 반지름(m)", "원 둘레 모드에서 기준점으로부터 도착 자리까지의 수평 거리")]
    [SerializeField] private float _ringRadius = 3f;

    [Label("원 둘레 각도 범위(±도)", "원 둘레 모드에서 자리가 가리키는 방향을 중심으로 좌우 이 각도 안에서 뽑는다. 180이면 원 전체 어디나")]
    [SerializeField] private float _ringAngleRange = 180f;

    [Label("최소 이동 거리(m)", "원 둘레 모드에서 출발 위치에서 도착 자리까지 수평으로 최소 이만큼은 가게 한다 (바로 옆으로 짧게 가는 것을 막는다). 0이면 제한 없음. 조건을 만족하는 자리가 없으면 가장 먼 자리로 간다")]
    [SerializeField] private float _minTravel = 0f;

    [Label("걸리는 시간(초)", "실제 시간 기준. 짧을수록 빠르다 (0.1~0.25 정도). 스킬 반복 구간에서 가속하면 그만큼 더 짧아진다")]
    [SerializeField] private float _duration = 0.15f;

    [Label("도는 방향", "Shortest는 각도가 작은 쪽. 정반대 자리로 갈 때는 방향을 직접 정하는 것이 좋다")]
    [SerializeField] private SweepDirection _direction = SweepDirection.Shortest;

    [Tooltip("이동 진행 곡선 (가로 = 시간, 세로 = 진행). 처음 빠르고 끝에서 느려지게 하려면 위로 볼록하게 만든다")]
    [SerializeField] private AnimationCurve _ease = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Label("호 각도 강제(좌/우)", "켜면 도착 자리를 따로 정하지 않고, 지금 자리에서 기준점(타겟) 둘레를 좌 또는 우(랜덤)로 아래 각도만큼 돌아 '원 둘레 반지름'인 곳에 도착한다. 높이는 도착 자리의 땅으로 내려온다. 수직으로 떨어지지 않고 호를 그리며 내려오게 할 때 쓴다")]
    [SerializeField] private bool _forceSweep = false;

    [Label("강제 호 각도 최소(도)", "호 각도 강제에서 도는 최소 각도")]
    [SerializeField] private float _forceSweepMin = 70f;

    [Label("강제 호 각도 최대(도)", "호 각도 강제에서 도는 최대 각도")]
    [SerializeField] private float _forceSweepMax = 120f;

    [Label("높이 곡선 따로 쓰기", "켜면 높이는 아래 곡선을 따로 쓴다 (수평은 위 이동 진행 곡선). 예: 높이 곡선이 먼저 1에 닿으면 착지한 뒤 수평만 남아 땅에서 미끄러진다")]
    [SerializeField] private bool _useHeightEase = false;

    [Tooltip("높이 진행 곡선 (가로 = 시간, 세로 = 높이 진행). 높이 곡선 따로 쓰기를 켰을 때만 쓴다")]
    [SerializeField] private AnimationCurve _heightEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Label("발 ~ 조준 위치 높이(m)", "타겟의 조준 위치(보통 가슴)에서 발 높이까지의 차이. 자리의 Y는 발 기준이라 이 값을 뺀다")]
    [SerializeField] private float _feetBelowAim = 1f;

    [Label("장애물 레이어", "도착 자리를 정할 때 이 레이어에 막히면 그 앞에서 멈춘다. 플레이어 자신은 자동으로 제외된다")]
    [SerializeField] private LayerMask _obstacleMask = ~0;

    [Label("장애물 검사 반지름(m)", "플레이어 몸 굵기쯤으로 둔다")]
    [SerializeField] private float _clearanceRadius = 0.4f;

    private void OnValidate()
    {
        _duration = Mathf.Max(0.02f, _duration);
        _clearanceRadius = Mathf.Max(0.05f, _clearanceRadius);
        _randomRange = Vector3.Max(_randomRange, Vector3.zero);
        _ringRadius = Mathf.Max(MinRadius, _ringRadius);
        _ringAngleRange = Mathf.Clamp(_ringAngleRange, 0f, 180f);
        _minTravel = Mathf.Max(0f, _minTravel);
    }

    // 설정한 자리에 무작위 차이를 더한다 (매번 조금씩 다른 자리로 가게 한다)
    private Vector3 PickOffset()
    {
        return _offset + new Vector3(
            Random.Range(-_randomRange.x, _randomRange.x),
            Random.Range(-_randomRange.y, _randomRange.y),
            Random.Range(-_randomRange.z, _randomRange.z));
    }

    // 원 둘레 모드의 자리: 자리(X, Z)가 가리키는 방향을 중심으로 각도만 무작위로 바꾸고 반지름은 고정한다
    private Vector3 PickRingOffset()
    {
        float center = new Vector2(_offset.x, _offset.z).sqrMagnitude > 0.0001f
            ? Mathf.Atan2(_offset.z, _offset.x)
            : Mathf.PI * 0.5f;   // 자리가 0이면 정면(축 방향)
        float angle = center + Random.Range(-_ringAngleRange, _ringAngleRange) * Mathf.Deg2Rad;

        return new Vector3(
            Mathf.Cos(angle) * _ringRadius,
            _offset.y + Random.Range(-_randomRange.y, _randomRange.y),
            Mathf.Sin(angle) * _ringRadius);
    }

    // 도착 발 위치를 정한다. 원 둘레 모드에서 최소 이동 거리가 있으면 그 거리를 넘는 자리가 나올 때까지 다시 뽑는다
    private Vector3 PickEnd(SkillContext context, Vector3 start)
    {
        if (!_onRing)
            return SkillPlacement.GetFeetAroundTarget(context, PickOffset(), _feetBelowAim, _obstacleMask, _clearanceRadius);

        Vector3 best = Vector3.zero;
        float bestDistance = -1f;

        for (int i = 0; i < MaxRingTries; i++)
        {
            Vector3 candidate = SkillPlacement.GetFeetAroundTarget(context, PickRingOffset(), _feetBelowAim, _obstacleMask, _clearanceRadius);
            float distance = Flatten(candidate - start).magnitude;

            if (distance >= _minTravel)
                return candidate;

            if (distance > bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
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

        if (_forceSweep)
        {
            // 좌/우 중 한쪽으로 정해진 각도만큼 기준점 둘레를 돌아 원 둘레 반지름 자리로 간다 (수직 낙하 방지)
            float side = Random.value < 0.5f ? -1f : 1f;

            sweep = side * Random.Range(Mathf.Min(_forceSweepMin, _forceSweepMax), Mathf.Max(_forceSweepMin, _forceSweepMax));
            endRadius = Mathf.Max(MinRadius, _ringRadius);
            endDir = Quaternion.AngleAxis(sweep, Vector3.up) * startDir;
            // 이동은 몸 기준점(Motor 위치)으로 하므로 땅 높이에 발~기준점 높이 차이를 더한다 (안 그러면 땅 밑을 향해 가다 지면에서 갑자기 멈춘다)
            float pivotOffset = context.Motor.transform.position.y - context.Motor.FeetPosition.y;

            endHeight = FindGroundY(context, anchor0 + endDir * endRadius, end.y - pivotOffset) + pivotOffset - anchor0.y;
        }
        AnimationCurve ease = _ease;
        AnimationCurve heightEase = _useHeightEase ? _heightEase : null;

        // 기준점이 움직이는 타겟이면 따라가며 돈다 (매 프레임 지금 기준점을 중심으로 계산한다)
        PlayerAMotor.PathProvider path = (float t, out Vector3 position) =>
        {
            Vector3 anchor = context.AnchorPosition;
            float k = ease.Evaluate(t);

            Vector3 direction = Quaternion.AngleAxis(sweep * k, Vector3.up) * startDir;
            position = anchor + direction * Mathf.Lerp(startRadius, endRadius, k);
            float heightK = heightEase != null ? heightEase.Evaluate(t) : k;
            position.y = anchor.y + Mathf.Lerp(startHeight, endHeight, heightK);

            context.SetFacing(anchor - position);
            return true;
        };

        // 반복 구간에서 단계가 빨라지면 이동 시간도 같은 비율로 줄인다
        context.Motor.BeginPathMove(path, _duration / Mathf.Max(0.1f, context.StepSpeed));
    }

    // 도착 지점 아래의 땅 높이. 찾지 못하면 fallback. 플레이어 자신과 피해를 받는 캐릭터(적 등)는 무시한다
    private float FindGroundY(SkillContext context, Vector3 point, float fallback)
    {
        RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 4f, Vector3.down, 30f, _obstacleMask, QueryTriggerInteraction.Ignore);
        Transform self = context.Motor.transform.root;
        float bestDistance = float.MaxValue;
        float groundY = fallback;

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider.transform.root == self || hits[i].distance >= bestDistance)
                continue;

            // 타겟(적)이나 다른 캐릭터의 몸 위는 땅으로 보지 않는다 (적 둘레로 돌며 내려올 때 적 머리 위로 올라타지 않게)
            if (hits[i].collider.GetComponentInParent<IDamageable>() != null)
                continue;

            bestDistance = hits[i].distance;
            groundY = hits[i].point.y;
        }

        return groundY;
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
