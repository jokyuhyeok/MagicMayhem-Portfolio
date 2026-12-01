using UnityEngine;

// 애니메이션의 발 움직임(루트모션)을 PlayerBMotor에 넘긴다
// Animator가 있는 Model 오브젝트에 붙인다 (A의 PlayerARootMotion과 같은 방식)
//
// OnAnimatorMove가 있으면 Unity는 Model을 직접 움직이지 않는다
// 그래서 이번 프레임 이동량(deltaPosition)과 회전량(deltaRotation)을 Motor에 넘기고, 적용 여부·배율은 Motor가 정한다
[RequireComponent(typeof(Animator))]
public class PlayerBRootMotion : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerBMotor _motor; // 비어 있으면 부모에서 찾는다

    private Animator _animator;

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        _animator = GetComponent<Animator>();

        // Apply Root Motion이 꺼져 있으면 deltaPosition이 0이 된다
        // OnAnimatorMove가 있으므로 켜도 Unity가 직접 움직이지 않는다
        _animator.applyRootMotion = true;

        if (_motor == null) _motor = GetComponentInParent<PlayerBMotor>();

        if (_motor == null)
        {
            Debug.LogWarning("PlayerBRootMotion에 PlayerBMotor가 없어 루트모션 이동이 적용되지 않습니다.", this);
        }
    }

    // Animator가 이번 프레임 포즈를 계산한 직후 Unity가 부른다
    private void OnAnimatorMove()
    {
        if (_motor != null)
        {
            _motor.ApplyRootMotion(_animator.deltaPosition, _animator.deltaRotation);
        }
    }
}
