using UnityEngine;

// 일반 공격 조각의 높이(UseHeight)를 맡는 도우미 (PlayerBAttack이 new로 만들어 들고 있는다)
// 스킬 조각의 높이는 PlayerBSkillMove가 따로 맡는다
//
// 높이 0 = 타를 시작한 땅 높이
// UseHeight 조각: 조각이 시작될 때 높이에서 Height까지 부드럽게(SmoothStep) 오르내리고, ReachAt 지점부터는 유지한다
//                 그동안 중력을 끈다. UseHeight가 아닌 조각이 오거나 공격이 끝나면 중력을 다시 켠다
public class PlayerBPieceHeight
{
    private readonly Transform _body;
    private readonly PlayerBMotor _motor;

    private float _groundY;     // 타를 시작할 때 땅 높이
    private float _startHeight; // 조각이 시작될 때 땅에서의 높이
    private float _lastHeight;  // 지난 프레임의 목표 높이 (이번 이동량 = 이번 높이 - 지난 높이)
    private bool _active;       // 지금 높이를 정하고 있나 (중력 꺼짐)

    public PlayerBPieceHeight(Transform body, PlayerBMotor motor)
    {
        _body = body;
        _motor = motor;
    }

    // 타를 시작할 때: 지금 높이를 땅으로 기억한다
    public void BeginStep()
    {
        _groundY = _body.position.y;
    }

    // 조각을 시작할 때
    public void StartPiece(PlayerBMotionPiece piece)
    {
        if (!piece.UseHeight)
        {
            Stop();
            return;
        }

        _active = true;
        _motor.SetHeightControl(true);
        _startHeight = _body.position.y - _groundY;
        _lastHeight = _startHeight;
    }

    // 매 프레임: 진행도(클립 기준 0~1)에 맞는 높이로 옮긴다
    public void Tick(PlayerBMotionPiece piece, float progress)
    {
        if (!_active) return;

        float span = piece.ClipEnd - piece.ClipStart;
        float local = span > 0f ? Mathf.Clamp01((progress - piece.ClipStart) / span) : 1f;
        float reach = Mathf.Clamp01(local / piece.ReachAt);
        float height = Mathf.Lerp(_startHeight, piece.Height, Mathf.SmoothStep(0f, 1f, reach));

        _motor.MoveBy(Vector3.up * (height - _lastHeight));
        _lastHeight = height;
    }

    // 높이 정하기를 끝내고 중력을 돌려준다
    public void Stop()
    {
        if (!_active) return;

        _active = false;
        _motor.SetHeightControl(false);
    }
}
