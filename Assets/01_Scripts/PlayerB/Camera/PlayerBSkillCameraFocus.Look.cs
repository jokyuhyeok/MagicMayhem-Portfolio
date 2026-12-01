using UnityEngine;

// PlayerBSkillCameraFocus의 시점 입력·벽 당김 (파일만 나눔. A의 SkillCameraFocus와 같은 규칙)
// 1. 시점 입력: 스킬 카메라가 도는 중에도 마우스/오른쪽 스틱으로 뷰를 조금 돌린다 (연출 구도 위에 더하고, 스킬이 끝나면 사라진다)
// 2. 벽 당김: Shoulder 샷 카메라가 벽에 막히면 그 앞까지 당겨 온다 (당길 때는 바로, 풀릴 때는 천천히)
public partial class PlayerBSkillCameraFocus
{
    [Header("Obstacle (Shoulder 샷, A와 같은 값)")]
    [Tooltip("카메라가 이 레이어에 막히면 그 앞까지 당겨 온다 (벽 뒤로 빠져 화면이 가려지는 것을 막는다). 적이 막지 않게 지형 레이어만 고른다")]
    [SerializeField] private LayerMask _obstacleMask = 1;
    [Tooltip("막힘을 검사하는 구의 반지름(m)")]
    [SerializeField] private float _obstacleRadius = 0.3f;
    [Tooltip("막혔을 때 벽에서 떨어지는 거리(m)")]
    [SerializeField] private float _obstaclePadding = 0.15f;
    [Tooltip("막혀도 B에게서 이만큼은 떨어진 자리에 둔다(m)")]
    [SerializeField] private float _obstacleMinDistance = 1.2f;
    [Tooltip("벽에서 풀려 원래 자리로 돌아갈 때 걸리는 시간(초). 당겨 올 때는 바로 당기고, 풀릴 때만 천천히 돌아와 모서리에서 덜컥거리지 않는다")]
    [SerializeField] private float _obstacleReleaseTime = 0.35f;

    [Header("Look Input (스킬 중 시점 돌리기, A와 같은 값)")]
    [Tooltip("스킬 카메라가 도는 중에도 시점 입력(마우스/오른쪽 스틱)으로 뷰를 조금 돌릴 수 있게 한다. 연출 구도 위에 더해지고, 스킬이 끝나면 사라진다")]
    [SerializeField] private bool _allowLookInput = true;
    [Tooltip("시점 입력을 읽는 곳. 비워 두면 같은 캐릭터에서 찾는다")]
    [SerializeField] private PlayerBInputHandler _inputHandler;
    [Tooltip("입력 민감도 배율. 평소 시점과 같은 입력 단위(마우스 감도 설정 포함)를 쓰므로 1이면 평소와 비슷하게 돈다")]
    [SerializeField, Min(0f)] private float _lookSensitivity = 1f;
    [Tooltip("연출 구도에서 좌우로 돌릴 수 있는 최대 각도(도)")]
    [SerializeField, Range(0f, 90f)] private float _lookYawLimit = 45f;
    [Header("Ground (스킬 중 시점을 내렸을 때, 평소 카메라 땅 막기와 같은 값)")]
    [Tooltip("땅으로 볼 레이어 (평소 카메라의 CameraGroundClamp와 같게)")]
    [SerializeField] private LayerMask _groundMask = 17;
    [Tooltip("땅과 카메라 사이에 남길 높이(m)")]
    [SerializeField, Min(0f)] private float _groundClearance = 0.4f;

    private float _lookYaw;          // 입력으로 더해진 좌우 각도
    private float _lookPitch;        // 입력으로 더해진 위아래 각도 (+ = 아래를 본다, 평소 시점과 같은 부호)
    private float _basePitch;        // 연출 구도 자체의 위아래 각도 (+ = 내려다봄). 위아래 한계를 평소 시점 한계에 맞추는 데 쓴다
    private float _pullRatio = 1f;   // 원하는 거리 중 실제로 쓰는 비율 (1 = 막힘 없음)

    // 시점 입력을 읽어 연출 구도에 더할 각도를 쌓는다 (마우스는 프레임 이동량 × 감도, 스틱은 초당 회전량. 평소 시점과 같은 규칙)
    private void UpdateLookOffset(float deltaTime)
    {
        if (!_allowLookInput || _inputHandler == null) return;

        Vector2 input = _inputHandler.LookInput;

        if (input.sqrMagnitude <= 0f) return;

        float inputScale = _inputHandler.IsLookFromMouse ? GameSettings.MouseSensitivity : deltaTime;

        _lookYaw = Mathf.Clamp(_lookYaw + input.x * inputScale * _lookSensitivity, -_lookYawLimit, _lookYawLimit);
        // 위아래는 평소 시점과 같은 한계까지 (구도 각도 + 입력 각도가 MinPitch~MaxPitch 안. 평소처럼 아래에서 올려다보는 각도까지 간다)
        _lookPitch = ClampLookPitch(_lookPitch + input.y * inputScale * _lookSensitivity);
    }

