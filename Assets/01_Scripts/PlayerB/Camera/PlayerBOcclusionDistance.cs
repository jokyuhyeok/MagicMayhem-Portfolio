using UnityEngine;

// 가린 물체를 투명하게 만드는 대신 카메라 거리를 줄인다 (탐험·전투·보스 모두 같다)
// 가림 판정은 PlayerBOcclusionFade가 투명화 때와 똑같이 하고, B에 가장 가까운 가린 물체까지의 거리를 Tick으로 넘겨 준다
// (판정은 당기기 전 카메라 자리에서 한다. 당긴 뒤 자리에서 보면 물체가 카메라 뒤로 빠져 "안 가림"이 되어 당겼다 풀었다를 반복한다)
//   1. 목표 확정: 가린 물체의 카메라 쪽 면을 Margin만큼 지난 곳(B 쪽)까지 당기는 양을 한 번 계산해 확정한다
//   2. 이동: 확정한 목표까지 SmoothDamp로 따라간다. 이동 중에는 목표를 다시 계산하지 않는다 (판정을 무시한다)
//   3. 도착 후 재평가: 도착하면 다시 판정해, 가리면 새 목표, 안 가리면 원래 거리(당김 0)를 확정한다
//   4. B와 Min Distance보다 가까이는 당기지 않는다. 각도는 건드리지 않고 거리만 바꾼다
// 당긴 양(Amount)은 PlayerBFollowPositionOnly가 카메라 거리에서 뺀다
public class PlayerBOcclusionDistance : MonoBehaviour
{
    private const float ArriveThreshold = 0.02f; // 목표와 이만큼 가까워지면 도착(m)
    private const float RetargetThreshold = 0.05f; // 재평가 때 목표가 이만큼 넘게 달라야 새로 확정한다(m)

    [Header("Distance")]
    [Tooltip("가린 물체의 카메라 쪽 면에서 이만큼 더 B 쪽에 카메라를 둔다(m)")]
    [SerializeField] private float _margin = 0.3f;
    [Tooltip("B 몸 중심과 카메라가 이보다 가까워지게는 당기지 않는다(m)")]
    [SerializeField] private float _minDistance = 1.5f;

    [Header("Time")]
    [Tooltip("당길 때 목표까지 따라가는 시간(초, SmoothDamp). 가린 채로 오래 있지 않게 짧게")]
    [SerializeField] private float _inTime = 0.17f;
    [Tooltip("원래 거리로 돌아갈 때 따라가는 시간(초)")]
    [SerializeField] private float _outTime = 0.5f;

    private float _amount;   // 지금 당긴 양(m)
    private float _target;   // 확정한 목표 당김 양(m)
    private float _velocity; // SmoothDamp 속도
    private bool _moving;    // 목표로 이동 중 (이동 중에는 판정을 무시한다)
    private PlayerBFollowPositionOnly _follow; // 같은 오브젝트의 카메라 따라가기 (원래 카메라 자리를 구한다)

    // 지금 당긴 양(m). 카메라 거리에서 이만큼 뺀다
    public float Amount => _amount;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        _follow = GetComponent<PlayerBFollowPositionOnly>();
    }

    private void OnValidate()
    {
        _margin = Mathf.Max(0f, _margin);
        _minDistance = Mathf.Max(0f, _minDistance);
        _inTime = Mathf.Max(0.01f, _inTime);
        _outTime = Mathf.Max(0.01f, _outTime);
    }

    private void OnDisable()
    {
        ResetDistance();
    }

    // --------------------- 외부 호출 ---------------------------------------------------

    // 바로 원래 거리로 (조작이 빠졌을 때 등)
    public void ResetDistance()
    {
        _amount = 0f;
        _target = 0f;
        _velocity = 0f;
        _moving = false;
    }

    // 당기기 전 원래 카메라 자리: 카메라가 매달린 지점(ThirdPersonFollow의 손 위치)에서 줄이기 전 거리만큼 뒤
    // (지금 카메라 위치에서 거꾸로 계산하면 Cinemachine 감속·관통 방지·땅 고정 때문에 자리가 매번 틀어진다)
    public bool TryGetOriginalCameraPosition(Vector3 cameraForward, out Vector3 position)
    {
        position = Vector3.zero;

        if (_follow == null || _follow.ThirdPerson == null) return false;

        _follow.ThirdPerson.GetRigPositions(out _, out _, out Vector3 hand);
        position = hand - cameraForward * _follow.FullDistance;
        return true;
    }

    // 이번 프레임 판정으로 당긴 양을 갱신한다
    // occluded: 가렸나 / occluderEnter: 당기기 전 카메라 자리에서 B에 가장 가까운 가린 물체의 카메라 쪽 면까지 거리(m)
    // length: 당기기 전 카메라 자리 ~ B 몸 중심 거리(m)
    public void Tick(bool occluded, float occluderEnter, float length)
    {
        // 이동 중이 아닐 때만 판정을 받아 목표를 확정한다
        if (!_moving)
        {
            float maxPull = Mathf.Max(0f, length - _minDistance);
            float desired = occluded ? Mathf.Min(occluderEnter + _margin, maxPull) : 0f;

            if (Mathf.Abs(desired - _target) > RetargetThreshold)
            {
                _target = desired;
                _moving = true;
            }
        }

        if (!_moving) return;

        // 슬로우나 히트스톱 중에도 같은 속도로 움직이게 실제 시간을 쓴다
        float time = _target > _amount ? _inTime : _outTime;
        _amount = Mathf.SmoothDamp(_amount, _target, ref _velocity, time, Mathf.Infinity, Time.unscaledDeltaTime);

        if (Mathf.Abs(_amount - _target) > ArriveThreshold) return;

        // 도착: 다음 프레임에 다시 판정한다
        _amount = _target;
        _velocity = 0f;
        _moving = false;
    }
}
