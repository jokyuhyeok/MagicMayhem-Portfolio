using UnityEngine;

// 조작 중인 캐릭터의 카메라만 켜 둔다.
// A, B 패키지의 메인 카메라는 둘 다 모든 Cinemachine 카메라를 따라가므로 같은 화면을 매 프레임 두 번 그리고 있었다.
// Camera 컴포넌트만 끄므로 CinemachineBrain(위치 갱신)과 AudioListener는 그대로 동작한다.
// PartyManager.Start에서 시작 캐릭터가 정해진 뒤에 적용해야 해서 실행 순서를 뒤로 둔다
[DefaultExecutionOrder(100)]
public class PartyCameraSwitcher : MonoBehaviour
{
    [SerializeField] private PartyManager _party;
    // PartyManager의 Member Components와 같은 순서로 연결한다 (0 = A, 1 = B)
    [SerializeField] private Camera[] _cameras;

    private void OnEnable()
    {
        if (_party != null) _party.Switched += OnSwitched;
    }

    private void OnDisable()
    {
        if (_party != null) _party.Switched -= OnSwitched;
    }

    private void Start() => Apply();

    private void OnSwitched(IPartyMember previous, IPartyMember next) => Apply();

    private void Apply()
    {
        // 연결이 빠진 캐릭터로 바뀌면 화면이 꺼지지 않게 아무것도 끄지 않는다
        int current = _party != null ? _party.CurrentIndex : -1;
        if (current < 0 || current >= _cameras.Length || _cameras[current] == null) return;

        for (int i = 0; i < _cameras.Length; i++)
            if (_cameras[i] != null) _cameras[i].enabled = i == current;
    }
}
