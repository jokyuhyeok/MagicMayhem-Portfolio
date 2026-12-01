using UnityEngine;
using UnityEngine.InputSystem;

namespace UI.Skill
{
    // 스킬 창 열고 닫기. K 키나 보상 흐름(Open)으로 열고, 열려 있는 동안 커서를 풀고 캐릭터 조작을 막음
    public class SkillWindowToggle : MonoBehaviour
    {
        [SerializeField] private GameObject _window;
        [SerializeField] private MonoBehaviour _partySource; // IRevivableParty

        private CanvasGroup _group;
        private SkillWindowView _view;
        [SerializeField] private TMPro.TMP_Text _rewardHint;

        public bool IsOpen { get; private set; }
        public event System.Action<bool> ToggledByPlayer;

        // 영상 로딩이 첫 K 입력 프레임에 몰리지 않도록 미리 활성화하고, 이후엔 SetActive 대신 CanvasGroup으로 보이기만 토글함
        // Awake에서 켜야 다른 컴포넌트가 Start에서 층을 해금하기 전에 SkillWindowView.Awake가 먼저 돎
        // 배경 영상은 창이 보이는 동안에만 재생한다 (SetVisible)
        private void Awake()
        {
            if (!_window.TryGetComponent(out _group))
            {
                _group = _window.AddComponent<CanvasGroup>();
            }

            _view = _window.GetComponentInChildren<SkillWindowView>(true);
            SetVisible(false);
            if (_rewardHint) _rewardHint.gameObject.SetActive(false);
            _window.SetActive(true);
            // 창을 켠 직후 영상이 스스로 재생을 시작했을 수 있으므로 숨긴 상태에 맞춰 멈춤
            _view?.SetVideosPlaying(false);
        }

        private void Update()
        {
            if (GamePause.IsPaused || Keyboard.current == null)
            {
                return;
            }

            // 열려 있을 때 ESC로도 닫음. 같은 프레임에 일시정지 메뉴가 이어서 열리지 않도록 ESC를 소비함
            if (IsOpen && Keyboard.current.escapeKey.wasPressedThisFrame && GamePause.EscConsumedFrame != Time.frameCount)
            {
                GamePause.ConsumeEsc();
                ToggleFromInput();
                return;
            }

            if (!Keyboard.current.kKey.wasPressedThisFrame)
            {
                return;
            }

            ToggleFromInput();
        }

        public void ToggleFromInput()
        {
            if (IsOpen)
            {
                Close();
            }
            else if (!PlayerTime.RewardPaused && !IsEndingInProgress)
            {
                Open();
            }
            else
            {
                return;
            }

            ToggledByPlayer?.Invoke(IsOpen);
        }

        public void Open()
        {
            if (IsOpen)
            {
                return;
            }

            IsOpen = true;
            SetVisible(true);
            CursorManager.Instance?.SetUiOpen(true);
            (_partySource as IRevivableParty)?.SetControlEnabled(false);
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            if (_rewardHint) _rewardHint.gameObject.SetActive(false);
            IsOpen = false;
            SetVisible(false);
            CursorManager.Instance?.SetUiOpen(false);

            // 창을 연 채 보스가 쓰러졌으면, 닫아도 연출 중에는 조작을 돌려주지 않는다
            if (!IsEndingInProgress)
            {
                (_partySource as IRevivableParty)?.SetControlEnabled(true);
            }
        }

        // 보스가 쓰러진 뒤 연출부터 엔딩이 끝날 때까지. 이 동안은 조작이 잠겨 있어야 한다
        private static bool IsEndingInProgress => BossDefeatSequence.IsPlaying || EndingView.IsShowing;

        private void SetVisible(bool visible)
        {
            _group.alpha = visible ? 1 : 0;
            _group.blocksRaycasts = visible;
            _group.interactable = visible;

            // 창이 아직 꺼져 있으면(Awake 첫 호출) 영상은 SkillWindowView가 준비만 해 둔다
            if (_view != null && _window.activeInHierarchy)
            {
                _view.SetVideosPlaying(visible);
            }
        }
    }
}
