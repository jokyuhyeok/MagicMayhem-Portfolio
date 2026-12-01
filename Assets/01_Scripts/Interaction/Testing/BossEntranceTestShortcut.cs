using UnityEngine;
using UnityEngine.InputSystem;

// 보스 등장 테스트 씬 전용. 키를 누르면 조작 중인 캐릭터를 결계 돔 바로 앞(돔을 바라보는 자리)으로 옮기고,
// 결계 상호작용 조건(엘리트 웨이브 클리어)을 강제로 만족시켜 바로 F로 돔을 열 수 있게 한다
public class BossEntranceTestShortcut : MonoBehaviour
{
    [SerializeField] private Key _key = Key.F8;
    [SerializeField] private BossBarrierGate _gate;
    // 위치 기준이 되는 돔. 비워 두면 결계 게이트의 부모에서 찾는다
    [SerializeField] private BossBarrierDome _dome;
    [SerializeField] private PartyManager _party;
    // 돔 중심에서 본 방향(월드 기준 각도, 0 = +Z 북쪽, 시계 방향). 225 = 광장 남서쪽 입구
    [SerializeField] private float _bearing = 225f;
    // 막는 구 표면에서 바깥으로 떨어질 거리(m)
    [SerializeField, Min(0.5f)] private float _gap = 2f;
    // 이동한 뒤 카메라의 위아래 각도(도, 아래를 볼 때 +)
    [SerializeField] private float _pitch = 8f;

    private void Awake()
    {
        if (_gate == null)
            _gate = FindFirstObjectByType<BossBarrierGate>();

        if (_dome == null && _gate != null)
            _dome = _gate.GetComponentInParent<BossBarrierDome>();

        if (_party == null)
            _party = FindFirstObjectByType<PartyManager>();
    }

    private void Update()
    {
        if (GamePause.IsPaused || Keyboard.current == null || !Keyboard.current[_key].wasPressedThisFrame)
            return;

        if (_gate != null)
            _gate.ForceUnlock();

        IPartyMember member = _party != null ? _party.Current : null;

        if (member == null || _dome == null)
            return;

        Vector3 center = _dome.transform.position;
        Vector3 outward = Quaternion.Euler(0f, _bearing, 0f) * Vector3.forward;
        Vector3 position = center + outward * (BlockerRadius() + _gap);

        if (Physics.Raycast(position + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;

        float yaw = Quaternion.LookRotation(-outward, Vector3.up).eulerAngles.y;
        member.PlaceAt(position, yaw);
        member.SetView(yaw, _pitch);
    }

    // 돔을 막는 구의 월드 반지름. 막는 구가 없으면 돔 크기의 절반
    private float BlockerRadius()
    {
        foreach (SphereCollider sphere in _dome.GetComponentsInChildren<SphereCollider>())
        {
            if (!sphere.isTrigger)
                return sphere.radius * sphere.transform.lossyScale.x;
        }

        return _dome.transform.lossyScale.x * 0.5f;
    }
}
