using UnityEngine;

namespace UI
{
    // 일시정지 메뉴가 열릴 때, 지금 조작 중인 캐릭터의 영상만 보여 준다.
    // _characterVideos[i]는 파티 i번 캐릭터의 영상 오브젝트다 (PartyManager의 Member Components 순서와 같다).
    // 영상 재생은 각 오브젝트의 PauseCharacterVideoPlayer가 하고, 이 클래스는 어느 것을 켤지만 정한다.
    public class PauseCharacterVideoSelector : MonoBehaviour
    {
        [Tooltip("파티 번호 순서대로 캐릭터 영상 오브젝트를 넣는다 (0 = 첫 번째 캐릭터).")]
        [SerializeField] private GameObject[] _characterVideos;

        [Tooltip("파티 번호를 알 수 없을 때(파티 매니저가 없거나 아직 시작 전) 보여 줄 영상 번호.")]
        [SerializeField, Min(0)] private int _fallbackIndex;

        private PartyManager _party;

        private void OnEnable()
        {
            Apply();
        }

        private void Apply()
        {
            if (_characterVideos == null || _characterVideos.Length == 0)
            {
                return;
            }

            if (_party == null)
            {
                _party = FindFirstObjectByType<PartyManager>();
            }

            int index = _party != null ? _party.CurrentIndex : -1;

            if (index < 0 || index >= _characterVideos.Length)
            {
                index = Mathf.Clamp(_fallbackIndex, 0, _characterVideos.Length - 1);
            }

            for (int i = 0; i < _characterVideos.Length; i++)
            {
                if (_characterVideos[i] != null)
                {
                    _characterVideos[i].SetActive(i == index);
                }
            }
        }
    }
}
