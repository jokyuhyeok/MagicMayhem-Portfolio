using UnityEngine;

// 락온 중인 타겟의 조준 위치에 표시를 띄운다. 마커를 연결하지 않으면 임시 구체를 만들어 쓰므로
// 우선 동작 확인용이고, 나중에 원하는 프리팹이나 UI로 바꿔 끼우면 된다.
[DefaultExecutionOrder(1000)]
public class PlayerATargetMarker : MonoBehaviour
{
    [SerializeField] private PlayerATarget _target;
    [Tooltip("락온 중에만 켜지는 오브젝트. 비워 두면 임시 구체를 만든다")]
    [SerializeField] private GameObject _marker;
    [SerializeField, Min(0.01f)] private float _fallbackSize = 0.3f;

    private void Awake()
    {
        if (_target == null)
        {
            Debug.LogError("PlayerATargetMarker에 PlayerATarget을 연결해주세요.", this);
            enabled = false;
            return;
        }

        if (_marker == null)
            _marker = CreateFallbackMarker();

        _marker.SetActive(false);
    }

    private void LateUpdate()
    {
        bool show = _target.HasTarget;

        if (_marker.activeSelf != show)
            _marker.SetActive(show);

        if (show)
            _marker.transform.position = _target.CurrentAimPosition;
    }

    private void OnDisable()
    {
        if (_marker != null)
            _marker.SetActive(false);
    }

    private GameObject CreateFallbackMarker()
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "TargetMarker (임시)";
        sphere.transform.localScale = Vector3.one * _fallbackSize;

        // 락온 표시가 충돌에 끼어들지 않게 한다
        Destroy(sphere.GetComponent<Collider>());

        return sphere;
    }
}
