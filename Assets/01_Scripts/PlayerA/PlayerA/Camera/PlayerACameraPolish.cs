using Unity.Cinemachine;
using UnityEngine;

// PlayerA 팔로우 카메라(CinemachineCamera)에 붙이는 확장. 플레이어 상태에 따라 카메라가 살짝 반응하게 한다.
// - 전투: 전투에 들어가면 카메라가 조금 가까워지고 시야가 넓어지며 어깨 쪽으로 붙는다. 전투가 끝나면 부드럽게 돌아온다.
// - 이동/대시: 빨리 움직일수록 시야가 넓어진다. 대시를 시작하는 순간에는 시야가 짧게 튀어 나갔다 돌아온다.
// - 락온: 락온 중에는 타겟이 멀수록 카메라가 뒤로 빠지고 어깨 쪽으로 붙어 플레이어와 타겟이 함께 보인다.
// 거리는 FollowPositionOnly(ExternalDistance)에, 어깨 위치는 ThirdPersonFollow에, 시야는 마지막 단계에서 더한다.
// 스킬 중에는 이동 속도 반응을 끈다 (스킬은 자체 카메라 연출이 있다).
[AddComponentMenu("Cinemachine/Extensions/PlayerA Camera Polish")]
public class PlayerACameraPolish : CinemachineExtension
{
    [Header("전투")]
    [SerializeField, Tooltip("전투 상태로 바뀔 때 카메라가 따라가는 시간(초)")] private float _combatBlendTime = 0.35f;
    [SerializeField, Tooltip("전투 중 시야각 증가량(도)")] private float _combatFov = 2.5f;
    [SerializeField, Tooltip("전투 중 거리 변화량(m). 음수면 가까워진다")] private float _combatDistance = -0.4f;
    [SerializeField, Tooltip("전투 중 어깨 쪽으로 더 붙는 양(m)")] private float _combatShoulder = 0.15f;

    [Header("락온")]
    [SerializeField, Tooltip("락온 상태로 바뀔 때 카메라가 따라가는 시간(초)")] private float _lockBlendTime = 0.3f;
    [SerializeField, Tooltip("락온 중 시야각 증가량(도)")] private float _lockFov = 1.5f;
    [SerializeField, Tooltip("타겟과 멀어질 때 1m마다 카메라가 뒤로 빠지는 양(m)")] private float _lockDistancePerMeter = 0.08f;
    [SerializeField, Tooltip("락온으로 뒤로 빠지는 최대 거리(m)")] private float _lockDistanceMax = 1f;
    [SerializeField, Tooltip("락온 중 어깨 쪽으로 더 붙는 양(m)")] private float _lockShoulder = 0.2f;

    [Header("이동 / 대시")]
    [SerializeField, Tooltip("이 속도(m/s)부터 시야가 넓어지기 시작한다")] private float _speedStart = 4.5f;
    [SerializeField, Tooltip("이 속도(m/s)에서 시야 증가가 최대가 된다")] private float _speedFull = 11f;
    [SerializeField, Tooltip("최대 속도일 때 시야각 증가량(도)")] private float _speedFov = 4f;
    [SerializeField, Tooltip("속도 변화에 시야가 따라가는 시간(초). 작을수록 빠르게 반응한다")] private float _speedBlendTime = 0.12f;
    [SerializeField, Tooltip("대시를 시작하는 순간 시야가 튀어 나가는 양(도)")] private float _dodgeKickFov = 3.5f;
    [SerializeField, Tooltip("대시 시작 시야 펀치가 가라앉는 시간(초)")] private float _dodgeKickTime = 0.22f;

    private PlayerAState _state;
    private PlayerAMotor _motor;
    private PlayerATarget _target;
    private PlayerADodge _dodge;
    private FollowPositionOnly _follow;
    private CinemachineThirdPersonFollow _thirdPerson;

    private Vector3 _baseShoulder;
    private float _combatBlend;
    private float _combatVelocity;
    private float _lockBlend;
    private float _lockVelocity;
    private float _speedBlend;
    private float _speedVelocity;
    private float _kick;
    private float _kickVelocity;
    private float _lockDistance;
    private float _lockDistanceVelocity;
    private float _fovOffset;

