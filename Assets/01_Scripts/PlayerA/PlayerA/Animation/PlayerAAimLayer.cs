using UnityEngine;

// 전투 중 제자리에 서 있을 때만 상체 조준 포즈를 겹친다.
// 몸 기준으로 카메라가 바라보는 방향을 AimX/AimY로 바꿔 넣고, 조건에 따라 레이어 가중치를 올리고 내린다.
// 움직이는 중(이동 입력이 있을 때)에는 몸이 이동 방향을 보므로 레이어를 끄고 이동 모션을 그대로 쓴다.
// 공격, 대시, 점프, 낙하 중이거나 일반 상태에서도 끈다.
[RequireComponent(typeof(Animator))]
public class PlayerAAimLayer : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerAAnimController _animController;
    [SerializeField] private PlayerAState _playerState;
    [SerializeField] private PlayerALook _look;
    [SerializeField] private PlayerAMove _playerMove;

    // 레이어(PlayerAAnimNames.Layer.Aim)는 Avatar Mask로 상체만 지정한다
    [Header("Blend")]
    // 레이어가 켜지고 꺼지는 시간
    [SerializeField, Min(0f)] private float _blendTime = 0.2f;
    // 조준 값이 따라가는 부드러움
    [SerializeField, Min(0f)] private float _dampTime = 0.08f;

    [Header("Range")]
    // 몸 기준 좌우 몇 도에서 블렌드 트리의 끝(-1, +1)에 닿는지
    [SerializeField, Min(1f)] private float _yawRange = 60f;
    // 기본(정면) 각도에서 위/아래로 몇 도에서 끝에 닿는지
    [SerializeField, Min(1f)] private float _upRange = 30f;
    [SerializeField, Min(1f)] private float _downRange = 30f;

    [Header("Neutral")]
    // true면 시작할 때의 카메라 각도를 "정면"으로 쓰고, false면 아래 값(도, 아래로 +)을 쓴다
    [SerializeField] private bool _useStartPitchAsNeutral = true;
    [SerializeField] private float _pitchNeutral = 0f;
    // 블렌드 값(AimX, AimY)에 더하는 보정. 값이 0인데도 포즈가 정면이 아니면 이 값으로 맞춘다
    [SerializeField] private Vector2 _offset = Vector2.zero;

    private Animator _animator;
    private int _layer = -1;
    private bool _neutralCaptured;

    private void Awake()
    {
        _animator = GetComponent<Animator>();

        if (_animController == null || _playerState == null || _look == null || _playerMove == null)
        {
            Debug.LogError("PlayerAAimLayer에 PlayerAAnimController, PlayerAState, PlayerALook, PlayerAMove를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _layer = _animator.GetLayerIndex(PlayerAAnimNames.Layer.Aim.Name);

        if (_layer < 0)
        {
            Debug.LogWarning($"Animator에 '{PlayerAAnimNames.Layer.Aim}' 레이어가 없습니다. 전투 중 상체 조준 포즈가 적용되지 않습니다.", this);
            enabled = false;
        }
    }

    private void OnDisable()
    {
        if (_animator != null && _layer >= 0)
            _animator.SetLayerWeight(_layer, 0f);
    }

    private void Update()
    {
        bool active = _playerState.InCombat
            && !_playerState.IsActing
            && !_playerMove.HasMoveInput
            && _animController.IsInLocomotion;

        float target = active ? 1f : 0f;
        float weight = _animator.GetLayerWeight(_layer);

        if (Mathf.Approximately(weight, target))
            return;

        weight = _blendTime > 0f
            ? Mathf.MoveTowards(weight, target, Time.deltaTime / _blendTime)
            : target;

        _animator.SetLayerWeight(_layer, weight);
    }

    // AimX: 왼쪽 -1 ~ 오른쪽 +1, AimY: 아래 -1 ~ 위 +1
    private void LateUpdate()
    {
        float relativeYaw = Mathf.DeltaAngle(transform.eulerAngles.y, _look.Yaw);
        float x = Mathf.Clamp(relativeYaw / _yawRange, -1f, 1f);

        // 3인칭 카메라는 평소에도 캐릭터를 내려다보는 각도라, 그 기본 각도를 "정면"(AimY 0)으로 본다
        if (_useStartPitchAsNeutral && !_neutralCaptured)
        {
            _pitchNeutral = _look.Pitch;
            _neutralCaptured = true;
        }

        // Unity의 피치는 아래를 볼 때 +, 위를 볼 때 -
        float pitch = _look.Pitch - _pitchNeutral;
        float y = pitch < 0f
            ? Mathf.Clamp01(-pitch / _upRange)
            : -Mathf.Clamp01(pitch / _downRange);

        x = Mathf.Clamp(x + _offset.x, -1f, 1f);
        y = Mathf.Clamp(y + _offset.y, -1f, 1f);

        _animator.SetFloat(PlayerAAnimNames.Param.AimX.Hash, x, _dampTime, Time.deltaTime);
        _animator.SetFloat(PlayerAAnimNames.Param.AimY.Hash, y, _dampTime, Time.deltaTime);
    }
}
