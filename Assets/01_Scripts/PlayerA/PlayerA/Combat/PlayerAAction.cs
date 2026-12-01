using UnityEngine;
using UnityEngine.Serialization;

// 이동을 넘겨받는 행동(공격, 대시, 이후 스킬)의 공통 뼈대.
// 한 번 실행되는 동안의 공통 규칙을 여기서 맡고, 자식은 "언제 시작하고 무엇을 하는지"만 정한다.
//
//   소유권:     TryAcquire()로 PlayerAState의 소유권을 얻고, Finish()에서 반납한다
//   이동 제어:  Run(control)에서 PlayerAMove.BeginControl, Finish()에서 EndControl
//   길이:       애니메이션이 SetAnimationLength로 알려 준 길이 x EndNormalizedTime = ActiveDuration
//               (받지 못하면 ResolveAnimationLength가 경고하고 기본값을 쓴다)
//   경과 시간:  자식이 원하는 시점에 Tick()으로 진행시키고, HasPassed(비율)로 구간을 확인한다
//   끊김:       다른 행동이 소유권을 가져가면 OnInterrupted()가 불린다 (이동 제어는 새 소유자가 덮어쓰므로 건드리지 않는다)
public abstract class PlayerAAction : MonoBehaviour
{
    // 애니메이션이 길이를 알려 주지 않았을 때(상태 이름 오타 등) 쓰는 안전값
    private const float FallbackAnimationLength = 0.6f;

    [Header("References")]
    [FormerlySerializedAs("_inputHandler")]
    [SerializeField]
    protected PlayerInputHandler InputHandler;
    [FormerlySerializedAs("_playerMove")]
    [SerializeField]
    protected PlayerAMove PlayerMove;
    [FormerlySerializedAs("movement")]
    [FormerlySerializedAs("_motor")]
    [SerializeField]
    protected PlayerAMotor Motor;
    [FormerlySerializedAs("_playerState")]
    [SerializeField]
    protected PlayerAState PlayerState;

    private bool _running;
    private float _elapsed;
    private float _animationLength;

    // 이 행동이 PlayerAState에서 쓰는 소유권 이름
    protected abstract PlayerAState.ActionState OwnedAction { get; }

    // 이번 실행을 애니메이션의 몇 % 지점에서 끝낼지 (0.05~1)
    protected abstract float EndNormalizedTime { get; }

    // 다른 행동이 소유권을 가져가서 이번 실행이 끊겼을 때. 자기 상태만 정리한다
    protected abstract void OnInterrupted();

    // 이번 실행이 진행 중인지 (소유권을 가지고 있는 동안)
    protected bool IsRunning => _running;

    // 이번 실행이 시작된 뒤 흐른 시간(초)
    protected float Elapsed => _elapsed;

    // 이번 실행의 길이(초) = 애니메이션 길이 x EndNormalizedTime
    protected float ActiveDuration => _animationLength * EndNormalizedTime;

    // 이번 실행의 시작 이벤트를 구독한 애니메이션이 같은 프레임 안에 호출해서 실제 재생 시간(초)을 알려 준다
    public void SetAnimationLength(float seconds)
    {
        if (seconds > 0f)
            _animationLength = seconds;
    }

    protected virtual void Awake()
    {
        if (InputHandler == null || PlayerMove == null || Motor == null || PlayerState == null)
        {
            Debug.LogError($"{GetType().Name}에 필요한 참조가 연결되지 않았습니다.", this);
            enabled = false;
            return;
        }

        // 행동 컴포넌트는 몸(PlayerAMotor)의 자식 오브젝트에 붙어 있다. 그 오브젝트가 몸과 다른 방향으로 돌아 있으면
        // transform.forward를 몸 방향으로 쓰는 코드가 조용히 틀어진다. 몸 방향은 Motor.Forward / Motor.FaceSnap으로 읽고 돌린다
        if (Quaternion.Angle(transform.rotation, Motor.transform.rotation) > 1f)
            Debug.LogWarning($"{GetType().Name}이 붙은 오브젝트가 몸과 다른 방향으로 돌아 있습니다. 몸 방향은 Motor.Forward / Motor.FaceSnap을 쓰세요.", this);
    }

    protected virtual void OnEnable()
    {
        if (PlayerState != null)
            PlayerState.ActionChanged += HandleActionChanged;
    }

    // 꺼질 때 진행 중이면 조용히 정리한다 (끝 이벤트는 보내지 않는다)
    protected virtual void OnDisable()
    {
        if (PlayerState != null)
            PlayerState.ActionChanged -= HandleActionChanged;

        if (!_running)
            return;

        _running = false;
        if (PlayerState != null) PlayerState.EndAction(OwnedAction);
        if (PlayerMove != null) PlayerMove.EndControl();
    }

