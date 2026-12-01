using Unity.Cinemachine;
using UnityEngine;

// CinemachineCamera 오브젝트에 붙이는 확장. 카메라가 언덕·경사 같은 바닥 아래로 들어가지 않게 바닥 위로만 올린다.
// A 카메라는 건물에 가려져도 피하지 않고 PlayerAOcclusionFade로 투명하게 만드는데, 바닥은 투명하게 만들 수 없어
// 언덕에서 카메라가 지면 아래로 들어가면 바닥이 안 그려져 캐릭터가 하늘에 떠 보인다.
// 그래서 벽·건물은 그대로 두고, 위를 향한 면(바닥)만 골라 카메라를 그 앞·위로 옮긴다.
//   1. 카메라 자리의 지면을 찾아 카메라가 더 낮으면 거리는 그대로 두고 지면 위로 올린다
//   2. 그래도 대상에서 바닥 면에 가려 보이지 않으면(등 뒤가 가파른 오르막 등) 가린 지점 앞으로 당긴다
[AddComponentMenu("Cinemachine/Extensions/Camera Ground Clamp")]
public class CameraGroundClamp : CinemachineExtension
{
    [SerializeField]
    [Tooltip("바닥으로 볼 레이어 (플레이어 레이어는 빼기)")]
    private LayerMask _groundMask = 1;

    [SerializeField, Range(0f, 1f)]
    [Tooltip("이 값보다 위를 향한 면만 바닥으로 본다 (1 = 완전 수평, 0.6 ≈ 53도 경사까지)")]
    private float _minNormalY = 0.6f;

    [SerializeField, Min(0f)]
    [Tooltip("바닥과 카메라 사이에 남길 높이 (m)")]
    private float _clearance = 0.4f;

    [SerializeField, Min(0f)]
    [Tooltip("따라가는 대상보다 이만큼 위까지를 바닥으로 본다 (m). 크면 경사에 강하지만 낮은 지붕 위로 올라갈 수 있다")]
    private float _probeAbove = 2f;

    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Body)
            return;

        Vector3 camera = state.GetCorrectedPosition();
        Vector3 moved = camera;
        bool hasOrigin = vcam.Follow != null;
        Vector3 origin = hasOrigin ? vcam.Follow.position : camera;

        // 1. 카메라 자리의 지면보다 낮으면 그 위로 (대상 높이 + _probeAbove 아래의 면만 본다. 더 높은 지붕은 무시)
        float top = Mathf.Max(origin.y, camera.y) + _probeAbove;
        Vector3 start = new Vector3(camera.x, top, camera.z);

        if (Physics.Raycast(start, Vector3.down, out RaycastHit ground, top - (camera.y - _clearance), _groundMask, QueryTriggerInteraction.Ignore)
            && ground.normal.y >= _minNormalY)
        {
            moved.y = Mathf.Max(moved.y, ground.point.y + _clearance);
        }

        // 2. 그 자리가 대상에서 바닥 면에 가려 보이지 않으면 가린 지점 앞으로
        if (hasOrigin && IsBlockedByGround(origin, moved, out RaycastHit block))
            moved = block.point + block.normal * _clearance;

        state.PositionCorrection += moved - camera;
    }

    private bool IsBlockedByGround(Vector3 from, Vector3 to, out RaycastHit hit)
    {
        Vector3 direction = to - from;
        float distance = direction.magnitude;
        hit = default;

        if (distance < 0.01f)
            return false;

        return Physics.Raycast(from, direction / distance, out hit, distance, _groundMask, QueryTriggerInteraction.Ignore)
            && hit.normal.y >= _minNormalY;
    }
}
