using Unity.Cinemachine;
using UnityEngine;

// 평소 따라가는 카메라가 건물 벽을 뚫지 않게 한다.
// Cinemachine 기본 장애물 피하기는 Default 레이어의 작은 소품/적에도 반응해 카메라가 떨리므로,
// 크고 벽처럼 선 충돌체(건물)만 골라서 피한다. 작은 물체는 PlayerAOcclusionFade가 투명하게 처리한다.
[DisallowMultipleComponent]
public class CameraBuildingClamp : CinemachineExtension
{
    [Tooltip("건물로 취급할 충돌 레이어")]
    [SerializeField] private LayerMask _mask = 1;

    [Tooltip("카메라 충돌 반지름(m)")]
    [SerializeField, Min(0.01f)] private float _radius = 0.25f;

    [Tooltip("벽에서 띄울 여유 거리(m)")]
    [SerializeField, Min(0f)] private float _padding = 0.1f;

    [Tooltip("이보다 가까이는 당기지 않는다(m)")]
    [SerializeField, Min(0f)] private float _minDistance = 1f;

    [Tooltip("건물로 볼 최소 높이(m). 울타리/벤치/가로등 같은 작은 물체는 무시한다")]
    [SerializeField, Min(0f)] private float _minHeight = 2f;

    [Tooltip("건물로 볼 최소 가로 크기(m)")]
    [SerializeField, Min(0f)] private float _minWidth = 1f;

    [Tooltip("이 값보다 위를 향한 면(바닥/지붕 윗면)은 벽으로 보지 않는다 (법선 Y 한계)")]
    [SerializeField, Range(0f, 1f)] private float _maxNormalY = 0.6f;

    [Tooltip("벽에서 풀려 제자리로 돌아오는 시간(초). 당길 때는 바로 당긴다")]
    [SerializeField, Min(0f)] private float _releaseTime = 0.3f;

    private const int MaxHits = 16;
    private static readonly RaycastHit[] s_hits = new RaycastHit[MaxHits];

    private float _ratio = 1f;

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || !Application.isPlaying || vcam.Follow == null)
            return;

        Vector3 pivot = vcam.Follow.position + Vector3.up * 1.5f;
        Vector3 desired = state.GetCorrectedPosition();
        Vector3 offset = desired - pivot;
        float distance = offset.magnitude;

        if (distance < 0.01f)
            return;

        Vector3 direction = offset / distance;
        float target = 1f;
        int count = Physics.SphereCastNonAlloc(pivot, _radius, direction, s_hits, distance, _mask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = s_hits[i];

            if (hit.distance <= 0f || hit.distance >= nearest || !IsBuilding(hit))
                continue;

            nearest = hit.distance;
        }

        if (nearest < float.MaxValue)
        {
            float pulled = Mathf.Max(nearest - _padding, Mathf.Min(_minDistance, distance));
            target = Mathf.Clamp01(pulled / distance);
        }

        if (deltaTime < 0f || target < _ratio || _releaseTime <= 0f)
            _ratio = target;
        else
            _ratio = Mathf.Lerp(_ratio, target, 1f - Mathf.Exp(-deltaTime / _releaseTime));

        if (_ratio >= 0.999f)
            return;

        Vector3 clamped = pivot + direction * (distance * _ratio);
        state.PositionCorrection += clamped - desired;
    }

    private bool IsBuilding(RaycastHit hit)
    {
        Collider collider = hit.collider;

        if (collider == null || collider.isTrigger || hit.normal.y > _maxNormalY)
            return false;

        if (collider.GetComponentInParent<CharacterController>() != null || collider.attachedRigidbody != null)
            return false;

        Vector3 size = collider.bounds.size;
        return size.y >= _minHeight && Mathf.Max(size.x, size.z) >= _minWidth;
    }
}