    // 소유권을 얻는다. 우선순위가 낮거나 같은 다른 행동이 진행 중이면 false.
    // 이미 자기가 소유 중이면(콤보 이어치기) 이벤트 없이 true
    protected bool TryAcquire()
    {
        return PlayerState.TryBeginAction(OwnedAction);
    }

    // 소유권을 얻은 뒤 이번 실행을 시작한다: 시간과 길이를 초기화하고 이동 제어를 넘겨받는다.
    // 이어서 자식이 시작 이벤트를 보내고 ResolveAnimationLength를 부른다
    protected void Run(PlayerAMoveControl control)
    {
        _running = true;
        _elapsed = 0f;
        _animationLength = 0f;
        PlayerMove.BeginControl(control);

        // 같은 행동을 이어서 시작할 때(콤보)는 소유자가 바뀌지 않아 후반 구간 표시가 남아 있으므로 직접 닫는다
        PlayerState.SetActionCancelable(OwnedAction, false);
    }

    // 이번 실행을 playbackSpeed배로 재생할 때 길이를 그만큼 줄인다 (2면 절반 시간). 길이를 받은 뒤, ResolveAnimationLength 전에 부른다
    protected void ScaleAnimationLength(float playbackSpeed)
    {
        if (playbackSpeed > 0f && _animationLength > 0f)
            _animationLength /= playbackSpeed;
    }

    // 시작 이벤트 직후에 부른다. 애니메이션이 길이를 알려 주지 않았으면 경고하고 기본값을 쓴다
    protected void ResolveAnimationLength(string label)
    {
        if (_animationLength > 0f)
            return;

        Debug.LogWarning(
            $"{label} 애니메이션 길이를 받지 못해 기본값({FallbackAnimationLength}초)을 씁니다. " +
            "상태 이름과 PlayerAAnimController를 확인하세요.",
            this);

        _animationLength = FallbackAnimationLength;
    }

    // 행동이 시작될 때 한 번 밀어 준다 (속도감용). 방향은 direction(수평) 기준의 로컬 값이다: X = 오른쪽, Y = 앞.
    // orbitProvider가 있고 옆으로 미는 방향이면 타겟 주위를 도는 이동, 아니면 직선(curveAngle이 있으면 곡선)으로 간다
    protected void PushImpulse(Vector3 direction, Vector2 localDirection, float strength, float curveAngle,
        PlayerAMotor.OrbitCenterProvider orbitProvider = null)
    {
        if (strength <= 0f || localDirection.sqrMagnitude < 0.0001f)
            return;

        Vector3 forward = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;

        if (forward.sqrMagnitude < 0.0001f)
            forward = transform.forward;

        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector2 local = localDirection.normalized;
        Vector3 push = (right * local.x + forward * local.y).normalized * strength;

        bool lateral = Mathf.Abs(local.x) > Mathf.Abs(local.y);

        if (orbitProvider != null && lateral)
            Motor.AddOrbitImpulse(push, orbitProvider);
        else
            Motor.AddImpulse(push, curveAngle);
    }

    // speed배 빠르게(느리게) 진행시킨다. 모션을 구간별로 다른 배속으로 재생할 때 모션 진행도와 맞춘다
    protected void Tick(float speed = 1f)
    {
        _elapsed += PlayerTime.DeltaTime * speed;
    }

    // 이번 실행이 길이의 이 비율(0~1)을 지났는지. 1이면 끝났는지
    protected bool HasPassed(float normalized)
    {
        return _elapsed >= ActiveDuration * normalized;
    }

    // 후반 구간 규칙 (모든 행동 공통). 길이의 start 비율을 지나면
    //   - 우선순위가 낮은 행동도 이 행동을 끊고 이어받을 수 있게 열고
    //   - 이동 입력이 있으면 true를 돌려준다 (자식은 이때 스스로 끝내서 바로 이동으로 이어 간다)
    protected bool CheckRecovery(float start)
    {
        if (!HasPassed(start))
            return false;

        PlayerState.SetActionCancelable(OwnedAction, true);
        return PlayerMove.HasMoveInput;
    }

    // 스스로 끝낸다: 소유권을 반납하고 입력 이동으로 돌려놓는다.
    // running을 먼저 내리므로 이 반납으로 생기는 ActionChanged에서는 OnInterrupted가 불리지 않는다
    protected void Finish()
    {
        _running = false;
        PlayerState.EndAction(OwnedAction);
        PlayerMove.EndControl();
    }

    private void HandleActionChanged(PlayerAState.ActionState previous, PlayerAState.ActionState next)
    {
        if (previous != OwnedAction || next == OwnedAction || !_running)
            return;

        _running = false;
        OnInterrupted();
    }
}
