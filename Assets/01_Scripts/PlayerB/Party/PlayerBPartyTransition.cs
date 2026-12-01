using System;
using UnityEngine;

// A와 교체할 때 B의 퇴장·등장 행동 (A의 PlayerAPartyTransition과 같은 규칙을 B 코드로)
// 사용권·잠금·시간·끊김 규칙은 PlayerBAction이 맡는다. 진행하는 동안 무적이다
//
// 퇴장: 몸 방향은 그대로 두고 주어진 방향(카메라 쪽)으로 뒤로 빠진다 (처음이 가장 빠르다)
//       BackFromBody면 카메라 쪽 대신 B 등 뒤로 비스듬히 물러나고, BodyEffect(불꽃)가 몸을 따라다닌다
//       패링 타이밍에 빠지면 그 자리에서 바로 사라진다 (패링 퇴장 수치)
//       끝나면 TransitionEnded(false). B를 끄는 건 파티 매니저가 한다
// 등장: 도착 지점에서 방향 반대쪽으로 Distance만큼, 좌우 한쪽으로 조금 비킨 곳에 나타나 도착 지점으로 달려 들어온다
//       (A와 같게) 도착 지점과 출발 지점 사이에 벽이 있으면 벽 앞에서 출발한다 (순간이동으로 벽을 넘지 않게)
//       달려 들어오는 동안은 A처럼 평소 이동(CharacterController)으로 옮긴다: 땅을 따라가고 중력을 받으며, 일정한 속도로 간다
//       교체 종류(일반·전투·패링)에 따라 수치를 고른다. 후반(MoveCancelStart 이후)엔 이동 입력으로 끊고 바로 움직인다
//       패링 등장은 StopDistance가 있으면 이전 캐릭터 자리 대신 신호를 보낸 적 바로 앞에 도착한다
// 이동은 코드가 한다 (모션의 루트모션은 쓰지 않는다). 가는 거리·높이는 처음 빠르기(LaunchEase)와 상관없이 수치와 같다
[DefaultExecutionOrder(PlayerBExecutionOrder.Transition)]
public class PlayerBPartyTransition : PlayerBAction
{
    private const float ReturnBlendTime = 0.15f; // 끝나고 이동 모션으로 돌아갈 때 섞는 시간(초)
    private const float GroundProbeHeight = 3f;  // 등장 출발 지점의 땅을 찾을 때 이만큼 위에서 아래로 쏜다(m)
    private const float GroundProbeDepth = 8f;   // 그 아래로 이만큼까지 땅을 찾는다(m)

    [Header("Party")]
    [SerializeField] private PlayerBPartyData _data;
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBAnimator _animator;
    [SerializeField] private PlayerBHurtbox _hurtbox; // 진행 동안 무적. 비어 있으면 맞을 수 있다

    private PlayerBTransitionProfile _profile; // 지금 동작의 수치
    private Vector3 _direction;                // 수평 이동 방향
    private float _travelDistance;             // 이번 동작에서 가는 수평 거리
    private float _moved;                      // 지금까지 간 수평 거리
    private float _risen;                      // 지금까지 솟은 높이
    private bool _recovering;                  // 등장 후반(이동으로 끊기 가능)에 들어섰나
    private GameObject _bodyEffect;            // 지금 몸에 붙어 있는 이펙트 (없으면 null)

    // 끝까지 갔거나 이동 입력으로 끊었을 때 (true: 등장, false: 퇴장)
    public event Action<bool> TransitionEnded;

    // 다른 행동이나 죽음이 사용권을 가져가서 끊겼을 때 (true: 등장, false: 퇴장)
    public event Action<bool> TransitionInterrupted;

    public bool IsEntering { get; private set; }

    // 이번 등장이 패링 타이밍 교체로 시작된 것인지 (끝난 뒤 반격을 할지 정한다)
    public bool IsParryEntrance { get; private set; }

    protected override PlayerBActionType OwnedAction => PlayerBActionType.Transition;

