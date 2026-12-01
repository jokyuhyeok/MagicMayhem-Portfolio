using UnityEngine;

// 스킬의 "타겟 기준" 움직임을 맡는 도우미 (PlayerBSkill이 new로 만들어 들고 있는다)
//
// 중심점: 시전할 때 휠 고정 대상 → 최근에 때린 적(데이터에서 켠 스킬만) → 가장 가까운 적 (모두 사거리 안일 때)
//         없으면 바라보는 방향 앞쪽 지점 (허공 시전)
//         적이 살아 있는 동안은 적 위치를 따라간다
// 몸 방향: 조각이 시작될 때 Facing대로 (그대로 / 중심을 본다 / 중심을 등진다). TurnSpeed가 있으면 바로 돌지 않고 서서히 돈다
// 이동: Approach·Orbit 조각에서 중심 기준 원·타원 위의 점으로 옮긴다
//   - Approach = 처음 방향 그대로, 거리만 Distance로
//   - Backstep = 처음 방향 그대로, 지금 거리보다 Distance만큼 더 멀리 (뒤로 물러나기)
//   - BackstepTo = 처음 방향 그대로, 타겟에서 Distance 거리에 착지 (이미 멀면 MinBackstep만큼만 더 멀리)
//   - Orbit = 중심을 돌며 타원. 앞뒤 반지름 OrbitDepth, 좌우 반지름 Distance
//   - Dash = 중심 오른쪽 SideOffset 지점을 지나 반대편으로 Distance만큼 직선. 몸은 돌진 방향으로 고정
//            다음 Dash는 반대편에서 다시 중심 오른쪽을 지나므로 X자로 엇갈리며 왕복한다
//            돌진하는 동안 경로 주변 적과는 부딪히지 않는다 (Motor.PassThroughEnemies, 다음 조각이 시작될 때 되돌린다)
//   - Blink = Blinks의 시점마다 중심에서 Distance, 시전한 순간 B가 있던 쪽(_castDirection)을 Angle만큼 돌린 자리로 한 번에 옮긴다
//             가는 길의 적은 뚫고, 벽에는 막힌다
// 높이: UseHeight 조각은 시전한 땅 높이를 기준으로 Height까지 서서히 오르내린다 (그동안 중력은 꺼진다)
//       중심점 높이는 늘 시전한 땅 높이로 둔다 (B가 공중에 있어도 범위 피해·카메라 기준이 땅에 있게)
// 벽: 경로가 이번 프레임에 움직인 만큼만 옮긴다. 벽에 막히면 그 자리에서 멈추고, 밀린 거리를 따라잡지 않는다 (팀 합의)
// TODO(회의): 돌기 중 벽에 막히면 B가 타원에서 밀린 채로 끝나, 타원 경로·중심 기준 이펙트(폭발·카메라)와 어긋날 수 있다.
//             방법 후보: 시작 전 경로 검사로 반지름 줄이기 / 막히면 남은 돌기 생략 / 이펙트를 B 실제 위치 기준으로
public partial class PlayerBSkillMove
{
    private const float TurnRightSlack = 30f; // TurnRight: 왼쪽으로 이만큼(도) 안쪽은 한 바퀴 돌지 않고 그대로 맞춘다

    private readonly Transform _body;
    private readonly PlayerBMotor _motor;

    private ITargetable _target;      // 시전할 때 정한 타겟 (없으면 null)
    private Vector3 _center;          // 중심점 (높이는 B와 같게 맞춘다)
    private Vector3 _startDirection;  // 조각이 시작될 때 중심 → B 방향 (크기 1)
    private float _startDistance;     // 조각이 시작될 때 중심까지 거리
    private Vector3 _lastGoal;        // 지난 프레임의 경로 위 지점 (이번 이동량 = 이번 지점 - 지난 지점)
    private Vector3 _dashStart;       // Dash 조각의 출발점
    private Vector3 _dashEnd;         // Dash 조각의 도착점 (중심 옆을 지나 반대편)
    private float _dashBrakePoint;    // Dash 경로에서 적 옆 지점의 위치 (출발 0 ~ 도착 1)
    private float _groundY;           // 시전할 때 B 높이 (높이 0의 기준)
    private float _startHeight;       // 조각이 시작될 때 땅에서의 높이
    private float _lastHeight;        // 지난 프레임의 목표 높이 (이번 높이 이동량 = 이번 높이 - 지난 높이)
    private Vector3 _castDirection;   // 시전한 순간 중심 → B 방향 (크기 1). Blink 자리의 0도 = 카메라 쪽
    private int _nextBlink;           // Blink 조각에서 다음에 할 순간이동 번호

    public Vector3 Center => _center;

    // 시전할 때 사거리 안에서 노릴 적을 찾았나 (못 찾았으면 앞쪽 빈 지점이 중심)
    public bool HasTarget => _target != null;

    public PlayerBSkillMove(Transform body, PlayerBMotor motor)
    {
        _body = body;
        _motor = motor;
    }

    // --------------------- 스킬이 부르는 함수 --------------------------------------------

