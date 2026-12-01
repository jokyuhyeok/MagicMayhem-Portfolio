using Unity.Cinemachine;
using UnityEngine;

// 캐릭터를 따라가는 Cinemachine 카메라의 그리기 거리(렌즈 Far Clip)를 시작할 때 덮어쓴다.
// 플레이어 프리팹은 500m로 두고, 맵 쪽에서만 줄인다. 이 컴포넌트를 끄면 프리팹 값 그대로 동작한다.
// 스킬 연출 카메라(ActingCamera)는 연결하지 않는다
public class FollowCameraFarClip : MonoBehaviour
{
    [Tooltip("그리기 거리(m). 길 끝 먼 건물이 사라지는 대신 그리기 호출이 줄어든다")]
    [SerializeField][Min(10f)] private float _farClip = 350f;

    [Tooltip("캐릭터를 따라가는 카메라 (PlayerAFollowCamera, PlayerBFollowCamera)")]
    [SerializeField] private CinemachineCamera[] _cameras;

    private void Awake()
    {
        if (_cameras == null) return;

        foreach (CinemachineCamera cam in _cameras)
        {
            if (cam == null) continue;

            // Lens는 구조체 복사본이라 값을 꺼내 고친 뒤 다시 넣어야 카메라에 반영된다
            LensSettings lens = cam.Lens;
            lens.FarClipPlane = _farClip;
            cam.Lens = lens;
        }
    }
}