    // --------------------- Unity 함수 -------------------------------------------------

    protected override void Awake()
    {
        base.Awake();

        if (!enabled) return;

        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();
        if (_hurtbox == null) _hurtbox = GetComponent<PlayerBHurtbox>();

        if (_data == null || _motor == null || _animator == null)
        {
            Debug.LogError("PlayerBPartyTransition에 Party Data, Motor, Animator를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void Update()
    {
        if (!IsRunning) return;

        Tick();

        float progress = Mathf.Clamp01(Elapsed / _profile.Duration);
        ApplyMovement(progress);

        // 등장 후반: 한 번만 이동 잠금을 풀고, 이동 입력이 있으면 바로 끝낸다
        if (IsEntering && !_recovering && progress >= _profile.MoveCancelStart)
        {
            _recovering = true;

            if (EnterRecovery())
            {
                End();
                return;
            }
        }

        if (IsEntering && _recovering && PlayerMove.HasMoveInput)
        {
            End();
            return;
        }

        if (progress >= 1f) End();
    }

    // --------------------- 파티 접점이 부르는 함수 ------------------------------------------

    // 퇴장을 시작한다. 사용권을 못 얻으면 false (죽었거나 다른 행동 중)
    // parried = 패링 타이밍에 교체해서 빠지는가 (바로 사라지는 수치를 쓴다)
    public bool BeginExit(Vector3 direction, bool parried)
    {
        if (!TryAcquire()) return false;

        PlayerBTransitionProfile profile = _data.GetExit(parried);

        IsParryEntrance = false;

        // 뒤로 물러나는 퇴장: 카메라 쪽 대신 B 등 뒤(좌우로 비스듬히)로
        Vector3 exitDirection = profile.BackFromBody ? GetBodyBackDirection(profile.SideAngle) : FlatDirection(direction);

        Begin(profile, exitDirection, profile.Distance, entering: false);
        _motor.SetHeightControl(profile.Height > 0f); // 솟구치는 동안은 높이를 코드가 정한다
        return true;
    }

    // 등장을 시작한다: destination에서 direction 반대쪽으로 떨어진 곳으로 옮겨 놓고 destination을 향해 달리게 한다
    // 패링 교체인데 신호를 보낸 적을 모르면 패링으로 보지 않는다 (받아칠 적을 모른다)
    // parrySource = 패링 신호를 보낸 적 (패링 교체가 아니면 null)
    public bool BeginEntrance(Vector3 destination, Vector3 direction, PartySwitchKind kind, Transform parrySource)
    {
        if (!TryAcquire()) return false;

        if (kind == PartySwitchKind.Parry && parrySource == null) kind = PartySwitchKind.Normal;

        PlayerBTransitionProfile profile = _data.GetEntrance(kind);
        Vector3 forward = FlatDirection(direction);

        // 패링 등장: 적 바로 앞(이전 캐릭터가 있던 쪽)에 도착한다
        if (kind == PartySwitchKind.Parry && profile.StopDistance > 0f)
        {
            destination = ClampToWall(destination, GetPointInFrontOf(parrySource.position, destination, forward, profile.StopDistance));
        }

        // 좌우는 무작위. 출발 지점에서 도착 지점을 향해 비스듬히 달려 들어온다
        float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 start = destination - forward * profile.Distance + right * (side * profile.SideOffset);
        start = FindGround(ClampToWall(destination, start), destination.y); // A처럼 사이에 벽이 있으면 벽 앞에서 출발한다

        Vector3 toDestination = destination - start;
        toDestination.y = 0f;
        Vector3 runDirection = toDestination.sqrMagnitude > 0.0001f ? toDestination.normalized : forward;

        _motor.TeleportFeet(start);
        transform.rotation = Quaternion.LookRotation(runDirection, Vector3.up);

        // 등장 이동은 A와 같게: 수평은 코드가 일정한 속도로 옮기고(ApplyMovement), 높이는 중력과 땅이 정한다
        // (예전에는 충돌·중력 없이 위치를 직접 옮겨서, 경사에서 뜨거나 묻혀 보였다)
        IsParryEntrance = kind == PartySwitchKind.Parry;
        Begin(profile, runDirection, toDestination.magnitude, entering: true);
        return true;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private void Begin(PlayerBTransitionProfile profile, Vector3 direction, float travelDistance, bool entering)
    {
        _profile = profile;
        _direction = direction;
        _travelDistance = travelDistance;
        _moved = 0f;
        _risen = 0f;
        _recovering = false;
        IsEntering = entering;

        Run(); // 시간 0, 이동·점프 잠금
        _motor.StopRootMotion();
        _motor.SetRootRotation(false);

        if (profile.StartEffect != null)
        {
            GameObject effect = Instantiate(profile.StartEffect, transform.position, transform.rotation);
            Destroy(effect, profile.StartEffectLifetime);
        }

        // 몸에 붙어 따라다니는 이펙트 (끝나면 ReleaseBodyEffect가 떼어 낸다)
        ReleaseBodyEffect();

        if (profile.BodyEffect != null) _bodyEffect = Instantiate(profile.BodyEffect, transform.position, transform.rotation, transform);

        // 클립을 넣었으면 공용 상태에 끼워 재생 (Animator에 상태를 만들지 않아도 된다), 없으면 상태 이름으로
        if (profile.Clip != null)
        {
            _animator.PlayClip(profile.Clip, profile.StateName, profile.BlendTime, 0f, profile.Clip.length / profile.Duration);
        }
        else if (!string.IsNullOrEmpty(profile.StateName))
        {
            _animator.PlayAction(profile.StateName, profile.BlendTime, 0f, 1f);
        }

        if (_hurtbox != null) _hurtbox.GrantInvincibility(profile.Duration);
    }

    // B 등 뒤 방향에서 좌우 한쪽으로 angle(도)만큼 돌린 수평 방향 (왼쪽·오른쪽은 무작위)
    private Vector3 GetBodyBackDirection(float angle)
    {
        Vector3 back = -transform.forward;
        back.y = 0f;

        if (back.sqrMagnitude < 0.0001f) back = Vector3.back;

        float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        return Quaternion.AngleAxis(side * angle, Vector3.up) * back.normalized;
    }

    // 몸 이펙트를 떼어 내고 새 불꽃만 멈춘다 (이미 튄 불꽃은 남았다가 사라진다). B가 꺼지기 전에 불러야 한다
    private void ReleaseBodyEffect()
    {
        if (_bodyEffect == null) return;

        ParticleSystem[] systems = _bodyEffect.GetComponentsInChildren<ParticleSystem>();

        for (int i = 0; i < systems.Length; i++) systems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);

        _bodyEffect.transform.SetParent(null, true);
        Destroy(_bodyEffect, _profile != null ? _profile.BodyEffectLifetime : 1f);
        _bodyEffect = null;
    }

    // 진행도 u(0~1)에서 간 비율 = 1-(1-u)^k. k = 1이면 일정한 속도, 클수록 처음에 훨씬 빠르다 (총 거리는 같다)
    // 등장은 A처럼 항상 일정한 속도(k = 1)로 달려 들어온다. 퇴장만 LaunchEase를 쓴다
    // 목표 거리까지 남은 만큼만 옮기므로 프레임이 들쭉날쭉해도 총 거리가 어긋나지 않는다
    private void ApplyMovement(float progress)
    {
        float ease = IsEntering ? 1f : _profile.LaunchEase;
        float ratio = 1f - Mathf.Pow(1f - progress, ease);

        float distance = _travelDistance * ratio;
        _motor.MoveHorizontal(_direction * (distance - _moved));
        _moved = distance;

        // 퇴장은 위로도 솟구친다
        if (!IsEntering && _profile.Height > 0f)
        {
            float height = _profile.Height * ratio;
            _motor.MoveBy(Vector3.up * (height - _risen));
            _risen = height;
        }
    }

    // 끝까지 갔거나 이동으로 끊었을 때
    private void End()
    {
        bool entering = IsEntering;

        Finish(); // 사용권 반납, 잠금 해제
        ReleaseBodyEffect(); // 퇴장이 끝나면 파티 매니저가 B를 끄므로 그 전에 떼어 낸다
        _motor.SetHeightControl(false);
        _animator.PlayLocomotion(ReturnBlendTime);
        TransitionEnded?.Invoke(entering);
    }

    // 다른 행동이나 죽음이 사용권을 가져갔을 때. 파티 매니저가 기다리지 않도록 알린다
    protected override void OnInterrupted()
    {
        ReleaseBodyEffect();
        _motor.SetHeightControl(false);
        TransitionInterrupted?.Invoke(IsEntering);
    }

    // 적 앞 distance(m) 지점. 적 → 이전 캐릭터 자리 방향으로 (겹쳐 있으면 카메라 쪽으로)
    private static Vector3 GetPointInFrontOf(Vector3 enemy, Vector3 previousSpot, Vector3 cameraForward, float distance)
    {
        Vector3 away = previousSpot - enemy;
        away.y = 0f;

        if (away.sqrMagnitude < 0.0001f) away = -cameraForward;

        Vector3 point = enemy + away.normalized * distance;
        point.y = previousSpot.y;
        return point;
    }

    // 출발 지점 바로 아래의 땅. 못 찾으면 도착 지점 높이에 둔다
    // from(서 있을 수 있는 몸 위치)에서 같은 높이의 to까지 곧게 갈 때, 처음 막히는 곳 앞의 위치. 막히지 않으면 to (A의 PlayerAPartyTransition과 같은 규칙)
    // 순간이동은 벽을 무시하므로 옮기기 전에 확인한다. 발 쪽 낮은 턱(Step Offset 아래)과 캐릭터(자신, 동료, 적)는 길을 막는 것으로 보지 않는다
    private Vector3 ClampToWall(Vector3 from, Vector3 to)
    {
        const float WallSkin = 0.15f;             // 막힌 곳에서 이만큼(m) 앞에 선다
        const float WallProbeRadiusScale = 0.9f;  // 검사 캡슐은 몸보다 조금 가늘게 (옆에 닿아 있는 벽은 길을 막은 것으로 보지 않게)

        Vector3 delta = to - from;
        float distance = delta.magnitude;

        if (distance < 0.01f || !_motor.TryGetComponent(out CharacterController body)) return to;

        Vector3 direction = delta / distance;
        float radius = body.radius * WallProbeRadiusScale;
        float halfHeight = body.height * 0.5f;
        float bottomOffset = body.stepOffset + radius - halfHeight;
        Vector3 center = from + body.center;
        Vector3 bottom = center + Vector3.up * bottomOffset;
        Vector3 top = center + Vector3.up * Mathf.Max(bottomOffset, halfHeight - radius);

        // 교체할 때만 부르므로 할당을 감수하고 전부 받는다
        RaycastHit[] hits = Physics.CapsuleCastAll(bottom, top, radius, direction, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        float allowed = distance;

        foreach (RaycastHit hit in hits)
        {
            if (Physics.GetIgnoreLayerCollision(body.gameObject.layer, hit.collider.gameObject.layer)
                || CombatHit.IsOwn(hit.collider, _motor.transform.root)
                || hit.collider.GetComponentInParent<ITargetable>() != null
                || hit.collider.GetComponentInParent<CharacterController>() != null)
                continue;

            allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - WallSkin));
        }

        return from + direction * allowed;
    }

    private static Vector3 FindGround(Vector3 point, float fallbackY)
    {
        Vector3 origin = new Vector3(point.x, fallbackY + GroundProbeHeight, point.z);

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, GroundProbeHeight + GroundProbeDepth, ~0, QueryTriggerInteraction.Ignore))
        {
            return hit.point;
        }

        return new Vector3(point.x, fallbackY, point.z);
    }

    private Vector3 FlatDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
    }
}
