using UnityEngine;

// 애니메이션이 적용된 뒤 골반 뼈만 앞뒤로 기울여 자세를 보정한다 (후방경사 교정 등).
// 골반을 돌린 뒤 허리와 양쪽 허벅지의 방향은 원래대로 되돌려서, 상체와 다리는 그대로 두고 골반 각도만 바뀐다.
// 덧입히는 자세 레이어(FemininePose)는 골반 뼈를 돌릴 수 없어서 따로 둔다.
[RequireComponent(typeof(Animator))]
public class PlayerAPelvisTilt : MonoBehaviour
{
    // 골반을 앞으로 기울이는 각도(도). +면 전방경사(허리 곡선이 생기고 엉덩이가 뒤로), -면 후방경사
    [SerializeField, Range(-20f, 20f)] private float _tiltAngle = 8f;

    private Animator _animator;
    private Transform _hips;
    private Transform _spine;
    private Transform _leftUpperLeg;
    private Transform _rightUpperLeg;

    private void Awake()
    {
        _animator = GetComponent<Animator>();

        if (!_animator.isHuman)
        {
            Debug.LogWarning("PlayerAPelvisTilt는 Humanoid 아바타에서만 동작합니다.", this);
            enabled = false;
            return;
        }

        _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
        _spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
        _leftUpperLeg = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        _rightUpperLeg = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);

        if (_hips == null || _spine == null || _leftUpperLeg == null || _rightUpperLeg == null)
        {
            Debug.LogWarning("PlayerAPelvisTilt: 골반, 허리, 허벅지 뼈를 찾지 못했습니다.", this);
            enabled = false;
        }
    }

    // 애니메이터가 이번 프레임 포즈를 쓴 뒤에 보정한다
    private void LateUpdate()
    {
        if (Mathf.Approximately(_tiltAngle, 0f))
            return;

        Quaternion spineRotation = _spine.rotation;
        Quaternion leftLegRotation = _leftUpperLeg.rotation;
        Quaternion rightLegRotation = _rightUpperLeg.rotation;

        // 캐릭터의 오른쪽 축을 기준으로 돌린다: +면 골반 위쪽이 앞으로 넘어간다
        _hips.rotation = Quaternion.AngleAxis(_tiltAngle, transform.right) * _hips.rotation;

        _spine.rotation = spineRotation;
        _leftUpperLeg.rotation = leftLegRotation;
        _rightUpperLeg.rotation = rightLegRotation;
    }
}
