using UnityEngine;

// 회피(Dodge 행동)하는 동안만 지정한 오브젝트를 켜 둔다 (잔상 등). A의 PlayerADashObjects와 같은 역할
// A는 모터의 경로 이동으로 켜고 끄지만, B의 회피는 행동이라 ActionOwner.CurrentAction으로 본다
// 잔상은 A의 PlayerAAfterimage를 그대로 쓴다 (VFX_PlayerBDodgeAfterimage: 불꽃 주황, 번개 없이 불티만, 칼 포함)
// 꺼질 때 이미 남긴 잔상은 A의 AfterimageGhostPool이 끝까지 사라지게 한다
public class PlayerBDodgeObjects : MonoBehaviour
{
    [Tooltip("지금 행동을 알려 준다. 비어 있으면 같은 오브젝트에서 찾는다")]
    [SerializeField] private PlayerBActionOwner _actionOwner;

    [Tooltip("회피하는 동안만 켜 둘 오브젝트들. 평소에는 꺼진 상태가 된다")]
    [SerializeField] private GameObject[] _objects;

    private bool _shown;

    private void Awake()
    {
        if (_actionOwner == null) _actionOwner = GetComponent<PlayerBActionOwner>();

        if (_actionOwner == null)
        {
            Debug.LogError("PlayerBDodgeObjects에 PlayerBActionOwner를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        _shown = false;
        SetObjectsActive(false);
    }

    private void OnDisable()
    {
        SetObjectsActive(false);
    }

    private void Update()
    {
        bool dodging = _actionOwner.CurrentAction == PlayerBActionType.Dodge;

        if (dodging == _shown) return;

        _shown = dodging;
        SetObjectsActive(dodging);
    }

    private void SetObjectsActive(bool active)
    {
        if (_objects == null) return;

        for (int i = 0; i < _objects.Length; i++)
        {
            if (_objects[i] != null) _objects[i].SetActive(active);
        }
    }
}
