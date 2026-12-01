using UnityEngine;

// 애니메이션이 적용된 뒤 몸에 작은 흔들림을 얹어 통통 튀고 귀여운 느낌을 낸다.
// 골반을 좌우로 씰룩이고(상체와 다리 방향은 되돌려 골반만 움직인다), 상체를 위아래로 살짝 통통 튀기고, 고개를 좌우로 까딱인다.
// 원본 애니메이션 클립은 건드리지 않는다. 값을 0으로 두면 그 흔들림은 꺼진다.
[RequireComponent(typeof(Animator))]
public class PlayerACuteMotion : MonoBehaviour
{
    [Header("Hip Sway")]
    // 골반이 좌우로 씰룩이는 각도(도)
    [SerializeField, Range(0f, 15f)] private float _hipSwayAngle = 5f;
    // 1초에 씰룩이는 횟수
    [SerializeField, Min(0f)] private float _hipSwaySpeed = 1.6f;

    [Header("Bounce")]
    // 상체가 위아래로 통통 튀는 높이(m)
    [SerializeField, Range(0f, 0.05f)] private float _bounceHeight = 0.012f;
    // 1초에 튀는 횟수
    [SerializeField, Min(0f)] private float _bounceSpeed = 3.2f;

    [Header("Head Tilt")]
    // 고개를 좌우로 까딱이는 각도(도)
    [SerializeField, Range(0f, 15f)] private float _headTiltAngle = 5f;
    // 1초에 까딱이는 횟수
    [SerializeField, Min(0f)] private float _headTiltSpeed = 0.8f;

    private const float TwoPi = Mathf.PI * 2f;

    private Animator _animator;
    private Transform _hips;
    private Transform _spine;
    private Transform _leftUpperLeg;
    private Transform _rightUpperLeg;
    private Transform _head;

    private void Awake()
    {
        _animator = GetComponent<Animator>();

        if (!_animator.isHuman)
        {
            Debug.LogWarning("PlayerACuteMotion은 Humanoid 아바타에서만 동작합니다.", this);
            enabled = false;
            return;
        }

        _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
        _spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
        _leftUpperLeg = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        _rightUpperLeg = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        _head = _animator.GetBoneTransform(HumanBodyBones.Head);

        if (_hips == null || _spine == null || _leftUpperLeg == null || _rightUpperLeg == null || _head == null)
        {
            Debug.LogWarning("PlayerACuteMotion: 골반, 허리, 허벅지, 머리 뼈를 찾지 못했습니다.", this);
            enabled = false;
        }
    }

    // 애니메이터가 이번 프레임 포즈를 쓴 뒤에 얹는다 (게임 시간 기준이라 슬로우 중에는 같이 느려진다)
    private void LateUpdate()
    {
        float time = Time.time;

        // 골반 씰룩: 골반만 돌리고 허리와 허벅지 방향은 되돌린다
        if (_hipSwayAngle > 0f)
        {
            Quaternion spineRotation = _spine.rotation;
            Quaternion leftLegRotation = _leftUpperLeg.rotation;
            Quaternion rightLegRotation = _rightUpperLeg.rotation;

            float sway = Mathf.Sin(time * _hipSwaySpeed * TwoPi) * _hipSwayAngle;
            _hips.rotation = Quaternion.AngleAxis(sway, transform.forward) * _hips.rotation;

            _spine.rotation = spineRotation;
            _leftUpperLeg.rotation = leftLegRotation;
            _rightUpperLeg.rotation = rightLegRotation;
        }

        // 통통 튀기: 아래로는 내려가지 않고 위로만 튄다. 허리부터 위쪽만 움직여서 다리와 발은 흔들리지 않는다
        if (_bounceHeight > 0f)
        {
            float bounce = Mathf.Abs(Mathf.Sin(time * _bounceSpeed * Mathf.PI)) * _bounceHeight;
            _spine.position += transform.up * bounce;
        }

        // 고개 까딱
        if (_headTiltAngle > 0f)
        {
            float tilt = Mathf.Sin(time * _headTiltSpeed * TwoPi) * _headTiltAngle;
            _head.rotation = Quaternion.AngleAxis(tilt, transform.forward) * _head.rotation;
        }
    }
}
