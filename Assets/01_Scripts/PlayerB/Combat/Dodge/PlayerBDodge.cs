using System;
using UnityEngine;

// 우클릭 회피 (정면 회피)
// 사용권·잠금·시간·끊김 규칙은 PlayerBAction이 맡는다
//
// 방향: 이동 입력이 있으면 그쪽으로 몸을 돌려 앞으로 구른다
//       없으면 뒤로 간다. BackTurnAround면 먼저 뒤돌아 미끄러지고, 모션의 회전(루트 회전)으로 다시 앞을 본다
// 공중: 점프·공격 중 공중에서도 쓸 수 있다. 한 번 뜰 때 1번만 (땅에 닿으면 다시 충전), 연속 횟수는 땅과 같이 센다
//       입력 방향(없으면 정면)으로 AirDistance만큼 수평으로 미끄러지고, 시작할 때 낙하 속도를 0으로 (공중에서 멈칫)
//       그 뒤로는 중력을 그대로 받아 떨어진다
// 이동: 루트모션 대신 코드로 옮긴다 (Distance × MoveCurve) → 거리가 데이터 숫자대로 나온다
// 끊기: 회피(2)가 공격(1)보다 우선이라 공격 도중에도 바로 나간다 (끊긴 쪽 정리는 각자 OnInterrupted)
//       스킬 중에는 사용권 심판이 거절한다 (11/13 회의: 스킬은 회피 취소 불가)
// 횟수: 연속 2회 후 대기 (PlayerBDodgeChain)
// 극한 회피 판정 (A의 타이밍 대시와 같은 판정. 그 뒤 흐름은 PlayerBPerfectDodge, 수치는 PlayerBDodgeData.Perfect)
//   1. 무적 구간에 들어온 공격을 TryEvade로 막으면 성공. 회피 한 번에 한 번, AllowPerfect가 꺼져 있으면(유효 시간 중) 막기만 한다
//   2. 뒤로 회피(이동 입력 없음)에서 성공하면 회피를 "뒤로 한 바퀴 도는" 모션(Flip)으로 바꿔 처음부터 다시 센다
//      회피를 시작할 때 보던 방향을 보며 뒤로 FlipDistance만큼 물러나 착지한다. 앞·공중 회피는 원래 모션 그대로 (슬로우만)
//      도는 동안은 무적, FlipRecoveryStart(착지)부터 끊을 수 있다. 이 회피에서는 다음 회피 입력을 받지 않는다
//   3. 알림: 막은 순간 PerfectDodgeEvaded (빛·슬로우·유효 시간은 PlayerBPerfectDodge가 받아서 한다)
[DefaultExecutionOrder(PlayerBExecutionOrder.Dodge)]
public class PlayerBDodge : PlayerBAction
{
    private const float ReturnBlendTime = 0.15f; // 회피가 끝나고 이동 모션으로 돌아갈 때 섞는 시간(초)
    private const float InputThreshold = 0.1f;   // 이보다 작은 이동 입력은 "입력 없음"(뒤로 회피)

    [Header("Dodge")]
    [SerializeField] private PlayerBDodgeData _dodge;
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBAnimator _animator;

    private PlayerBDodgeChain _chain;  // 연속 횟수·대기 (Awake에서 데이터로 만든다)
    private bool _dodgeRequested;      // 이번 프레임에 우클릭이 눌렸나
    private bool _bufferedDodge;       // 후반 구간 전에 누른 다음 회피 (후반 구간이 되면 나간다)
    private bool _recovering;          // 후반 구간에 들어섰나
    private Vector3 _direction;        // 이번 회피의 이동 방향 (높이 0, 길이 1)
    private float _duration;           // 이번 회피의 길이(초). 앞·뒤가 다르다
    private float _movedDistance;      // 이번 회피로 지금까지 움직인 거리
    private bool _isAir;               // 이번 회피가 공중 회피인가
    private bool _airDodgeUsed;        // 이번에 떠 있는 동안 공중 회피를 썼나 (땅에 닿으면 false)
    private bool _evadedHit;           // 이번 회피의 무적 구간에서 공격을 막았나 (극한 회피 성공 표시)
    private bool _inFlip;              // 극한 회피로 바뀐 "뒤로 도는" 모션 중인가
    private float _boostSpeed;         // 극한 회피 추가 밀기 속도(m/s, 0이면 없음)
    private bool _isBack;              // 이번 회피가 뒤로 회피인가 (극한 회피 Flip은 뒤로 회피에서만)
    private Vector3 _backFacing;       // 뒤로 회피를 시작할 때 보던 방향 (Flip은 이쪽을 보며 물러난다)

