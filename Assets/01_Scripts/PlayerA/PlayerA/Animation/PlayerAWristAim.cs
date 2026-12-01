using UnityEngine;

// 총을 든 양 손목을 조준점 쪽으로 비튼다. 총구가 향하는 방향과 조준점 방향의 차이만큼 손목 본을 돌린다 (팔꿈치와 어깨는 건드리지 않는다).
//
//   조준점:  스킬 중이면 스킬이 정한 조준점, 아니면 PlayerAAim.TryGetLookAimPoint (락온 타겟, 없으면 카메라 중앙). 락온을 풀거나 탄착 분산을 더하지 않는다
//   적용:    총이 보이는 동안 항상. 총이 숨겨지면(HideWeaponEffect 등) 부드럽게 원래 포즈로 돌아간다
//   한계:    손목이 꺾여 보이지 않게 최대 각도 안에서만 돌린다
//
// Animator가 포즈를 쓴 뒤(LateUpdate)에 본 회전을 덮어쓴다. 총 발사 방향은 PlayerAFire가 조준점으로 직접 정하므로 이 보정은 보이는 자세에만 영향을 준다.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Animator))]
public class PlayerAWristAim : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerAFire _fire;
    [SerializeField] private PlayerAAim _aim;
    [Tooltip("스킬 중 조준점을 읽기 위해 (비워 두면 스킬 조준점은 쓰지 않는다)")]
    [SerializeField] private PlayerASkill _skill;

    [Header("Wrist")]
    [Tooltip("전체 적용 세기. 0이면 끈 것과 같고, 1이면 한계 각도 안에서 총구가 조준점을 정확히 향한다")]
    [SerializeField, Range(0f, 1f)] private float _weight = 1f;
    [Tooltip("손목을 원래 포즈에서 최대 몇 도까지 비틀지")]
    [SerializeField, Range(0f, 90f)] private float _maxAngle = 35f;
    [Tooltip("조준점을 따라가는 부드러움(초). 0이면 즉시")]
    [SerializeField, Min(0f)] private float _smoothTime = 0.06f;
    [Tooltip("총 모델(총구의 부모) 기준으로 총열이 향하는 축. 이 프로젝트의 총은 로컬 +Y(초록 화살표)가 총열 방향이다")]
    [SerializeField] private Vector3 _barrelAxis = Vector3.up;

    [Header("Debug")]
    [SerializeField] private bool _drawDebug;

    private sealed class Wrist
    {
        public Transform Bone;
        public Transform Muzzle;
        public Transform Gun;
        public Renderer[] Renderers;
        public Quaternion Applied = Quaternion.identity;
        public Quaternion LastWritten = Quaternion.identity;
        public bool Written;
    }

    private Animator _animator;
    private Wrist[] _wrists;

    private void Awake()
    {
        _animator = GetComponent<Animator>();

        if (_fire == null || _aim == null)
        {
            Debug.LogError("PlayerAWristAim에 PlayerAFire, PlayerAAim을 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (!_animator.isHuman)
        {
            Debug.LogError("PlayerAWristAim은 Humanoid 아바타가 필요합니다 (손 본을 찾지 못합니다).", this);
            enabled = false;
            return;
        }

        _wrists = new[]
        {
            CreateWrist(0, HumanBodyBones.LeftHand),
            CreateWrist(1, HumanBodyBones.RightHand)
        };
    }

    private Wrist CreateWrist(int muzzleIndex, HumanBodyBones handBone)
    {
        Transform muzzle = _fire.GetFirePoint(muzzleIndex);
        Transform bone = _animator.GetBoneTransform(handBone);

        if (muzzle == null || bone == null)
            return null;

        // 총 모델(총구의 부모)의 렌더러. 이게 모두 꺼져 있으면 총이 숨겨진 것으로 본다
        var renderers = new System.Collections.Generic.List<Renderer>();
        Transform gun = muzzle.parent;

        if (gun != null)
        {
            foreach (Renderer renderer in gun.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                    renderers.Add(renderer);
            }
        }

        return new Wrist { Bone = bone, Muzzle = muzzle, Gun = gun != null ? gun : muzzle, Renderers = renderers.ToArray() };
    }

    private void OnDisable()
    {
        // 꺼질 때 남은 보정을 풀어 둔다 (Animator가 다음 프레임에 덮어쓰지만 멈춰 있는 동안 남지 않게)
        if (_wrists == null)
            return;

        foreach (Wrist wrist in _wrists)
        {
            if (wrist != null)
                Release(wrist);
        }
    }

    private void LateUpdate()
    {
        bool hasAim = TryGetAimPoint(out Vector3 aimPoint);

        foreach (Wrist wrist in _wrists)
        {
            if (wrist != null)
                Apply(wrist, hasAim, aimPoint);
        }
    }

    private bool TryGetAimPoint(out Vector3 point)
    {
        if (_skill != null && _skill.TryGetSkillAim(out point, out _))
            return true;

        return _aim.TryGetLookAimPoint(out point);
    }

    private void Apply(Wrist wrist, bool hasAim, Vector3 aimPoint)
    {
        // Animator가 멈춰 있어(히트스톱 등) 포즈를 다시 쓰지 않았다면 지난번 보정이 그대로 남아 있다. 먼저 풀어서 보정이 쌓이지 않게 한다
        Release(wrist);

        Quaternion desired = Quaternion.identity;

        if (hasAim && _weight > 0f && IsGunVisible(wrist))
        {
            Vector3 toAim = aimPoint - wrist.Muzzle.position;

            // 조준점이 총구에 너무 가까우면 방향이 불안정해서 보정하지 않는다
            if (toAim.sqrMagnitude > 0.25f)
            {
                Vector3 barrel = wrist.Gun.TransformDirection(_barrelAxis);
                Quaternion full = Quaternion.FromToRotation(barrel, toAim.normalized);

                desired = Quaternion.Slerp(
                    Quaternion.identity,
                    Quaternion.RotateTowards(Quaternion.identity, full, _maxAngle),
                    _weight);

                if (_drawDebug)
                {
                    Debug.DrawRay(wrist.Muzzle.position, barrel * 2f, Color.cyan);
                    Debug.DrawLine(wrist.Muzzle.position, aimPoint, Color.magenta);
                }
            }
        }

        float t = _smoothTime > 0f ? 1f - Mathf.Exp(-Time.deltaTime / _smoothTime) : 1f;
        wrist.Applied = Quaternion.Slerp(wrist.Applied, desired, t);

        // 보정이 거의 없으면 본을 건드리지 않는다
        if (Quaternion.Angle(wrist.Applied, Quaternion.identity) < 0.01f)
        {
            wrist.Written = false;
            return;
        }

        wrist.Bone.rotation = wrist.Applied * wrist.Bone.rotation;
        wrist.LastWritten = wrist.Bone.rotation;
        wrist.Written = true;
    }

    // 지난 프레임에 쓴 보정이 아직 본에 남아 있으면(Animator가 다시 쓰지 않았으면) 되돌린다
    private static void Release(Wrist wrist)
    {
        if (!wrist.Written || wrist.Bone == null)
            return;

        if (Quaternion.Angle(wrist.Bone.rotation, wrist.LastWritten) < 0.01f)
            wrist.Bone.rotation = Quaternion.Inverse(wrist.Applied) * wrist.Bone.rotation;

        wrist.Written = false;
    }

    // 총 모델 렌더러가 하나라도 켜져 있으면 보이는 것. 렌더러를 찾지 못했으면 보이는 것으로 본다
    private static bool IsGunVisible(Wrist wrist)
    {
        if (wrist.Renderers.Length == 0)
            return true;

        foreach (Renderer renderer in wrist.Renderers)
        {
            if (renderer != null && renderer.enabled)
                return true;
        }

        return false;
    }
}
