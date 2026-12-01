using UnityEngine;

// B의 발소리·점프·착지 소리 (A의 PlayerAMovementSoundHook과 같은 방식: 이벤트가 없어 매 프레임 이동 상태를 보고 판단)
//   발소리: 땅에서 행동(공격·회피 등) 없이 움직일 때 StepDistance(m)마다 한 번 (달리기 한 걸음 = 이동 속도 5 × 0.367초)
//   점프: 땅에서 뛰어오른 순간(Motor.GroundJumped) + 2단 점프(Motor.AirJumped)
//   착지: 공중에 MinAirTimeForLand초 이상 떠 있다가 땅에 닿은 순간
// 소리 이름은 AudioManager 사용자 정의 탭의 이름
public class PlayerBMovementSound : MonoBehaviour
{
    [SerializeField] private PlayerBMotor _motor;
    [SerializeField] private PlayerBMove _move;
    [SerializeField] private PlayerBActionOwner _actionOwner;

    [Header("Sounds")]
    [SerializeField] private string _footstepSound = "B 발소리";
    [SerializeField] private string _jumpSound = "B 점프";
    [SerializeField] private string _landSound = "B 착지";

    [Header("Settings")]
    [Tooltip("이 거리(m)를 움직일 때마다 발소리를 한 번 낸다")]
    [SerializeField, Min(0.1f)] private float _stepDistance = 1.83f;
    [Tooltip("공중에 이 시간(초) 이상 떠 있다가 착지했을 때만 착지 소리를 낸다")]
    [SerializeField, Min(0f)] private float _minAirTimeForLand = 0.15f;

    private float _stepProgress;
    private float _airTime;
    private bool _wasGrounded = true;

    private void Awake()
    {
        if (_motor == null) _motor = GetComponent<PlayerBMotor>();
        if (_move == null) _move = GetComponent<PlayerBMove>();
        if (_actionOwner == null) _actionOwner = GetComponent<PlayerBActionOwner>();

        if (_motor == null || _move == null)
        {
            Debug.LogError("PlayerBMovementSound에 PlayerBMotor, PlayerBMove를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        _stepProgress = _stepDistance * 0.5f; // 출발하고 반 걸음 만에 첫 발소리
        _airTime = 0f;
        if (_motor != null)
        {
            _wasGrounded = _motor.IsGroundedStable;
            _motor.AirJumped += HandleJumped;
            _motor.GroundJumped += HandleJumped;
        }
    }

    private void OnDisable()
    {
        if (_motor == null) return;

        _motor.AirJumped -= HandleJumped;
        _motor.GroundJumped -= HandleJumped;
    }

    private void Update()
    {
        bool grounded = _motor.IsGroundedStable;

        if (grounded)
        {
            if (!_wasGrounded && _airTime >= _minAirTimeForLand) AudioManager.Play(_landSound, transform.position);
            _airTime = 0f;
        }
        else
        {
            _airTime += PlayerTime.DeltaTime;
        }

        _wasGrounded = grounded;

        // 행동 중(공격·회피 등)의 이동은 걸음으로 치지 않는다
        bool acting = _actionOwner != null && _actionOwner.CurrentAction != PlayerBActionType.None;

        if (!grounded || acting)
        {
            _stepProgress = _stepDistance * 0.5f;
            return;
        }

        Vector3 velocity = _move.HorizontalVelocity;
        velocity.y = 0f;
        _stepProgress += velocity.magnitude * PlayerTime.DeltaTime;

        if (_stepProgress < _stepDistance) return;

        _stepProgress -= _stepDistance;
        AudioManager.Play(_footstepSound, transform.position);
    }

    private void HandleJumped()
    {
        AudioManager.Play(_jumpSound, transform.position);
    }
}