    // 시전할 때 한 번: 중심점을 정하고 그쪽을 본다
    // 고르는 순서: 휠 고정 대상 → 최근에 때린 적 → 가장 가까운 적 (모두 사거리 안일 때만. 먼 적에게 돌진하지 않게)
    // lockedTarget = 휠 고정 대상, recentTarget = 최근에 때린 적 (없으면 null)
    public void ChooseCenter(float targetRange, float noTargetDistance, ITargetable lockedTarget, ITargetable recentTarget)
    {
        _groundY = _body.position.y;

        if (PlayerBTargetFinder.IsInRange(lockedTarget, _body.position, targetRange))
        {
            _target = lockedTarget;
        }
        else if (PlayerBTargetFinder.IsInRange(recentTarget, _body.position, targetRange))
        {
            _target = recentTarget;
        }
        else
        {
            _target = PlayerBTargetFinder.FindNearest(_body.position, targetRange);
        }

        Vector3 forward = _body.forward;
        forward.y = 0f;
        _center = _body.position + forward.normalized * noTargetDistance;

        UpdateCenter();
        RecordCastDirection();
        FaceCenter();
    }

    // 조각이 시작될 때: 몸 방향을 정하고, 코드 이동 조각이면 출발점을 기록한다
    public void BeginPiece(PlayerBMotionPiece piece)
    {
        _motor.StopPassThrough(); // 앞 조각이 돌진이었으면 적과의 충돌을 되돌린다
        UpdateCenter();

        // 도는 속도가 정해져 있으면 바로 돌지 않고 UpdatePiece에서 서서히 돈다
        if (piece.TurnSpeed <= 0f)
        {
            if (piece.Facing == PlayerBPieceFacing.Target) FaceCenter();
            else if (piece.Facing == PlayerBPieceFacing.AwayFromTarget) FaceAwayFromCenter();
        }

        // 높이: 켜면 중력을 멈추고 지금 높이에서 출발한다 (끄면 다시 중력을 받는다)
        _motor.SetHeightControl(piece.UseHeight);
        _startHeight = _body.position.y - _groundY;
        _lastHeight = _startHeight;

        if (piece.Movement == PlayerBPieceMove.RootMotion) return;

        // 순간이동: 조각 동안 Blinks의 시점마다 옮긴다
        if (piece.Movement == PlayerBPieceMove.Blink)
        {
            _nextBlink = 0;
            return;
        }

        RecordStart();

        if (piece.Movement == PlayerBPieceMove.Dash) PlanDash(piece);
    }

    // Approach·Orbit·Dash 조각 동안 매 프레임: 진행도에 맞춰 경로를 따라 옮긴다
    // Approach·Orbit·Backstep은 중심을 보고 (Facing이 AwayFromTarget이면 등지고), Dash는 돌진 방향 그대로 (중심을 지나칠 때 몸이 뒤집히지 않게)
    public void UpdatePiece(PlayerBMotionPiece piece, float progress)
    {
        // 조각 안에서의 진행 (ClipStart = 0, ClipEnd = 1)
        float length = piece.ClipEnd - piece.ClipStart;
        float pieceProgress = length > 0f ? Mathf.Clamp01((progress - piece.ClipStart) / length) : 1f;

        // 목표 거리·높이까지 서서히 (ReachAt 지점에 도착, 그 뒤로는 유지)
        float reach = Mathf.Clamp01(pieceProgress / piece.ReachAt);
        float heightStep = piece.UseHeight ? GetHeightStep(piece, reach) : 0f;

        // 도는 속도가 정해진 조각: 이동 방식과 상관없이 Facing 방향으로 서서히 돈다
        if (piece.TurnSpeed > 0f)
        {
            UpdateCenter();
            TurnSmoothly(piece);
        }

        // 루트모션 조각: 수평은 애니메이션이 맡고, 높이만 옮긴다
        if (piece.Movement == PlayerBPieceMove.RootMotion)
        {
            if (piece.UseHeight) _motor.MoveBy(Vector3.up * heightStep);
            return;
        }

        UpdateCenter();

        // 순간이동 조각: 시점이 된 자리로 옮기고, 그 사이에는 제자리에서 Facing대로 본다
        if (piece.Movement == PlayerBPieceMove.Blink)
        {
            UpdateBlinks(piece, progress);

            if (piece.UseHeight) _motor.MoveBy(Vector3.up * heightStep);

            if (piece.TurnSpeed > 0f) return;

            if (piece.Facing == PlayerBPieceFacing.Target) FaceCenter();
            else if (piece.Facing == PlayerBPieceFacing.AwayFromTarget) FaceAwayFromCenter();

            return;
        }

        Vector3 goal = GetPathPoint(piece, reach, pieceProgress);

        // 지금 위치가 아니라 지난 지점과의 차이만큼 옮긴다.
        // 벽에 막혀 덜 갔어도 다음 프레임에 그만큼 더 가지 않는다 → 벽에서 멈추고 튀지 않는다
        Vector3 step = goal - _lastGoal;
        step.y = heightStep;
        _motor.MoveBy(step);
        _lastGoal = goal;

        // 몸 방향: 돌진은 돌진 방향 그대로, 타겟을 등지는 조각은 계속 등지고 (뒤로 뛰며 미리 돌아서기), 나머지는 중심을 본다
        // 서서히 도는 조각은 위에서 이미 돌렸다
        if (piece.Movement == PlayerBPieceMove.Dash || piece.TurnSpeed > 0f) return;

        if (piece.Facing == PlayerBPieceFacing.AwayFromTarget) FaceAwayFromCenter();
        else FaceCenter();
    }
}
