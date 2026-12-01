using UnityEngine;

// 호 대시(ArcDash)처럼 모터가 경로 이동을 하는 동안만 지정한 오브젝트를 켜 둔다 (잔상, 속도선, 바람 이펙트 등).
// 이동이 시작되면 켜고, 끝나거나 중간에 끊기면 끈다. 스킬 에셋은 건드리지 않고 캐릭터 프리팹에서 오브젝트만 연결하면 된다.
// 켜질 때는 지정한 오브젝트를 모두 꺼진 상태로 맞춘다 (경로 이동 중이면 켠 상태).
public class PlayerADashObjects : MonoBehaviour
{
    [Header("References")]
    [Tooltip("경로 이동의 시작과 끝을 알려주는 모터")]
    [SerializeField] private PlayerAMotor _motor;

    [Header("Objects")]
    [Tooltip("경로 이동(호 대시)을 하는 동안만 켜 둘 오브젝트들. 평소에는 꺼진 상태가 된다")]
    [SerializeField] private GameObject[] _objects;

    private void Awake()
    {
        if (_motor == null)
        {
            Debug.LogError("PlayerADashObjects에 PlayerAMotor를 연결해주세요.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        _motor.PathMoveStarted += Show;
        _motor.PathMoveEnded += Hide;

        SetObjectsActive(_motor.IsPathMoving);
    }

    private void OnDisable()
    {
        if (_motor == null)
            return;

        _motor.PathMoveStarted -= Show;
        _motor.PathMoveEnded -= Hide;

        SetObjectsActive(false);
    }

    private void Show()
    {
        SetObjectsActive(true);
    }

    private void Hide()
    {
        SetObjectsActive(false);
    }

    private void SetObjectsActive(bool active)
    {
        if (_objects == null)
            return;

        for (int i = 0; i < _objects.Length; i++)
        {
            if (_objects[i] != null)
                _objects[i].SetActive(active);
        }
    }
}
