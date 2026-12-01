using UnityEngine;

// 전투 -> 일반으로 바뀔 때 상체 레이어에서 퇴장 모션을 한 번 재생한다.
// 하체는 PlayerAAnimController가 일반 이동 모션으로 바꾸므로 이동을 막지 않는다.
// 공격, 대시를 시작하거나 공중에 뜨거나 다시 전투에 들어가면 바로 끈다.
[RequireComponent(typeof(Animator))]
public class PlayerACombatExitLayer : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerAAnimController _animController;
    [SerializeField] private PlayerAState _playerState;
    [SerializeField] private PlayerAMotor _motor;

    // 레이어(PlayerAAnimNames.Layer.UpperBody)는 Avatar Mask로 상체만 지정하고,
    // 그 안에 상태(PlayerAAnimNames.State.CombatExit)를 둔다
    [Header("Blend")]
    // 레이어가 켜지고 꺼지는 시간
    [SerializeField, Min(0f)] private float _blendTime = 0.15f;
    // 모션의 몇 % 지점에서 레이어를 끌지. 길이(초)는 애니메이션이 알려 준다
    [SerializeField, Range(0.05f, 1f)] private float _endNormalizedTime = 1f;

    private Animator _animator;
    private AnimationLengthMeasurer _measurer;
    private int _layer = -1;

    private bool _playing;
    private float _elapsed;
    private float _length;
    private float _weightTarget;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _measurer = new AnimationLengthMeasurer(_animator, this);

        if (_animController == null || _playerState == null || _motor == null)
        {
            Debug.LogError("PlayerACombatExitLayer에 PlayerAAnimController, PlayerAState, PlayerAMotor를 연결해주세요.", this);
            enabled = false;
            return;
        }

        _layer = _animator.GetLayerIndex(PlayerAAnimNames.Layer.UpperBody.Name);

        if (_layer < 0)
        {
            Debug.LogWarning($"Animator에 '{PlayerAAnimNames.Layer.UpperBody}' 레이어가 없습니다. 전투 종료 상체 모션이 재생되지 않습니다.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_playerState != null)
            _playerState.CombatStateChanged += OnCombatStateChanged;
    }

    private void OnDisable()
    {
        if (_playerState != null)
            _playerState.CombatStateChanged -= OnCombatStateChanged;

        Stop();

        if (_animator != null && _layer >= 0)
            _animator.SetLayerWeight(_layer, 0f);
    }

    private void OnCombatStateChanged(PlayerAState.CombatState next)
    {
        // 다시 전투에 들어가면 끈다
        if (next == PlayerAState.CombatState.Combat)
        {
            Stop();
            return;
        }

        // 땅 위에서 이동 모션 중일 때만 재생한다 (공격, 대시, 점프 중이면 건너뛴다)
        if (_animController.IsInLocomotion && _motor.IsGroundedStable)
            Play();
    }

    private void Play()
    {
        int stateHash = PlayerAAnimNames.State.CombatExit.Hash;

        _animator.Play(stateHash, _layer, 0f);
        _length = _measurer.Measure(stateHash, _layer);

        // 길이를 못 구하면 모션 없이 넘어간다 (측정 실패 경고가 이미 남았다)
        if (_length <= 0f)
            return;

        _elapsed = 0f;
        _playing = true;
        _weightTarget = 1f;
    }

    private void Stop()
    {
        _playing = false;
        _weightTarget = 0f;
    }

    private void Update()
    {
        if (_playing)
        {
            _elapsed += Time.deltaTime;

            bool finished = _elapsed >= _length * _endNormalizedTime;
            bool interrupted = _playerState.IsActing || !_motor.IsGroundedStable;

            if (finished || interrupted)
                Stop();
        }

        float weight = _animator.GetLayerWeight(_layer);

        if (Mathf.Approximately(weight, _weightTarget))
            return;

        weight = _blendTime > 0f
            ? Mathf.MoveTowards(weight, _weightTarget, Time.deltaTime / _blendTime)
            : _weightTarget;

        _animator.SetLayerWeight(_layer, weight);
    }
}
