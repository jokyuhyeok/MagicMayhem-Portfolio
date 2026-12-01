using UnityEngine;

// A의 발소리와 착지 소리를 낸다. 이벤트가 없는 소리라 매 프레임 이동 상태를 보고 판단한다.
// AudioEventHooks가 PlayerAMotor에 자동으로 붙인다
[RequireComponent(typeof(PlayerAMotor))]
public class PlayerAMovementSoundHook : MonoBehaviour
{
    [SerializeField, Min(0.1f)]
    [Tooltip("이 거리(m)를 걸을 때마다 발소리를 한 번 낸다")]
    private float _stepDistance = 1.6f;

    [SerializeField, Min(0f)]
    [Tooltip("공중에 이 시간(초) 이상 떠 있다가 착지했을 때만 착지 소리를 낸다")]
    private float _minAirTimeForLand = 0.15f;

    private PlayerAMotor _motor;
    private PlayerAMove _move;
    private PlayerAState _state;
    private float _stepProgress;
    private float _airTime;
    private bool _wasGrounded = true;

    private void Awake()
    {
        _motor = GetComponent<PlayerAMotor>();
        _move = GetComponent<PlayerAMove>();
        _state = transform.root.GetComponentInChildren<PlayerAState>(true);
    }

    private void OnEnable()
    {
        _stepProgress = 0f;
        _airTime = 0f;
        _wasGrounded = _motor.IsGroundedStable;
    }

    private void Update()
    {
        bool grounded = _motor.IsGroundedStable;

        if (grounded)
        {
            if (!_wasGrounded && _airTime >= _minAirTimeForLand)
                AudioManager.Play(SoundKey.PlayerALand, transform.position);

            _airTime = 0f;
        }
        else
        {
            _airTime += Time.deltaTime;
        }

        _wasGrounded = grounded;

        // 공격·회피 중의 루트모션 이동은 걸음으로 치지 않는다
        bool walking = grounded
            && !(_state != null && _state.IsActing)
            && !(_move != null && _move.IsRootMotionActive);

        if (!walking)
        {
            _stepProgress = 0f;
            return;
        }

        _stepProgress += _motor.HorizontalSpeed * Time.deltaTime;

        if (_stepProgress < _stepDistance)
            return;

        _stepProgress -= _stepDistance;
        AudioManager.Play(SoundKey.PlayerAFootstep, transform.position);
    }
}
