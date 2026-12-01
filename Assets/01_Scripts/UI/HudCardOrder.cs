using UnityEngine;

namespace UI
{
    // 교체 연출에서 올라오는(현재 조작) 캐릭터 칸을 대기 칸보다 앞에 그린다.
    // 교체 애니메이션 클립의 Animation Event가 호출하므로 Animator와 같은 오브젝트에 붙인다.
    public class HudCardOrder : MonoBehaviour
    {
        [SerializeField] private RectTransform _cardA;

        [SerializeField] private RectTransform _cardB;

        public void BringCardAToFront()
        {
            _cardA.SetAsLastSibling();
        }

        public void BringCardBToFront()
        {
            _cardB.SetAsLastSibling();
        }
    }
}
