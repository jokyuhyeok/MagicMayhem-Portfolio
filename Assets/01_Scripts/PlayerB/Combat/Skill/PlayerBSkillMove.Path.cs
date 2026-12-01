using UnityEngine;

// PlayerBSkillMove의 경로·순간이동·몸 방향 계산 (파일만 나눔. 본체·필드는 PlayerBSkillMove.cs)
public partial class PlayerBSkillMove
{
    // --------------------- 내부 처리 ---------------------------------------------------

    // 이번 프레임에 오르내릴 높이 (시작 높이 → Height를 reach만큼)
    private float GetHeightStep(PlayerBMotionPiece piece, float reach)
    {
        float height = Mathf.Lerp(_startHeight, piece.Height, reach);
        float step = height - _lastHeight;
        _lastHeight = height;
        return step;
    }

    // 이동 방식에 맞는 경로 위 지점
    private Vector3 GetPathPoint(PlayerBMotionPiece piece, float reach, float pieceProgress)
    {
        if (piece.Movement == PlayerBPieceMove.Dash) return Vector3.Lerp(_dashStart, _dashEnd, GetDashFraction(piece, reach));
        if (piece.Movement == PlayerBPieceMove.Orbit) return GetOrbitPoint(piece, reach, pieceProgress);

        // 곧게 다가가기·물러나기: 빠르기 곡선을 적용한다 (MoveEase 1이면 그대로)
        float eased = GetEasedReach(reach, piece.MoveEase);

        if (piece.Movement == PlayerBPieceMove.Approach) return GetApproachPoint(piece, eased);
        if (piece.Movement == PlayerBPieceMove.Backstep) return _center + _startDirection * (_startDistance + piece.Distance * eased);

        return _center + _startDirection * Mathf.Lerp(_startDistance, GetBackstepToDistance(piece), eased);
    }

    // 빠르기 곡선: 1 - (1 - t)^ease → 처음에 빠르고 도착할 때 느려진다
    private static float GetEasedReach(float reach, float ease)
    {
        if (ease <= 1f) return reach;

        return 1f - Mathf.Pow(1f - reach, ease);
    }

    // 돌진 경로를 정하고 그 방향을 본다
    // 1. 중심에서 (B가 볼 때) 오른쪽으로 SideOffset 떨어진 지점을 지나간다
    // 2. 그 지점에서 같은 방향으로 Distance만큼 더 가서 멈춘다
    private void PlanDash(PlayerBMotionPiece piece)
    {
        Vector3 toCenter = -_startDirection; // RecordStart가 정한 "중심 → B"의 반대
        Vector3 right = Vector3.Cross(Vector3.up, toCenter);
        Vector3 passPoint = _center + right * piece.SideOffset;

        Vector3 direction = passPoint - _dashStart;
        direction.y = 0f;
        direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : toCenter;

        _dashEnd = passPoint + direction * piece.Distance;

        // 적 옆 지점이 경로의 어디쯤인가 (두 박자 대시의 브레이크 자리)
        float total = Vector3.Distance(_dashStart, _dashEnd);
        _dashBrakePoint = total > 0.01f ? Mathf.Clamp01(Vector3.Distance(_dashStart, passPoint) / total) : 0.5f;

        Turn(direction);

        _motor.PassThroughEnemies(_dashStart, _dashEnd);
    }

