using System;
using UnityEngine;

// 캐릭터 교체 때의 퇴장/등장 행동. 둘 다 같은 소유권(Transition)을 쓰고, 진행하는 동안 무적이다.
//   퇴장: 몸은 그대로 두고 주어진 방향(카메라 쪽)으로 위로 솟구치며 세게 뒤로 튀어 나간다 (시작 순간이 가장 빠르다).
//         끝나면 TransitionEnded(false)를 보내고, 사라지는 건 파티 매니저가 한다.
//   등장: 도착 지점에서 방향 반대쪽으로 거리만큼, 좌우 중 한쪽으로 조금 어긋난 곳에 나타나 도착 지점으로 달려 들어오는 모션.
//         어긋나게 해서 퇴장하는 캐릭터와 동선이 겹치지 않는다.
//         그 사이에 벽이 있으면 벽 앞에서 출발한다 (순간이동으로 벽을 넘지 않게).
//         타겟을 잡고 전투 중에 교체했다면 전투 등장 설정(PlayerAStat.Party.CombatEntrance)으로 들어온다.
//         패링 타이밍에 교체했다면 패링 등장 설정(PlayerAStat.Party.ParryEntrance)으로 들어오고, 시작 순간 연출과 진행도 큐가 나간다.
//         후반(이동 취소 시작 이후)에는 이동 입력이 등장을 끊는다.
// 소유권, 이동 제어, 길이, 경과 시간, 끊김 처리는 PlayerAAction이 맡는다.
// 이동은 코드(Code 방식)가 한다. 등장은 속도가 일정하고(이동 거리 / 행동 길이), 퇴장은 폭발력 값으로 시작이 빠르고 갈수록 느려진다.
// 어느 쪽이든 행동 길이 동안 가는 총 거리와 높이는 스탯 값과 같다. 모션의 루트모션은 쓰지 않는다.
[DefaultExecutionOrder(PlayerAExecutionOrder.Transition)]
public class PlayerAPartyTransition : PlayerAAction
{
    // 검사 캡슐이 막힌 곳에서 이만큼(m) 앞에 선다. 캡슐이 몸보다 가는 만큼과 틈을 합친 값이라 몸이 벽에 겹치지 않는다
    private const float WallSkin = 0.15f;

    // 벽 검사 캡슐은 몸보다 조금 가늘게 한다 (도착 지점 옆에 닿아 있는 벽을 길을 막은 것으로 보지 않게)
    private const float WallProbeRadiusScale = 0.9f;

    [SerializeField] private PlayerAHurtbox _hurtbox;

    // 모션이 시작될 때 (애니메이션이 ActiveProfile로 상태를 재생하고 길이를 알려 준다). 모션 없이 시작하면 불리지 않는다
    public event Action TransitionStarted;
    // 끝까지 갔거나 입력으로 끊겼을 때 (true: 등장, false: 퇴장)
    public event Action<bool> TransitionEnded;
    // 다른 행동이나 죽음이 소유권을 가져가서 끊겼을 때 (true: 등장, false: 퇴장)
    public event Action<bool> TransitionInterrupted;

    public bool IsEntering { get; private set; }

    // 이번 등장이 패링 타이밍 교체로 시작된 것인지 (끝난 뒤 반격 공격을 할지 정하는 데 쓴다)
    public bool IsParryEntrance { get; private set; }

    private ulong _cuesFiredMask;  // 이번 행동에서 이미 낸 게임필 큐

    // 이번 행동에서 가는 수평 거리 (퇴장은 스탯의 거리, 등장은 출발 지점에서 도착 지점까지)
    private float _travelDistance;
    public bool IsTransitioning => IsRunning;
    public PlayerAPartyStatData.TransitionProfile ActiveProfile { get; private set; }

    protected override PlayerAState.ActionState OwnedAction => PlayerAState.ActionState.Transition;
    protected override float EndNormalizedTime => ActiveProfile != null ? ActiveProfile.EndNormalizedTime : 1f;

    protected override void Awake()
    {
        base.Awake();

        if (!enabled)
            return;

        if (_hurtbox == null)
            Debug.LogWarning("PlayerAPartyTransition에 PlayerAHurtbox가 연결되지 않아 퇴장/등장 중 무적이 되지 않습니다.", this);
    }

