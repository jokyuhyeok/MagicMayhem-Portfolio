using System;
using UnityEngine;

public class PlayerAJump : MonoBehaviour
{
    public enum JumpType
    {
        None,
        Ground, // 땅에서 하는 일반 점프
        Air     // 공중에서 하는 추가 점프 (더블점프)
    }

    [SerializeField] private PlayerInputHandler _inputHandler;
    [SerializeField] private PlayerAState _playerState;

    [Header("Game Feel")]
    [Tooltip("땅에서 점프할 때마다 낼 연출 (발밑 먼지 등 VFX는 프로필의 Visual > Vfx에 넣는다). 비워 두면 연출 없음")]
    [SerializeField] private GameFeelProfile _jumpFeel;
    [Tooltip("공중 점프(더블점프)를 할 때마다 낼 연출. 비워 두면 연출 없음")]
    [SerializeField] private GameFeelProfile _airJumpFeel;

    private float _jumpBufferTimer;  // 점프 입력을 기억해 두는 남은 시간(초)
    private int _airJumpsUsed;

    // 점프 속도, 공중 점프 횟수/속도는 PlayerAStat(ScriptableObject)에서 읽는다.
    // 공중 점프도 이동은 일반 점프처럼 코드가 하므로 공중에서 WASD로 자유롭게 움직인다
    public float JumpSpeed => PlayerAStat.Locomotion.JumpSpeed;
    public float AirJumpSpeed => PlayerAStat.Locomotion.AirJumpSpeed;

    // 점프 버튼을 누르고 있는지 (일찍 떼면 낮게 뛴다)
    public bool IsJumpHeld => _inputHandler != null && _inputHandler.IsJumpHeld;

    // 공중 점프가 실행된 프레임에 호출된다 (애니메이션은 PlayerAAnimController가 재생한다)
    public event Action AirJumped;

    // 땅(코요테 포함)에서 일반 점프가 실행된 프레임에 호출된다
    public event Action GroundJumped;

    private void Awake()
    {
        if (_inputHandler == null || _playerState == null)
        {
            Debug.LogError("PlayerAJump에 PlayerInputHandler, PlayerAState를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_inputHandler != null)
            _inputHandler.JumpPressed += RequestJump;
    }

    private void OnDisable()
    {
        if (_inputHandler != null)
            _inputHandler.JumpPressed -= RequestJump;

        _jumpBufferTimer = 0f;
        _airJumpsUsed = 0;
    }

    // 입력을 버퍼 시간만큼 기억한다. 버퍼가 0이어도 한 번은 확인한다
    private void RequestJump()
    {
        _jumpBufferTimer = Mathf.Max(PlayerAStat.Locomotion.JumpBufferTime, 0.001f);
    }

    // 땅에 닿아 있는 동안 매 프레임 호출해서 공중 점프 횟수를 되돌린다
    public void ResetAirJumps()
    {
        _airJumpsUsed = 0;
    }

    // 기억해 둔 점프 입력을 확인한다. 못 뛰는 상황(행동 중, 공중 점프 소진)이면 버퍼 시간 동안 남겨 두었다가 조건이 되면 뛴다.
    // canGroundJump: 땅에 있거나 막 벗어난 직후(코요테)라 땅 점프를 할 수 있는지.
    // 땅 점프가 가능하면 일반 점프, 아니면 남은 횟수가 있을 때만 공중 점프.
    // 공중 점프 횟수는 땅에 있는 동안 PlayerAMotor가 ResetAirJumps로 되돌린다
    public JumpType ConsumeJumpRequest(bool canGroundJump)
    {
        if (_jumpBufferTimer <= 0f)
            return JumpType.None;

        _jumpBufferTimer -= PlayerTime.DeltaTime;

        if (_playerState.IsActing)
            return JumpType.None;

        if (canGroundJump)
        {
            _jumpBufferTimer = 0f;
            GameFeel.Play(_playerState, _jumpFeel);
            GroundJumped?.Invoke();
            return JumpType.Ground;
        }

        if (_airJumpsUsed >= PlayerAStat.Locomotion.MaxAirJumps)
            return JumpType.None;

        _jumpBufferTimer = 0f;
        _airJumpsUsed++;
        AirJumped?.Invoke();
        GameFeel.Play(_playerState, _airJumpFeel);
        return JumpType.Air;
    }
}
