using UnityEngine;

// 점프 "요청"만 받아 둔다 (실제로 뛰게 하는 건 PlayerBMotor)
//
// 흐름: Space → InputHandler가 JumpPressed → 요청 저장
//       → Motor가 매 프레임 ConsumeJumpRequest로 가져가며 지운다 (한 번 누르면 한 번만 뛴다)
// 땅이면 일반 점프, 공중이면 남은 공중 점프 횟수만큼 공중 점프 (기본 0회)
public class PlayerBJump : MonoBehaviour
{
    public enum JumpType
    {
        None,   // 뛰지 않음
        Ground, // 땅에서 일반 점프
        Air     // 공중에서 추가 점프
    }

    [Header("References")]
    [SerializeField] private PlayerBInputHandler _inputHandler;

    private bool _jumpRequested; // 눌렀는데 Motor가 아직 가져가지 않았다
    private int _airJumpsUsed;   // 이번 공중에서 쓴 공중 점프 횟수

    public float JumpSpeed => PlayerBStat.Locomotion.JumpSpeed;
    public float AirJumpSpeed => PlayerBStat.Locomotion.AirJumpSpeed;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_inputHandler == null) _inputHandler = GetComponent<PlayerBInputHandler>();

        if (_inputHandler == null)
        {
            Debug.LogError("PlayerBJump에 PlayerBInputHandler가 연결되지 않았습니다.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_inputHandler != null)
        {
            _inputHandler.JumpPressed += RequestJump;
        }
    }

    private void OnDisable()
    {
        if (_inputHandler != null)
        {
            _inputHandler.JumpPressed -= RequestJump;
        }

        _jumpRequested = false;
        _airJumpsUsed = 0;
    }

    // --------------------- Motor가 부르는 함수 ------------------------------------------

    // 땅에 있는 동안 매 프레임 부른다: 공중 점프 횟수를 되돌린다
    public void ResetAirJumps()
    {
        _airJumpsUsed = 0;
    }

    // 매 프레임 부른다: 요청이 있으면 가져가며 지우고, 어떤 점프인지 알려 준다
    public JumpType ConsumeJumpRequest(bool grounded)
    {
        if (!_jumpRequested) return JumpType.None;

        _jumpRequested = false;

        if (grounded) return JumpType.Ground;

        if (_airJumpsUsed >= PlayerBStat.Locomotion.MaxAirJumps) return JumpType.None;

        _airJumpsUsed++;
        return JumpType.Air;
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // 점프 키를 누르면 InputHandler가 부른다 (잠겨 있으면 부르지 않는다)
    private void RequestJump()
    {
        _jumpRequested = true;
    }
}