    // 퇴장을 시작한다. 소유권을 얻지 못하면 false (죽었거나 다른 행동 중)
    public bool BeginExit(Vector3 direction)
    {
        if (!TryAcquire())
            return false;

        IsParryEntrance = false;
        Begin(PlayerAStat.Party.Exit, FlatDirection(direction), PlayerAStat.Party.Exit.Distance, entering: false, shakeDirection: null);
        return true;
    }

    // 등장을 시작한다: destination에서 direction 반대쪽으로 거리만큼, 좌우 한쪽으로 조금 어긋난 곳으로 옮겨 놓고 destination을 향해 달리게 한다
    // parry가 있으면 패링 타이밍 교체다: 패링 등장 설정을 쓰고, 연출의 흔들림 방향은 신호를 보낸 적에게서 도착 지점 쪽이다
    public bool BeginEntrance(Vector3 destination, Vector3 direction, PartySwitchKind kind, ParrySignal? parry = null)
    {
        if (!TryAcquire())
            return false;

        // 패링 교체인데 신호가 없으면 패링 연출을 낼 수 없으므로 일반 등장으로 본다
        if (kind == PartySwitchKind.Parry && !parry.HasValue)
            kind = PartySwitchKind.Normal;

        PlayerAPartyStatData.TransitionProfile profile = GetEntranceProfile(kind);
        Vector3 forward = FlatDirection(direction);

        // 패링 등장: 이전 캐릭터 자리 대신 신호를 보낸 적 바로 앞에 도착한다 (PlayerB와 같은 규칙)
        if (kind == PartySwitchKind.Parry && profile.StopDistance > 0f && parry.Value.Source != null)
            destination = ClampToWall(destination, GetPointInFrontOf(parry.Value.Source.transform.position, destination, forward, profile.StopDistance));

        // 왼쪽/오른쪽은 무작위. 출발 지점에서 도착 지점을 향해 비스듬히 달려 들어온다
        float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 start = ClampToWall(destination, destination - forward * profile.Distance + right * (side * profile.LateralOffset));

        Vector3 toDestination = Vector3.ProjectOnPlane(destination - start, Vector3.up);
        Vector3 runDirection = toDestination.sqrMagnitude > 0.0001f ? toDestination.normalized : forward;

        Motor.Teleport(start);
        Motor.FaceSnap(runDirection);

        IsParryEntrance = kind == PartySwitchKind.Parry;
        Begin(profile, runDirection, toDestination.magnitude, entering: true,
            shakeDirection: kind == PartySwitchKind.Parry ? GetShakeDirection(parry.Value, destination) : (Vector3?)null);
        return true;
    }

    // 적 앞 distance(m) 지점. 적 → 이전 캐릭터 자리 방향으로 (겹쳐 있으면 카메라 쪽으로)
    private static Vector3 GetPointInFrontOf(Vector3 enemy, Vector3 previousSpot, Vector3 cameraForward, float distance)
    {
        Vector3 away = previousSpot - enemy;
        away.y = 0f;

        if (away.sqrMagnitude < 0.0001f)
            away = -cameraForward;

        Vector3 point = enemy + away.normalized * distance;
        point.y = previousSpot.y;
        return point;
    }

    // from(서 있을 수 있는 몸 위치)에서 같은 높이의 to까지 곧게 갈 때, 처음 막히는 곳 앞의 위치. 막히지 않으면 to.
    // 순간이동은 벽을 무시하므로 옮기기 전에 확인한다. 발에서 CharacterController의 Step Offset 아래(낮은 턱)와
    // 캐릭터(자신, 동료, 적)는 길을 막는 것으로 보지 않는다
    private Vector3 ClampToWall(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        CharacterController body = Motor.GetComponent<CharacterController>();

        if (distance < 0.01f)
            return to;

        Vector3 direction = delta / distance;
        float radius = body.radius * WallProbeRadiusScale;
        float halfHeight = body.height * 0.5f;
        float bottomOffset = body.stepOffset + radius - halfHeight;
        Vector3 center = from + body.center;
        Vector3 bottom = center + Vector3.up * bottomOffset;
        Vector3 top = center + Vector3.up * Mathf.Max(bottomOffset, halfHeight - radius);

        // 교체할 때만 부르므로 할당을 감수하고 전부 받는다 (고정 크기 버퍼는 넘치면 가장 가까운 벽이 빠질 수 있다)
        RaycastHit[] hits = Physics.CapsuleCastAll(bottom, top, radius, direction, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        float allowed = distance;

        foreach (RaycastHit hit in hits)
        {
            if (Physics.GetIgnoreLayerCollision(body.gameObject.layer, hit.collider.gameObject.layer)
                || CombatHit.IsOwn(hit.collider, Motor.transform.root)
                || hit.collider.GetComponentInParent<ITargetable>() != null)
                continue;

            allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - WallSkin));
        }