    protected override PlayerBActionType OwnedAction => PlayerBActionType.Dodge;

    private float Progress => Mathf.Clamp01(Elapsed / _duration); // 0~1

    private PlayerBDodgeData.PerfectDodge Perfect => _dodge.Perfect;

    // 극한 회피 수치 (PlayerBPerfectDodge가 읽는다)
    public PlayerBDodgeData.PerfectDodge PerfectData => _dodge.Perfect;

    // 극한 회피에 성공한 순간 (공격을 처음 막은 순간)
    public event Action PerfectDodgeEvaded;

    // 극한 회피로 막은 공격을 한 쪽 (DamageInfo.Source. 강화 공격이 이 적을 노린다)
    public GameObject PerfectEvadedSource { get; private set; }

    // 극한 회피에 성공한 회피가 진행 중인가 (막은 순간부터 이 회피가 끝날 때까지)
    public bool IsDodging => IsRunning;
    public bool IsPerfectActive => IsRunning && _evadedHit;

    // 꺼 두면 무적으로 막기만 하고 극한 회피는 되지 않는다 (유효 시간 중 재발동 막기, PlayerBPerfectDodge가 정한다)
    public bool AllowPerfect { get; set; } = true;

    // 공격을 맞지 않는 구간인가 (PlayerBHurtbox가 TryEvade로 물어본다). 뒤로 도는 동안은 계속 무적
    public bool IsInvincible => IsRunning && (_inFlip || (Progress >= _dodge.InvincibleStart && Progress <= _dodge.InvincibleEnd));

    // 남은 대기 시간(초). 0이면 대기 중 아님 (HUD용)
    public float CooldownRemaining => _chain != null ? _chain.CooldownRemaining : 0f;

    // 지금 연속으로 더 쓸 수 있는 횟수 (HUD용. 대기 중이면 0)
    public int RemainingChain => _chain != null ? _chain.Remaining : 0;

    // ---------------- Unity 함수 ---------------------------------------------------

    protected override void Awake()
    {
        base.Awake();

        if (!enabled) return;

        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_animator == null) _animator = GetComponent<PlayerBAnimator>();