    private float ClampLookPitch(float pitch)
    {
        return Mathf.Clamp(pitch, PlayerBStat.Camera.MinPitch - _basePitch, PlayerBStat.Camera.MaxPitch - _basePitch);
    }

    // 카메라 자리를 시선 지점 주위로 돌려 입력으로 더해진 각도만큼 뷰를 튼다 (시선 지점은 그대로 화면 중앙 근처에 남는다)
    private Vector3 ApplyLookOffset(Vector3 position, Vector3 look)
    {
        Vector3 arm = position - look;

        if (arm.sqrMagnitude < 0.0001f) return position;

        // 구도 자체의 위아래 각도 (카메라 → 시선 지점이 아래로 향하면 +)
        _basePitch = Mathf.Asin(Mathf.Clamp(arm.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        _lookPitch = ClampLookPitch(_lookPitch);

        if (Mathf.Approximately(_lookYaw, 0f) && Mathf.Approximately(_lookPitch, 0f)) return position;

        arm = Quaternion.AngleAxis(_lookYaw, Vector3.up) * arm;

        Vector3 right = Vector3.Cross(Vector3.up, -arm);

        if (right.sqrMagnitude > 0.0001f) arm = Quaternion.AngleAxis(_lookPitch, right.normalized) * arm;

        return look + arm;
    }

    // 시선 기준점에서 원하는 카메라 자리까지 벽에 막히면 막힌 곳 앞까지 당겨 온다
    // 당겨 올 때는 바로, 풀릴 때는 _obstacleReleaseTime에 걸쳐 천천히 돌아온다. deltaTime이 0이면 상태를 바꾸지 않고 계산만 한다
    private Vector3 PullInFromObstacles(Vector3 pivot, Vector3 desired, float deltaTime)
    {
        Vector3 offset = desired - pivot;
        float distance = offset.magnitude;

        if (distance < 0.01f || _obstacleMask.value == 0) return desired;

        Vector3 direction = offset / distance;
        float targetRatio = 1f;

        if (Physics.SphereCast(pivot, _obstacleRadius, direction, out RaycastHit hit, distance, _obstacleMask, QueryTriggerInteraction.Ignore))
        {
            float pulled = Mathf.Max(hit.distance - _obstaclePadding, Mathf.Min(_obstacleMinDistance, distance));
            targetRatio = pulled / distance;
        }

        float ratio = targetRatio;

        if (deltaTime > 0f)
        {
            _pullRatio = targetRatio < _pullRatio || _obstacleReleaseTime <= 0f
                ? targetRatio
                : Mathf.Lerp(_pullRatio, targetRatio, 1f - Mathf.Exp(-deltaTime / _obstacleReleaseTime));

            ratio = _pullRatio;
        }

        return pivot + direction * (distance * ratio);
    }

    // 시점을 내려 카메라가 땅 밑으로 가면, 시선 지점에서 카메라 쪽으로 땅에 닿은 곳 바로 위로 당겨 온다
    // (평소 카메라처럼 땅에 붙어 가까이서 올려다보는 구도가 된다. 땅을 뚫지 않는다)
    private Vector3 PullAboveGround(Vector3 look, Vector3 desired)
    {
        Vector3 offset = desired - look;
        float distance = offset.magnitude;

        if (distance < 0.01f || _groundMask.value == 0) return desired;

        if (Physics.Raycast(look, offset / distance, out RaycastHit hit, distance + _groundClearance, _groundMask, QueryTriggerInteraction.Ignore)
            && hit.normal.y >= 0.6f)
        {
            return hit.point + hit.normal * _groundClearance;
        }

        return desired;
    }

    // 계산한 샷 자리에 시점 입력·벽 당김을 더하고 회전을 다시 구한다 (A와 같은 순서: Shoulder는 튼 뒤에 벽 당김)
    private void ApplyLookAndObstacle(SkillShot shot, Vector3 look, float deltaTime, ref Vector3 position, ref Quaternion rotation)
    {
        Vector3 moved = ApplyLookOffset(position, look);
        moved = PullAboveGround(look, moved);

        if (shot.Mode == SkillShotMode.Shoulder)
        {
            Vector3 pivot = PoseFeet + Vector3.up * shot.PivotHeight;
            moved = PullInFromObstacles(pivot, moved, deltaTime);
        }

        if (moved == position) return;

        position = moved;
        rotation = PlayerBShotMath.LookAt(position, look, rotation);

        if (shot.ShakeStrength > 0f) rotation *= PlayerBShotMath.Shake(shot, _shotTime);
    }
}
