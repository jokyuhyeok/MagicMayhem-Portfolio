using UnityEngine;

// 생성되는 순간 회전을 월드 기준으로 세운다 (총구가 어느 방향을 보든 이펙트의 위쪽(+Y)이 하늘을 향한다).
// 총구에서 하늘로 쏘는 레이저 VFX처럼, 총구 위치만 쓰고 방향은 위로 고정하고 싶은 이펙트에 붙인다.
public class VfxWorldUpright : MonoBehaviour
{
    [Tooltip("켜면 월드 Y축 회전(방향)은 생성된 대로 두고 기울기만 편다. 끄면 회전을 완전히 초기화한다.")]
    [SerializeField] private bool _keepYaw;

    private void Awake()
    {
        transform.rotation = _keepYaw ? Quaternion.Euler(0f, transform.eulerAngles.y, 0f) : Quaternion.identity;
    }
}
