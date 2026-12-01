using UnityEngine;
using UnityEngine.Serialization;

// B의 행동의 뼈대 (공격, 스킬, 회피, 피격)
// 이것의 자식 클래스는 "언제 시작", "무엇을 하는지"만 정한다
// 시작, 끝 끊김의 규칙을 맡는다
//
// B 사용권: TryAquire()로 PlayerBActionOwner의 사용권을 얻는다
// Finish()에서 반납한다
// 버튼 잠금: Run()에서 이동, 점프를 잠근다
// Finish(), 끊김, 후반 구간에서 잠금을 해제한다
// 시간: 자식 클래스가 Tick()으로 진행시키고, Elapsed로 흐른 시간을 본다
// 끊김: 다른 행동이 사용권을 가져가면 OnInterruped()가 호출된다
public abstract class PlayerBAction : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [SerializeField] private PlayerBMove _playerMove;
    [FormerlySerializedAs("_playerState")] // 예전 이름 / 프리팹에 연결해 둔 값을 그대로 가져온다
    [SerializeField] private PlayerBActionOwner _actionOwner;

    // 자식 클래스는 이 프로퍼티로 읽기만 한다
    protected PlayerBInputHandler InputHandler => _inputHandler;
    protected PlayerBMove PlayerMove => _playerMove;
    protected PlayerBActionOwner ActionOwner => _actionOwner;

    private bool _running; // 행동이 실행 중인가 (사용권이 있는 동안 true)
    private bool _holdingLock; // 행동이 입력 잠금을 걸어 놓았나
    private float _elapsed; // 행동이 실행된 뒤 흐른 시간

    // --------------------- 다음은 자식 클래스가 반드시 구현해야 한다 ------------------------

    // 행동의 종류 (예: PlayerBActionType.Attack)
    protected abstract PlayerBActionType OwnedAction { get; }

    // 다른 행동이 사용권을 가져가서 실행이 끊긴 상황, 자기 상태만 정리한다
    protected abstract void OnInterrupted();

    // --------------------- 자식 클래스가 읽는 값 -----------------------------------------
    protected bool IsRunning => _running;
    protected float Elapsed => _elapsed;

    // --------------------- Unity 함수 -------------------------------------------------
    protected virtual void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();
        if (_playerMove == null) _playerMove = GetComponent<PlayerBMove>();
        if (_actionOwner == null) _actionOwner = GetComponent<PlayerBActionOwner>();

        if (_inputHandler == null || _playerMove == null || _actionOwner == null)
        {
            Debug.LogError($"{GetType().Name}에 필요한 참조가 연결되지 않았습니다.", this);
            enabled = false;
        }
    }

    protected virtual void OnEnable()
    {
        if (_actionOwner != null)
        {
            _actionOwner.ActionChanged += HandleActionChanged;
        }
    }

    // 행동이 꺼질 때 정리 (잠금이 남아서 B가 굳으면 안 된다)
    protected virtual void OnDisable()
    {
        if (_actionOwner != null)
        {
            _actionOwner.ActionChanged -= HandleActionChanged;
        }

        if (!_running) return;

        _running = false;
        _actionOwner.EndAction(OwnedAction);
        ReleaseLock();
    }

    // --------------------------- 자식 클래스가 부르는 함수 --------------------------------

    // 1. B 사용권을 얻는다
    // 더 높거나 같은 우선순위 행동이 진행 중이면 false
    // 이미 자기가 가진 행동이 실행 중이면 true (예: 콤보 2타)
    protected bool TryAcquire()
    {
        return _actionOwner.TryBeginAction(OwnedAction);
    }

    // 2. 사용권을 얻은 뒤, 행동을 실행한다
    // 시간을 0으로 초기화, 이동, 점프를 잠근다
    protected void Run()
    {
        _running = true;
        _elapsed = 0f;
        HoldLock();

        // 콤보로 같은 행동을 실행하면, 후반 구간 표시가 남아있다. 직접 끄자
        _actionOwner.SetRecovery(OwnedAction, false);
    }

    // 3. 매 프레임 자식 클래스의 Update에서 호출
    // 시간을 진행시킨다
    protected void Tick()
    {
        _elapsed += PlayerTime.DeltaTime;
    }

    // 4. 행동의 마무리 동작에 들어서면 호출된다 (언제 부를지는 자식 클래스에서 정한다)
    // 이동, 점프 잠금을 해제한다
    // 이동 입력이 있으면 true -> 자식 클래스는 이때 Finish로 끝내고 바로 이동한다
    protected bool EnterRecovery()
    {
        _actionOwner.SetRecovery(OwnedAction, true);
        ReleaseLock();
        return _playerMove.HasMoveInput;
    }

    // 5. 행동을 끝낸다 - 사용권 반납, 잠금 해제
    // _running을 먼저 내리므로, 반납 때 생기는 ActionChanged에서 OnInterrupted가 호출되지 않는다
    protected void Finish()
    {
        _running = false;
        _actionOwner.EndAction(OwnedAction);
        ReleaseLock();
    }

    // 6. 몸을 direction 쪽으로 바로 돌린다 (높이는 무시). 방향이 거의 0이면 그대로 둔다
    protected void TurnTo(Vector3 direction)
    {
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f) return;

        transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
    }

    // 7. 누르고 있는 이동 방향으로 몸을 돌린다 (입력이 없으면 그대로). 행동을 시작할 때 쓴다
    protected void TurnToInputDirection()
    {
        TurnTo(_playerMove.InputDirection);
    }

    // ---------------------- 내부 처리 ----------------------------------------

    // 행동에 따른 잠금
    // 행동이 한 번만 건다. 이미 걸려 있으면 또 걸지 않는다
    private void HoldLock()
    {
        if (_holdingLock) return;

        _inputHandler.Lock(PlayerBLockReason.Action);
        _holdingLock = true;
    }

    // 행동에 의한 잠금 해제. 안 걸었으면 넘어간다
    private void ReleaseLock()
    {
        if (!_holdingLock) return;

        _inputHandler.Unlock(PlayerBLockReason.Action);
        _holdingLock = false;
    }

    // 다른 행동이 사용권을 가져갔을 때
    // 자신만 정리한다
    private void HandleActionChanged(PlayerBActionType previous, PlayerBActionType next)
    {
        if (previous != OwnedAction || next == OwnedAction || !_running) return;

        _running = false;
        ReleaseLock();
        OnInterrupted();
    }
}