        if (_motor == null || _animator == null || _dodge == null || !_dodge.IsValid())
        {
            Debug.LogError("PlayerBDodge에 Motor, Animator, 회피 데이터(상태 이름, 이동 커브)를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _chain = new PlayerBDodgeChain(_dodge);
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (InputHandler != null)
        {
            InputHandler.DodgePressed += HandleDodgePressed;
        }
    }

    protected override void OnDisable()
    {
        if (InputHandler != null)
        {
            InputHandler.DodgePressed -= HandleDodgePressed;
        }

        base.OnDisable();

        _dodgeRequested = false;
        _bufferedDodge = false;
        _recovering = false;
        _evadedHit = false;
        _inFlip = false;

        if (_chain != null) _chain.End();
        if (_motor != null) _motor.SetRootRotation(false);
    }

    private void Update()
    {
        _chain.Tick(PlayerTime.DeltaTime);

        if (_motor.IsGrounded) _airDodgeUsed = false; // 땅에 닿으면 공중 회피 다시 충전

        bool request = _dodgeRequested;
        _dodgeRequested = false;

        // 극한 회피에 성공한 회피가 끝날 때까지는 다음 회피를 받지 않는다 (A와 같다)
        if (request && !IsPerfectActive)
        {
            // 회피 앞부분에서 누르면 기억했다가 후반 구간에 낸다 (1개만)
            if (IsRunning && !_recovering) _bufferedDodge = true;
            else TryStartDodge();
        }

        if (IsRunning) UpdateDodging();
    }

    // ---------------- 회피 진행 ---------------------------------------------------

    private void TryStartDodge()
    {
        bool air = !_motor.IsGroundedStable;

        if (air && _airDodgeUsed) return; // 공중 회피는 한 번 뜰 때 1번만
        if (!_chain.CanStart()) return;   // 대기 중이거나 연속 횟수를 다 썼다
        if (!TryAcquire()) return;        // 피격 중 등

        _chain.Begin(); // 새 연속이면 처음부터, 회피 중에 이어서 피하면 이어서 센다
        _bufferedDodge = false;
        _recovering = false;
        _movedDistance = 0f;
        _evadedHit = false;
        _inFlip = false;
        _isBack = false;

        Run();                        // 시간 0, 이동·점프 잠금
        _motor.StopRootMotion();      // 위치는 코드로만 움직인다
        _motor.SetRootRotation(false);

        Vector3 input = PlayerMove.ActionInputDirection;
        bool hasInput = input.sqrMagnitude > InputThreshold * InputThreshold;
        _isAir = air;

        if (air) StartAir(hasInput ? input : transform.forward);
        else if (hasInput) StartFront(input);
        else StartBack();
    }

    // 공중: 방향으로 몸을 돌리고, 낙하를 멈춘 뒤 수평으로 미끄러진다
    private void StartAir(Vector3 direction)
    {
        _airDodgeUsed = true;
        TurnTo(direction);
        _direction = transform.forward;
        _duration = _dodge.AirDuration;
        _motor.StopVerticalVelocity();
        PlayMotion(_dodge.AirStateName, _dodge.AirClip);
    }

    // 입력 방향으로 몸을 돌리고 앞으로 구른다
    private void StartFront(Vector3 input)
    {
        TurnTo(input);
        _direction = transform.forward;
        _duration = _dodge.Duration;
        PlayMotion(_dodge.FrontStateName, _dodge.FrontClip);
    }

    // 몸 뒤쪽으로 간다
    // 뒤돌기: 몸을 뒤로 돌려 미끄러지고, 모션 속 회전(루트 회전)이 몸을 다시 원래 앞으로 돌려 놓는다
    private void StartBack()
    {
        _isBack = true;
        _backFacing = transform.forward;
        _direction = -transform.forward;
        _duration = _dodge.BackDuration;

        if (_dodge.BackTurnAround)
        {
            TurnTo(_direction);
            _motor.SetRootRotation(true);
        }

        PlayMotion(_dodge.BackStateName, _dodge.BackClip);
    }

    // 모션 길이를 이번 회피 길이에 맞춰 재생한다 (클립이 비어 있으면 원래 속도)
    private void PlayMotion(string stateName, AnimationClip clip)
    {
        float speed = clip != null ? clip.length / _duration : 1f;
        _animator.PlayAction(stateName, _dodge.BlendTime, 0f, speed);
    }

    private void UpdateDodging()
    {
        Tick();
        float progress = Progress;

        // 1. 이동: 커브가 말하는 위치까지 이번 프레임만큼 옮긴다 (뒤로 도는 모션은 자기 거리·커브)
        float distance = _isAir ? _dodge.AirDistance : _dodge.Distance;
        AnimationCurve curve = _dodge.MoveCurve;

        if (_inFlip)
        {
            distance = Perfect.FlipDistance;
            curve = Perfect.FlipMoveCurve;
        }

        float targetDistance = distance * curve.Evaluate(progress);
        _motor.MoveHorizontal(_direction * (targetDistance - _movedDistance));
        _movedDistance = targetDistance;

        // 극한 회피 추가 밀기: 처음 속도에서 지수로 줄어든다
        if (_boostSpeed > 0.01f)
        {
            float deltaTime = PlayerTime.DeltaTime;
            _motor.MoveHorizontal(_direction * (_boostSpeed * deltaTime));
            _boostSpeed *= Mathf.Exp(-deltaTime / Perfect.RollBoostTime);
        }

        // 2. 후반 구간에 들어서면 한 번만: 끊기 허용, 이동·점프 잠금 해제. 기억해 둔 회피가 있으면 바로 낸다
        float recoveryStart = _inFlip ? Perfect.FlipRecoveryStart : _dodge.RecoveryStart;

        if (!_recovering && progress >= recoveryStart)
        {
            _recovering = true;
            EnterRecovery();

            if (_bufferedDodge && !IsPerfectActive)
            {
                _bufferedDodge = false;
                TryStartDodge();
                return;
            }
        }

        // 3. 후반 구간에서 이동하면 바로 끝낸다. 땅 회피는 땅을 떠나도 끝낸다 (공중 회피는 원래 공중이라 보지 않는다)
        bool leftGround = !_isAir && !_motor.IsGroundedStable;

        if (_recovering && (PlayerMove.HasMoveInput || leftGround))
        {
            EndDodge();
            return;
        }

        // 4. 끝 지점
        if (progress >= 1f) EndDodge();
    }

    // 스스로 끝낼 때 (끝 지점, 후반 구간 이동)
    private void EndDodge()
    {
        _evadedHit = false;
        _inFlip = false;
        _boostSpeed = 0f;

        _chain.End();
        _motor.SetRootRotation(false);
        _bufferedDodge = false;
        _recovering = false;

        Finish(); // 사용권 반납, 잠금 해제
        _animator.PlayLocomotion(ReturnBlendTime);
    }

    // 다른 행동(공격, 피격 등)이 사용권을 가져갔을 때. 애니메이션은 새 행동이 바꾼다
    protected override void OnInterrupted()
    {
        _chain.End();
        _motor.SetRootRotation(false);
        _bufferedDodge = false;
        _recovering = false;
        _evadedHit = false;
        _inFlip = false;
        _boostSpeed = 0f;
    }

    // ---------------- 극한 회피 -----------------------------------------------------

    // 적의 공격이 들어왔을 때 PlayerBHurtbox가 부른다. 무적 구간이면 true(공격을 막았다)
    // 처음 막았을 때만 극한 회피 성공: 남은 회피를 빠르게 하고 알린다 (빛·슬로우·유효 시간은 PlayerBPerfectDodge)
    public bool TryEvade(DamageInfo info)
    {
        if (!IsInvincible) return false;

        if (!_evadedHit && AllowPerfect && Perfect.Enabled)
        {
            _evadedHit = true;
            PerfectEvadedSource = info.Source;
            _bufferedDodge = false; // 성공하면 기억해 둔 다음 회피는 버린다

            if (Perfect.HasFlip && _isBack) StartFlip();
            else _boostSpeed = Perfect.RollBoost; // A처럼 회피 방향으로 한 번 더 밀어 준다

            PerfectDodgeEvaded?.Invoke();
        }

        return true;
    }

    // 회피를 "뒤로 한 바퀴 도는" 모션으로 바꾼다. 사용권은 그대로 두고 시간·이동을 처음부터 다시 센다
    private void StartFlip()
    {
        PlayerBDodgeData.PerfectDodge perfect = Perfect;

        _inFlip = true;
        _recovering = false;
        _movedDistance = 0f;

        Run(); // 시간 0, 이동·점프 다시 잠금 (후반 구간이 풀었을 수 있다)
        _motor.StopRootMotion();
        _motor.SetRootRotation(false);

        // 뒤돌기 회피는 몸이 돌아가 있으니, 회피를 시작할 때 보던 방향을 다시 보고 그 뒤쪽으로 물러난다
        TurnTo(_backFacing);
        Vector3 back = -_backFacing;
        back.y = 0f;
        _direction = back.sqrMagnitude > 0.0001f ? back.normalized : -transform.forward;
        _duration = perfect.FlipDuration;

        AnimationClip clip = perfect.FlipClip;
        float start = clip != null ? perfect.FlipClipStart * clip.length : 0f;
        float speed = clip != null ? clip.length * Mathf.Max(0.01f, perfect.FlipClipEnd - perfect.FlipClipStart) / _duration : 1f;
        _animator.PlayAction(perfect.FlipStateName, perfect.FlipBlendTime, start, speed);
    }

    // ---------------- 이벤트 ---------------------------------------------------------

    private void HandleDodgePressed()
    {
        _dodgeRequested = true;
    }
}
