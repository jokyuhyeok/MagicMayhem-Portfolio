using UnityEngine;
using UnityEngine.Serialization;

// Animator가 있는 오브젝트(Model)에 붙인다.
// OnAnimatorMove를 구현하면 Unity가 루트모션을 직접 적용하지 않는다.
// Animator 평가가 끝난 이 시점에 이동량을 PlayerAMotor로 바로 넘긴다.
// 실제로 적용할지는 PlayerAMove.IsRootMotionActive(공격 중)가 결정한다.
[RequireComponent(typeof(Animator))]
public class PlayerARootMotion : MonoBehaviour
{
    [FormerlySerializedAs("movement")]
    [SerializeField]
    private PlayerAMotor _motor;

    private Animator _animator;

    private void Awake()
    {
        _animator = GetComponent<Animator>();

        // Apply Root Motion이 꺼져 있으면 Unity가 루트모션을 계산하지 않아 OnAnimatorMove가 값을 받지 못한다.
        // OnAnimatorMove를 구현했으므로 켜도 Unity가 직접 이동시키지 않고, 적용은 PlayerAMotor가 한다.
        _animator.applyRootMotion = true;

        if (_motor == null)
            Debug.LogWarning("PlayerARootMotion에 PlayerAMotor가 없어 루트모션 이동은 적용되지 않습니다.", this);
    }

    private void OnAnimatorMove()
    {
        if (_motor != null)
            _motor.ApplyRootMotion(_animator.deltaPosition);
    }
}
