using UnityEngine;

// 공중에서 땅으로 빠르게 내리꽂는 움직임 (급강하 베기, 공중 스킬이 같이 쓴다)
// MonoBehaviour가 아니다. 쓰는 행동이 new로 만들고 Begin → 매 프레임 Tick → End 순서로 부른다
//
// 1. 착지 지점 고르기 (ChooseLandingPoint)
//    휠 고정 대상 → 없으면 SearchRange 안 가장 가까운 적 → 없으면 바로 아래에서 앞으로 조금
//    적 쪽이면 적 중심에서 StopDistance만큼 앞에 내린다. 수평으로는 MaxHorizontal까지만 간다
// 2. 내리꽂기 (Begin, Tick)
//    지점 아래 바닥을 찾아 그곳까지 곧게 간다. 높이와 상관없이 maxTime 안에 닿도록 속도를 정한다 (minSpeed보다 느리지 않게)
//    가는 동안 중력은 멈추고(Motor 높이 제어), 위치는 MoveBy로 직접 옮긴다. 바닥에 닿으면 끝
// 3. 끝 (End): 중력을 다시 켠다. 끊길 때도 꼭 불러야 한다
public class PlayerBDive
{
    private const float GroundProbeHeight = 1f;   // 바닥을 찾을 때 B 발보다 이만큼 위에서 쏜다 (발 바로 아래 턱도 잡게)
    private const float GroundProbeDistance = 100f; // 바닥을 찾는 최대 깊이(m)
    private const float ArriveDistance = 0.05f;   // 이보다 가까우면 지점에 닿은 것으로 보고 곧장 아래로만 간다
    private const float TimeoutFactor = 3f;       // maxTime의 이 배수가 지나도 못 닿으면 포기한다 (벽에 끼임 등)
    private const int ProbeBufferSize = 16;

    private static readonly RaycastHit[] s_probeBuffer = new RaycastHit[ProbeBufferSize]; // 만들어 두고 재사용

    private readonly PlayerBMotor _motor;
    private readonly Transform _body;
    private readonly PlayerBLockOn _lockOn; // 비어 있으면 가까운 적만 본다

    private Vector3 _landing; // 내릴 바닥 지점
    private Vector3 _start;   // 내리꽂기를 시작한 자리 (가속할 때 경로 기준)
    private bool _accelerate; // 켜면 천천히 출발해 점점 빨라지며 착지한다 (검기처럼 "팡")
    private float _speed;     // 내리꽂는 속도(m/s)
    private float _elapsed;   // 내리꽂기 시작 뒤 흐른 시간
    private float _timeout;   // 이 시간이 지나면 포기

    public bool IsDiving { get; private set; }
    public Vector3 LandingPoint => _landing;

    // 지금 내리꽂기가 착지까지 걸릴 예상 시간(초) (모션 재생 속도를 맞출 때 쓴다)
    public float ExpectedTime { get; private set; }

    public PlayerBDive(PlayerBMotor motor, Transform body, PlayerBLockOn lockOn)
    {
        _motor = motor;
        _body = body;
        _lockOn = lockOn;
    }

    // ---------------- 착지 지점 ---------------------------------------------------

    // 내릴 수평 지점을 고른다 (높이는 B의 지금 높이. 바닥 높이는 Begin이 찾는다)
    // target = 노린 적 (없으면 null) → 쓰는 쪽이 그 적을 바라보게 할 때 쓴다
    public Vector3 ChooseLandingPoint(float searchRange, float stopDistance, float forwardOffset, float maxHorizontal,
        out ITargetable target)
    {
        Vector3 position = _body.position;

        target = _lockOn != null && _lockOn.HasTarget
            ? _lockOn.Current
            : PlayerBTargetFinder.FindNearest(position, searchRange);

        Vector3 offset;

        if (target != null)
        {
            // 적 쪽으로 가되 StopDistance만큼 앞에서 멈춘다 (이미 그보다 가까우면 바로 아래)
            Vector3 toTarget = target.AimPosition - position;
            toTarget.y = 0f;

            float distance = toTarget.magnitude;
            offset = distance > stopDistance ? toTarget * ((distance - stopDistance) / distance) : Vector3.zero;
        }
        else
        {
            Vector3 forward = _body.forward;
            forward.y = 0f;
            offset = forward.normalized * forwardOffset;
        }

        // 너무 멀면 MaxHorizontal까지만
        if (offset.magnitude > maxHorizontal) offset = offset.normalized * maxHorizontal;

        return position + offset;
    }