        return from + direction * allowed;
    }

    private static PlayerAPartyStatData.TransitionProfile GetEntranceProfile(PartySwitchKind kind)
    {
        switch (kind)
        {
            case PartySwitchKind.Parry: return PlayerAStat.Party.ParryEntrance;
            case PartySwitchKind.Combat: return PlayerAStat.Party.CombatEntrance;
            default: return PlayerAStat.Party.Entrance;
        }
    }

    private void Begin(PlayerAPartyStatData.TransitionProfile profile, Vector3 direction, float travelDistance,
        bool entering, Vector3? shakeDirection)
    {
        ActiveProfile = profile;
        IsEntering = entering;
        _travelDistance = travelDistance;

        // 등장은 달려 들어오므로 몸이 이동 방향을 향한다. 퇴장은 몸을 그대로 두고 뒤로 튀어 나간다
        Run(PlayerAMoveControl.Code(direction, rotateBody: entering));
        Motor.ClearImpulse();

        _cuesFiredMask = 0;
        GameFeel.Play(PlayerState, profile.Feel, shakeDirection);

        if (string.IsNullOrEmpty(profile.StateName))
        {
            SetAnimationLength(profile.NoMotionDuration);
        }
        else
        {
            TransitionStarted?.Invoke();
            ResolveAnimationLength(entering ? "등장" : "퇴장");
        }

        if (_hurtbox != null)
            _hurtbox.GrantInvincibility(ActiveDuration);
    }

    private void Update()
    {
        if (!IsRunning)
            return;

        if (HasPassed(1f) || (IsEntering && CheckRecovery(ActiveProfile.MoveCancelStart)))
        {
            bool entering = IsEntering;
            Finish();
            TransitionEnded?.Invoke(entering);
            return;
        }

        Tick();

        // 게임필 큐: 진행도가 지난 것을 한 번씩 낸다
        FeelCue.PlayDue(ActiveProfile.Cues, ref _cuesFiredMask, ActiveDuration > 0f ? Elapsed / ActiveDuration : 1f, PlayerState);

        ApplyMovement();
    }

    // 흔들림 방향: 신호를 보낸 적에게서 도착 지점 쪽 (수평). 적이 없거나 겹쳐 있으면 프로필의 기본 방향을 쓴다
    private static Vector3? GetShakeDirection(ParrySignal signal, Vector3 position)
    {
        if (signal.Source == null)
            return null;

        Vector3 away = position - signal.Source.transform.position;
        away.y = 0f;

        if (away.sqrMagnitude < 0.0001f)
            return null;

        return away.normalized;
    }

    // 이번 프레임의 속도를 정한다. 진행도 u(0~1)에서 위치가 1-(1-u)^k 로 늘도록 속도를 k(1-u)^(k-1) x 총량/길이 로 준다.
    // k = 1이면 일정한 속도, 클수록 처음에 훨씬 빠르다. 총량(거리, 높이)은 k와 상관없이 같다
    private void ApplyMovement()
    {
        float duration = Mathf.Max(ActiveDuration, 0.01f);
        float u = Mathf.Clamp01(Elapsed / duration);
        float k = IsEntering ? 1f : Mathf.Max(1f, ActiveProfile.LaunchEase);
        float shape = k * Mathf.Pow(1f - u, k - 1f);

        PlayerMove.SetControlSpeed(shape * _travelDistance / duration);

        // 퇴장은 위로도 솟구친다 (중력은 매 프레임 이 값으로 덮어쓴다)
        if (!IsEntering && ActiveProfile.Height > 0f)
            Motor.SetVerticalVelocity(shape * ActiveProfile.Height / duration);
    }

    // 다른 행동이나 죽음이 소유권을 가져갔을 때. 파티 매니저가 기다리지 않도록 알린다
    protected override void OnInterrupted()
    {
        TransitionInterrupted?.Invoke(IsEntering);
    }

    private Vector3 FlatDirection(Vector3 direction)
    {
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
        return flat.sqrMagnitude > 0.0001f ? flat.normalized : Motor.Forward;
    }
}
