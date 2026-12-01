using UnityEngine;

// 이동(Locomotion) 중에 검집을 왼손에 붙여 흔들리지 않게 한다
// 검집은 골반 아래 본(phys_Sheath_01)에 붙어 있어 달릴 때 골반을 따라 위아래로 흔들린다.
// 이동 중에는 왼팔이 Arms 레이어로 고정되므로, 검집 본을 왼손 기준의 고정 위치·회전에 둔다 (손에 쥐고 있는 모양)
// Arms 레이어 가중치만큼만 적용해서 공격·스킬·회피 중에는 원래 애니메이션 그대로 두고, 켜고 끌 때는 부드럽게 옮긴다
// Animator가 포즈를 쓴 뒤(LateUpdate)에 본 위치를 덮어쓴다
//
// 달릴 때는 왼손도 붙잡아 둔다: 팔 곡선을 고정해도 K_Run의 상체가 비틀리면 손과 검집이 같이 휘둘린다.
// 어깨와 팔꿈치를 돌려 왼손을 가슴 위치·캐릭터 방향 기준의 정해 둔 자리에 둔다 (몸의 위아래 움직임은 따라가고, 상체 비틀림에는 흔들리지 않는다)
[DefaultExecutionOrder(100)]
public class PlayerBSheathHold : MonoBehaviour
{
    [Header("References")]
    [Tooltip("B 애니메이터 (Humanoid)")]
    [SerializeField] private Animator _animator;
    [Tooltip("검집 뿌리 본 (phys_Sheath_01). 아래 02·끝 본은 따라온다")]
    [SerializeField] private Transform _sheath;
    [Tooltip("팔 레이어 이름 (PlayerBController). 이 레이어의 가중치만큼 검집을 손에 붙인다")]
    [SerializeField] private string _layerName = "Arms";

    [Header("Hold")]
    [Tooltip("왼손 기준 검집 본의 위치")]
    [SerializeField] private Vector3 _localPosition;
    [Tooltip("왼손 기준 검집 본의 회전(도)")]
    [SerializeField] private Vector3 _localEuler;

    [Header("Stabilize")]
    [Tooltip("달릴 때 왼손을 아래 자리에 붙잡는 정도 (0 = 끔, 1 = 흔들림 없이)")]
    [SerializeField, Range(0f, 1f)] private float _handStabilize = 1f;
    [Tooltip("달릴 때 가슴에서 왼손까지(m). 캐릭터가 보는 방향 기준. 기본값은 달리기 동작의 평균 자리")]
    [SerializeField] private Vector3 _runHandOffset = new Vector3(-0.179f, -0.151f, 0.068f);
    [Tooltip("달릴 때 캐릭터 기준 왼손 회전(도). 기본값은 달리기 동작의 평균 회전")]
    [SerializeField] private Vector3 _runHandEuler = new Vector3(7.1f, 264.1f, 195f);

    private static readonly int s_speedHash = Animator.StringToHash("Speed");

    private Transform _upperArm;
    private Transform _lowerArm;
    private Transform _hand;
    private Transform _chest;
    private int _layerIndex = -1;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_animator == null) _animator = GetComponent<Animator>();

        if (_animator == null || _sheath == null)
        {
            Debug.LogError("PlayerBSheathHold에 Animator와 검집 본(phys_Sheath_01)을 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (!_animator.isHuman)
        {
            Debug.LogError("PlayerBSheathHold는 Humanoid 아바타가 필요합니다 (왼손 본을 찾지 못합니다).", this);
            enabled = false;
            return;
        }

        _upperArm = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        _lowerArm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        _hand = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
        _chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
        if (_chest == null) _chest = _animator.GetBoneTransform(HumanBodyBones.Spine);
        _layerIndex = _animator.GetLayerIndex(_layerName);

        if (_hand == null || _layerIndex < 0)
        {
            Debug.LogError($"PlayerBSheathHold: 왼손 본 또는 '{_layerName}' 레이어를 찾지 못했습니다.", this);
            enabled = false;
        }
    }

    private void LateUpdate()
    {
        float weight = _animator.GetLayerWeight(_layerIndex);

        if (weight <= 0f) return;

        // 서 있을 때는 그대로 두고 달리는 만큼(Speed)만 손을 붙잡는다. 검집은 붙잡은 손을 따라간다
        StabilizeHand(_handStabilize * weight * Mathf.Clamp01(_animator.GetFloat(s_speedHash)));

        Vector3 heldPosition = _hand.TransformPoint(_localPosition);
        Quaternion heldRotation = _hand.rotation * Quaternion.Euler(_localEuler);

        _sheath.SetPositionAndRotation(
            Vector3.Lerp(_sheath.position, heldPosition, weight),
            Quaternion.Slerp(_sheath.rotation, heldRotation, weight));
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    // weight만큼 왼손을 달릴 때의 정해 둔 자리와 회전으로 옮긴다
    private void StabilizeHand(float weight)
    {
        if (weight <= 0f) return;

        Quaternion facing = transform.rotation;
        Vector3 target = Vector3.Lerp(_hand.position, _chest.position + facing * _runHandOffset, weight);
        Quaternion targetRotation = Quaternion.Slerp(_hand.rotation, facing * Quaternion.Euler(_runHandEuler), weight);

        MoveHandTo(target);
        _hand.rotation = targetRotation;
    }

    // 두 관절 IK: 팔꿈치를 굽히거나 펴서 어깨~손 거리를 맞춘 뒤, 위팔을 돌려 손을 target에 놓는다
    private void MoveHandTo(Vector3 target)
    {
        Vector3 shoulder = _upperArm.position;
        Vector3 toShoulder = shoulder - _lowerArm.position;
        Vector3 toHand = _hand.position - _lowerArm.position;
        Vector3 bendAxis = Vector3.Cross(toShoulder, toHand);

        // 팔이 완전히 펴져 굽힐 방향을 알 수 없으면 이번 프레임은 위팔만 돌린다
        if (bendAxis.sqrMagnitude > 0.000001f)
        {
            float upper = toShoulder.magnitude;
            float lower = toHand.magnitude;
            float distance = Mathf.Clamp(Vector3.Distance(shoulder, target), Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
            float cosine = (upper * upper + lower * lower - distance * distance) / (2f * upper * lower);
            float wanted = Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
            float current = Vector3.Angle(toShoulder, toHand);

            _lowerArm.rotation = Quaternion.AngleAxis(wanted - current, bendAxis.normalized) * _lowerArm.rotation;
        }

        _upperArm.rotation = Quaternion.FromToRotation(_hand.position - shoulder, target - shoulder) * _upperArm.rotation;
    }
}