    // 돌진 진행(reach 0~1) → 경로 위 위치(0~1). 브레이크가 있으면 두 박자로:
    // 1. DashBrakeAt까지 감속하며 적 옆 지점에 닿는다  2. DashBrakeTime 동안 거의 멈춘다 (아주 조금만 밀린다)
    // 3. 남은 길은 바로 최고 속도로 빠져나간다 (일정한 속도 = 처음부터 빠르다)
    private float GetDashFraction(PlayerBMotionPiece piece, float reach)
    {
        if (piece.DashBrakeTime <= 0f) return reach;

        const float Creep = 0.04f; // 브레이크 동안 밀리는 양 (남은 길 기준)
        float brakeStart = piece.DashBrakeAt;
        float brakeEnd = Mathf.Min(0.99f, brakeStart + piece.DashBrakeTime);
        float creepEnd = _dashBrakePoint + (1f - _dashBrakePoint) * Creep;

        if (reach <= brakeStart)
        {
            float t = reach / brakeStart;
            return _dashBrakePoint * (1f - (1f - t) * (1f - t));
        }

        if (reach <= brakeEnd) return Mathf.Lerp(_dashBrakePoint, creepEnd, (reach - brakeStart) / (brakeEnd - brakeStart));

        return Mathf.Lerp(creepEnd, 1f, (reach - brakeEnd) / (1f - brakeEnd));
    }

    // 진행도가 지난 순간이동을 한다
    // 한 프레임에 여러 개가 지났으면(느린 프레임) 마지막 자리로 한 번만 옮긴다
    private void UpdateBlinks(PlayerBMotionPiece piece, float progress)
    {
        PlayerBBlinkCue[] blinks = piece.Blinks;

        if (blinks == null) return;

        int last = -1;

        while (_nextBlink < blinks.Length && progress >= blinks[_nextBlink].At)
        {
            last = _nextBlink;
            _nextBlink++;
        }

        if (last < 0) return;

        Blink(GetBlinkPoint(piece, blinks[last]));

        if (blinks[last].Feel != null) GameFeel.Play(blinks[last].Feel);
    }

    // 지금 자리에서 point로 한 번에 옮긴다. 가는 길의 적은 뚫고 지나가고, 벽에 막히면 그 앞에서 멈춘다
    private void Blink(Vector3 point)
    {
        Vector3 from = _body.position;
        Vector3 step = point - from;
        step.y = 0f;

        _motor.PassThroughEnemies(from, from + step);
        _motor.MoveBy(step);
        _motor.StopPassThrough();
    }

    // 순간이동 자리: 중심에서 (줄의 거리 또는 조각의 Distance), 시전한 쪽을 Angle만큼 돌린 방향. 높이는 B 지금 높이
    // Angle + = 카메라에서 볼 때 오른쪽 (카메라는 B 뒤에서 중심 쪽을 보므로, 위에서 볼 때 시계 반대로 돌린다)
    private Vector3 GetBlinkPoint(PlayerBMotionPiece piece, PlayerBBlinkCue blink)
    {
        float distance = blink.Distance > 0f ? blink.Distance : piece.Distance;
        Vector3 direction = Quaternion.AngleAxis(-blink.Angle, Vector3.up) * _castDirection;
        Vector3 point = _center + direction * distance;
        point.y = _body.position.y;
        return point;
    }

    // 시전한 순간 중심 → B 방향을 기록한다 (중심과 겹쳐 있으면 몸 뒤쪽)
    private void RecordCastDirection()
    {
        Vector3 offset = _body.position - _center;
        offset.y = 0f;

        if (offset.sqrMagnitude < 0.0001f) offset = -_body.forward;

        offset.y = 0f;
        _castDirection = offset.normalized;
    }

    // 정한 거리에 착지하기: 보통 Distance, 이미 그보다 멀면 지금 거리 + MinBackstep (뒤로 뛰는데 앞으로 끌려가지 않게)
    private float GetBackstepToDistance(PlayerBMotionPiece piece)
    {
        return Mathf.Max(piece.Distance, _startDistance + piece.MinBackstep);
    }

    // 다가가기: 처음 방향 그대로, 거리만 Distance로
    private Vector3 GetApproachPoint(PlayerBMotionPiece piece, float reach)
    {
        float distance = Mathf.Lerp(_startDistance, piece.Distance, reach);
        return _center + _startDirection * distance;
    }

