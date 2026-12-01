using Unity.Cinemachine;
using UnityEngine;

// CinemachineCamera 오브젝트에 붙이는 확장. 게임필의 FOV 펀치를 카메라 렌즈에 "더해서" 적용하고, 패링 카메라의 확대(시선 방향 당김)를 더한다.
// 카메라 세팅(기본 FOV, 줌 등)을 덮어쓰지 않고 마지막 단계에서 변화량만 얹으므로 기존 설정과 부딪히지 않는다.
// 흔들림은 이 확장이 아니라 CinemachineImpulseListener가 받는다 (같은 오브젝트에 함께 붙인다).
[AddComponentMenu("Cinemachine/Extensions/Game Feel (FOV)")]
public class GameFeelCameraExtension : CinemachineExtension
{
    [Tooltip("패링 확대로 당겨도 카메라가 추적 대상(피벗)에서 이 거리보다 가까워지지 않게 한다(m). 벽에 막혀 이미 가까운 상황에서 캐릭터에 박히는 것을 막는다")]
    [SerializeField, Min(0f)] private float _minParryDistance = 2.5f;

    // 이어지는 흔들림(GameFeel.SustainShake)의 떨림 빠르기(초당 노이즈 진행)
    private const float SustainedShakeFrequency = 18f;

    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize)
            return;

        // 패링 카메라의 확대: 계산이 끝난 카메라를 시선 방향으로 당긴다 (구도와 벽 회피는 그대로 둔 채 가까워진다)
        float dolly = PlayerAParryCameraFocus.Dolly + PlayerBParryCameraFocus.Dolly;

        // 이미 대상에 가까운 카메라(벽에 막힌 경우 등)는 최소 거리까지만 당긴다
        if (dolly > 0f && vcam.Follow != null)
        {
            float distance = Vector3.Distance(state.RawPosition, vcam.Follow.position);
            float minDistance = PlayerBParryCameraFocus.Dolly > 0f ? Mathf.Max(_minParryDistance, PlayerBParryCameraFocus.MinDistance) : _minParryDistance;
            dolly = Mathf.Min(dolly, Mathf.Max(0f, distance - minDistance));
        }

        if (dolly > 0f)
            state.RawPosition += state.RawOrientation * Vector3.forward * dolly;

        // 줌 펄스 초점: 확대되는 만큼 카메라가 초점 지점을 향해 돌아, 화면 중심이 아니라 그 지점으로 확대된다
        if (GameFeel.TryGetZoomFocus(out Vector3 focus, out float focusWeight))
        {
            Vector3 toFocus = focus - state.GetCorrectedPosition();

            if (toFocus.sqrMagnitude > 0.0001f)
                state.RawOrientation = Quaternion.Slerp(state.RawOrientation, Quaternion.LookRotation(toFocus, Vector3.up), focusWeight);
        }

        // 빨려듦: 카메라를 지점 쪽으로 당긴다 (지점에 닿기 전에 멈추도록 남은 거리의 70%까지만)
        if (GameFeel.TryGetSuction(out Vector3 suctionPoint, out float suctionOffset, vcam))
        {
            Vector3 toPoint = suctionPoint - state.GetCorrectedPosition();
            float distance = toPoint.magnitude;

            if (distance > 0.01f)
                state.PositionCorrection += toPoint / distance * Mathf.Min(suctionOffset, distance * 0.7f);
        }

        // 이어지는 흔들림: 실제 시간으로 흐르는 노이즈로 카메라 방향을 amplitude(도)만큼 떤다 (슬로우·히트스톱 중에도 멈추지 않는다)
        float sustained = GameFeel.SustainedShake;

        if (sustained > 0f)
        {
            float t = Time.unscaledTime * SustainedShakeFrequency;
            float pitch = (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f;
            float yaw = (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f;
            float roll = (Mathf.PerlinNoise(t, 5.1f) - 0.5f) * 2f;
            state.RawOrientation *= Quaternion.Euler(pitch * sustained, yaw * sustained, roll * sustained * 0.5f);
        }

        float offset = GameFeel.FovOffset;

        if (Mathf.Approximately(offset, 0f))
            return;

        LensSettings lens = state.Lens;
        lens.FieldOfView = Mathf.Clamp(lens.FieldOfView + offset, 1f, 170f);
        state.Lens = lens;
    }
}
