using UnityEngine;

namespace UI.Skill
{
    // 스킬 강화 창 테스트용. Inspector 체크로 층 해금을 흉내 냄. 창 열고 닫기는 SkillWindowToggle이 맡음
    // 엘리트 보상(EliteSkillReward)이 실제 해금을 맡으므로 흐름이 확인되면 이 컴포넌트는 지움
    public class SkillWindowTest : MonoBehaviour
    {
        [SerializeField] private SkillWindowView _view;

        [Header("Scenario")]
        [SerializeField] private bool[] _unlockedFloors = new bool[SkillTreeState.FloorCount]; // 1층, 2층, 3층
        [Tooltip("표시용. A/B 공용 강화 재화의 현재 잔액")]
        [SerializeField] private int _enhanceCount;

        private bool _started;

        private void Start()
        {
            _view.CurrencyChanged += ShowCount;
            UnlockCheckedFloors();
            ShowCount(_view.Currency);
            _started = true;
        }

        private void OnDestroy()
        {
            if (_view != null)
            {
                _view.CurrencyChanged -= ShowCount;
            }
        }

        // 플레이 중에 Inspector에서 층 체크를 바꾸면 실제 게임에서 외부가 부르는 UnlockFloor를 똑같이 호출함
        // shortcut: 체크를 해제해도 다시 잠기지 않음(잠그는 기능이 없음), 필요하면 SkillTreeState에 LockFloor를 추가할 것
        private void OnValidate()
        {
            if (_started)
            {
                UnlockCheckedFloors();
            }
        }

        // 이미 열린 층은 UnlockFloor가 무시하므로 체크된 모든 층에 불러도 됨
        private void UnlockCheckedFloors()
        {
            for (int i = 0; i < _unlockedFloors.Length && i < SkillTreeState.FloorCount; i++)
            {
                if (_unlockedFloors[i])
                {
                    _view.UnlockFloor(i);
                }
            }
        }

        private void ShowCount(int count)
        {
            _enhanceCount = count;
        }
    }
}