    protected override void Awake()
    {
        base.Awake();

        Transform root = transform.root;
        _state = root.GetComponentInChildren<PlayerAState>(true);
        _motor = root.GetComponentInChildren<PlayerAMotor>(true);
        _target = root.GetComponentInChildren<PlayerATarget>(true);
        _dodge = root.GetComponentInChildren<PlayerADodge>(true);
        _follow = root.GetComponentInChildren<FollowPositionOnly>(true);
        _thirdPerson = GetComponent<CinemachineThirdPersonFollow>();

        if (_thirdPerson != null)
            _baseShoulder = _thirdPerson.ShoulderOffset;
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        if (_dodge != null)
            _dodge.DodgeStarted += HandleDodgeStarted;
    }

    private void OnDisable()
    {
        if (_dodge != null)
            _dodge.DodgeStarted -= HandleDodgeStarted;

        // 우리가 얹은 변화를 모두 되돌린다
        if (_follow != null)
            _follow.ExternalDistance = 0f;

        if (_thirdPerson != null)
            _thirdPerson.ShoulderOffset = _baseShoulder;

        _fovOffset = 0f;
    }

    private void HandleDodgeStarted()
    {
        _kick = _dodgeKickFov;
        _kickVelocity = 0f;
    }

    private void Update()
    {
        float deltaTime = PlayerTime.DeltaTime;

        // 시간이 멈춘 프레임(히트스톱 등)에는 카메라도 가만히 둔다
        if (deltaTime <= 0f)
            return;

        bool inCombat = _state != null && _state.InCombat && !_state.IsDead;
        bool inSkill = _state != null && _state.CurrentAction == PlayerAState.ActionState.Skill;
        bool locked = _target != null && _target.IsManualLock && _target.HasTarget;

        _combatBlend = Mathf.SmoothDamp(_combatBlend, inCombat ? 1f : 0f, ref _combatVelocity, _combatBlendTime, Mathf.Infinity, deltaTime);
        _lockBlend = Mathf.SmoothDamp(_lockBlend, locked ? 1f : 0f, ref _lockVelocity, _lockBlendTime, Mathf.Infinity, deltaTime);

        float speed = _motor != null && !inSkill ? _motor.HorizontalSpeed : 0f;
        float speedTarget = Mathf.InverseLerp(_speedStart, Mathf.Max(_speedStart + 0.1f, _speedFull), speed);
        _speedBlend = Mathf.SmoothDamp(_speedBlend, speedTarget, ref _speedVelocity, _speedBlendTime, Mathf.Infinity, deltaTime);

        _kick = Mathf.SmoothDamp(_kick, 0f, ref _kickVelocity, _dodgeKickTime, Mathf.Infinity, deltaTime);

        // 락온 중에는 타겟이 멀수록 카메라가 뒤로 빠진다
        float lockDistanceTarget = 0f;

        if (locked && _motor != null)
        {
            Vector3 toTarget = _target.CurrentAimPosition - _motor.transform.position;
            toTarget.y = 0f;
            lockDistanceTarget = Mathf.Min(toTarget.magnitude * _lockDistancePerMeter, _lockDistanceMax);
        }

        _lockDistance = Mathf.SmoothDamp(_lockDistance, lockDistanceTarget, ref _lockDistanceVelocity, _lockBlendTime, Mathf.Infinity, deltaTime);

        _fovOffset = _combatBlend * _combatFov + _lockBlend * _lockFov + _speedBlend * _speedFov + _kick;

        if (_follow != null)
            _follow.ExternalDistance = _combatBlend * _combatDistance + _lockDistance;

        if (_thirdPerson != null)
        {
            Vector3 shoulder = _baseShoulder;
            shoulder.x += _combatBlend * _combatShoulder + _lockBlend * _lockShoulder;
            _thirdPerson.ShoulderOffset = shoulder;
        }
    }

    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || Mathf.Approximately(_fovOffset, 0f))
            return;

        LensSettings lens = state.Lens;
        lens.FieldOfView = Mathf.Clamp(lens.FieldOfView + _fovOffset, 1f, 170f);
        state.Lens = lens;
    }
}