    // ---------------- 내리꽂기 ---------------------------------------------------

    // point = ChooseLandingPoint가 고른 수평 지점
    // accelerate = 켜면 같은 시간 안에 천천히 출발해 점점 빨라지며 착지한다 (끝 속도가 평균의 2배)
    public void Begin(Vector3 point, float maxTime, float minSpeed, bool accelerate = false)
    {
        Vector3 position = _body.position;
        _landing = point;
        _start = position;
        _accelerate = accelerate;

        if (TryFindGround(point, position.y, out float groundY))
        {
            _landing.y = Mathf.Min(groundY, position.y); // 바닥이 더 높으면(턱) 지금 높이로 가서 부딪히게 둔다
            _speed = Mathf.Max(Vector3.Distance(position, _landing) / maxTime, minSpeed);
        }
        else
        {
            // 바닥이 없으면 (맵 밖) 최소 속도로 계속 내려간다. 시간이 지나면 포기
            _landing.y = position.y - minSpeed * maxTime * TimeoutFactor;
            _speed = minSpeed;
        }

        _elapsed = 0f;
        _timeout = maxTime * TimeoutFactor;
        ExpectedTime = Mathf.Max(0.02f, Vector3.Distance(position, _landing) / _speed);
        IsDiving = true;
        _motor.SetHeightControl(true); // 중력 멈춤. 높이는 여기서 옮긴다
    }

    // 한 프레임 내리꽂는다. 바닥에 닿았거나 포기하면 true
    public bool Tick(float deltaTime)
    {
        if (!IsDiving) return true;

        _elapsed += deltaTime;

        if (_accelerate) return TickAccelerate();

        Vector3 toLanding = _landing - _body.position;
        float remaining = toLanding.magnitude;
        float step = _speed * deltaTime;

        // 지점에 거의 닿았으면 곧장 아래로 (스킨 두께만큼 떠 있어도 바닥을 찾게)
        Vector3 move = remaining > ArriveDistance
            ? toLanding * (Mathf.Min(step, remaining) / remaining)
            : Vector3.down * step;

        CollisionFlags flags = _motor.MoveBy(move);

        if ((flags & CollisionFlags.Below) != 0) return true;

        return _elapsed >= _timeout;
    }

    // 가속 내리꽂기: 경로 위 자리를 진행도의 제곱으로 정한다 (처음엔 느리게, 끝에서 가장 빠르게). 예상 시간이 다 되면 착지
    private bool TickAccelerate()
    {
        float t = Mathf.Clamp01(_elapsed / ExpectedTime);
        Vector3 goal = Vector3.Lerp(_start, _landing, t * t);
        CollisionFlags flags = _motor.MoveBy(goal - _body.position);

        if (t >= 1f) return true;

        // 거의 다 와서 바닥에 닿았으면 착지 (중간에 턱에 걸려 닿은 것은 무시하고 계속 간다)
        return (flags & CollisionFlags.Below) != 0 && t > 0.8f || _elapsed >= _timeout;
    }

    // 끝낸다 (착지, 끊김 모두). 중력을 다시 켠다
    public void End()
    {
        if (!IsDiving) return;

        IsDiving = false;
        _motor.SetHeightControl(false);
    }

    // ---------------- 내부 처리 ---------------------------------------------------

    // point 아래로 바닥을 찾는다. 자기 몸과 적(피해 받는 것)은 바닥으로 보지 않는다
    private bool TryFindGround(Vector3 point, float bodyY, out float groundY)
    {
        Vector3 origin = new Vector3(point.x, bodyY + GroundProbeHeight, point.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_probeBuffer, GroundProbeDistance, ~0,
            QueryTriggerInteraction.Ignore);

        // 결과는 거리 순이 아니므로 가장 가까운 것을 고른다
        float nearest = float.MaxValue;
        groundY = 0f;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_probeBuffer[i];

            if (CombatHit.IsOwn(hit.collider, _body)) continue;
            if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;
            if (hit.distance >= nearest) continue;

            nearest = hit.distance;
            groundY = hit.point.y;
        }

        return nearest < float.MaxValue;
    }
}