    // 돌기: 처음 방향(앞뒤 축) 반지름 OrbitDepth, 그 옆(좌우 축) 반지름 Distance인 타원 위
    private Vector3 GetOrbitPoint(PlayerBMotionPiece piece, float reach, float pieceProgress)
    {
        // 좌우 축 = 처음 방향을 왼쪽으로 90도 돌린 방향
        Vector3 side = Quaternion.AngleAxis(90f, Vector3.up) * _startDirection;

        float depthGoal = piece.OrbitDepth > 0f ? piece.OrbitDepth : _startDistance;
        float depth = Mathf.Lerp(_startDistance, depthGoal, reach);

        // 각도 0은 출발점(앞뒤 축 위)이라 좌우 반지름이 커도 튀지 않는다
        float angle = piece.OrbitAngle * pieceProgress * Mathf.Deg2Rad;

        return _center
            + _startDirection * (Mathf.Cos(angle) * depth)
            + side * (Mathf.Sin(angle) * piece.Distance);
    }

    // 지금 위치를 출발점으로 기록한다 (중심에서 본 방향과 거리)
    private void RecordStart()
    {
        Vector3 offset = _body.position - _center;
        offset.y = 0f;

        // 중심과 거의 겹쳐 있으면 몸 뒤쪽에서 출발한다
        if (offset.sqrMagnitude < 0.0001f) offset = -_body.forward;

        _startDirection = offset.normalized;
        _startDistance = offset.magnitude;

        // 경로의 첫 지점 = 지금 위치 (진행 0일 때 경로 위 지점과 같다)
        _lastGoal = _center + _startDirection * _startDistance;
        _dashStart = _lastGoal;
    }

    // 타겟 몸 가운데 (타겟의 조준점). 타겟이 없으면 중심에서 1m 위 (극한 회피 반격 베기 이펙트 자리)
    public Vector3 TargetBodyCenter => PlayerBTargetFinder.IsValid(_target) ? _target.AimPosition : _center + Vector3.up;

    // 타겟이 살아 있으면 그 위치를 따라간다. 사라지면 마지막 위치에 머문다
    private void UpdateCenter()
    {
        if (!PlayerBTargetFinder.IsValid(_target)) return;

        Vector3 position = _target.AimPosition;
        position.y = _groundY;
        _center = position;
    }

    private void FaceCenter()
    {
        Turn(_center - _body.position);
    }

    private void FaceAwayFromCenter()
    {
        Turn(_body.position - _center);
    }

    // Facing 방향으로 이번 프레임 몫(TurnSpeed × 시간)만큼만 돈다. Keep이면 돌지 않는다. TurnRight면 늘 오른쪽으로
    private void TurnSmoothly(PlayerBMotionPiece piece)
    {
        Vector3 direction;

        if (piece.Facing == PlayerBPieceFacing.Target) direction = _center - _body.position;
        else if (piece.Facing == PlayerBPieceFacing.AwayFromTarget) direction = _body.position - _center;
        else return;

        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f) return;

        // 남은 각도 (+ = 오른쪽). 오른쪽으로만 돌 때는 왼쪽(-)이면 한 바퀴를 더해 오른쪽으로 돌아간다
        // 왼쪽으로 조금(30도 이내) 남은 건 타겟이 움직여 생긴 차이라 그대로 맞춘다 (다 돌고 나서 또 한 바퀴 돌지 않게)
        float remaining = Vector3.SignedAngle(_body.forward, direction, Vector3.up);

        if (piece.TurnRight && remaining < -TurnRightSlack) remaining += 360f;

        float maxStep = piece.TurnSpeed * PlayerTime.DeltaTime;
        float step = Mathf.Clamp(remaining, -maxStep, maxStep);
        _body.rotation = Quaternion.AngleAxis(step, Vector3.up) * _body.rotation;
    }

    private void Turn(Vector3 direction)
    {
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f) return;

        _body.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
    }
}
