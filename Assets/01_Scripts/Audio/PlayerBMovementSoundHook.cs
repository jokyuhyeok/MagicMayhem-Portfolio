using UnityEngine;

// B의 발소리를 낸다. A(PlayerAMovementSoundHook)와 같이 이벤트가 없는 소리라 매 프레임 이동 상태를 보고 판단한다.
// AudioEventHooks가 PlayerBMotor에 자동으로 붙인다
[RequireComponent(typeof(PlayerBMotor))]
public class PlayerBMovementSoundHook : MonoBehaviour
{
    [SerializeField, Min(0.1f)]
    [Tooltip("이 거리(m)를 걸을 때마다 발소리를 한 번 낸다")]
    private float _stepDistance = 1.6f;

    private PlayerBMotor _motor;
    private PlayerBMove _move;
    private PlayerBPartyMember _member;
    private float _stepProgress;

    private void Awake()
    {
        _motor = GetComponent<PlayerBMotor>();
        _move = GetComponent<PlayerBMove>();
        _member = transform.root.GetComponentInChildren<PlayerBPartyMember>(true);
    }

    private void OnEnable()
    {
        _stepProgress = 0f;
    }

    private void Update()
    {
        // 공격·회피·스킬처럼 행동 중일 때의 이동은 걸음으로 치지 않는다
        bool walking = _motor.IsGroundedStable
            && _move != null && _move.HasMoveInput
            && !(_member != null && _member.IsBusy);

        if (!walking)
        {
            _stepProgress = 0f;
            return;
        }

        _stepProgress += _move.HorizontalVelocity.magnitude * Time.deltaTime;

        if (_stepProgress < _stepDistance)
            return;

        _stepProgress -= _stepDistance;
        AudioManager.Play(SoundKey.PlayerBFootstep, transform.position);
    }
}
