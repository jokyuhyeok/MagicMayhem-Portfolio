using UnityEngine;

// 고정 중인 적의 몸 중앙(AimPosition)에 표식을 띄운다 (A의 PlayerATargetMarker와 같은 방식)
// 표식 프리팹(Assets/02_Prefabs/PlayerB/PlayerB_LockOnMarker)을 시작할 때 하나 만들어 두고 켜고 끈다
// 프리팹 재질은 항상 위에 그리는 셰이더(PlayerB/LockOnMarker)라서 적 몸·벽에 가려지지 않는다
// 프리팹을 비우면 임시 구체를 만든다 (이때는 몸에 가려질 수 있다)
[DefaultExecutionOrder(1000)] // 적과 카메라가 이번 프레임 위치를 정한 뒤에 옮긴다
public class PlayerBLockOnMarker : MonoBehaviour
{
    [SerializeField] private PlayerBLockOn _lockOn;
    [Tooltip("표식 프리팹. 크기·색은 프리팹과 재질에서 조정한다. 비우면 임시 구체")]
    [SerializeField] private GameObject _markerPrefab;
    [SerializeField, Min(0.01f)] private float _fallbackSize = 0.3f; // 임시 구체 지름(m)

    private GameObject _marker; // 씬에 만든 표식 (Play 중 Hierarchy 맨 아래)

    // --------------------- Unity 함수 -------------------------------------------------

    private void Awake()
    {
        if (_lockOn == null) _lockOn = GetComponent<PlayerBLockOn>();

        if (_lockOn == null)
        {
            Debug.LogError("PlayerBLockOnMarker에 PlayerBLockOn을 연결해주세요.", this);
            enabled = false;
            return;
        }

        _marker = _markerPrefab != null ? Instantiate(_markerPrefab) : CreateFallbackMarker();
        _marker.name = "PlayerB_LockOnMarker (Play 중 생성)";
        _marker.SetActive(false);
    }

    private void LateUpdate()
    {
        bool show = _lockOn.HasTarget;

        if (_marker.activeSelf != show) _marker.SetActive(show);

        if (show) _marker.transform.position = _lockOn.Current.AimPosition;
    }

    private void OnDisable()
    {
        if (_marker != null) _marker.SetActive(false);
    }

    private void OnDestroy()
    {
        if (_marker != null) Destroy(_marker);
    }

    // --------------------- 내부 처리 ---------------------------------------------------

    private GameObject CreateFallbackMarker()
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.transform.localScale = Vector3.one * _fallbackSize;

        // 표식이 칼 판정·벽 검사에 잡히지 않게 콜라이더를 바로 없앤다
        DestroyImmediate(sphere.GetComponent<Collider>());

        return sphere;
    }
}
