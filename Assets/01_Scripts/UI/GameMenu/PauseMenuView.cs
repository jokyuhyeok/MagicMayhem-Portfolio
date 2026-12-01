using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 플레이 중 ESC → 게임 전체 일시정지 메뉴 (계속하기 / 설정 / 타이틀로 / 게임 종료)
// ESC를 한 번 더 누르면: 확인 팝업 → 닫기, 설정 창 → 닫기, 아무것도 없으면 → 계속하기
public class PauseMenuView : MonoBehaviour
{
    [SerializeField] private GameObject _root;
    [SerializeField] private Button _resumeButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private Button _titleButton;
    [SerializeField] private Button _quitButton;
    [SerializeField] private SettingsView _settings;
    [SerializeField] private ConfirmPopupView _confirm;
    [SerializeField] private string _titleScene = "Assets/00_Scenes/BuildScene/Title.unity";

    private bool _open;

    private void Awake()
    {
        if (_root == null || _root == gameObject)
        {
            // 자기 자신을 끄면 ESC를 받는 Update도 멈춘다. 메뉴 화면은 항상 켜져 있는 이 오브젝트의 자식이어야 한다
            Debug.LogError("[PauseMenuView] _root에는 메뉴 화면(자식 오브젝트)을 넣어야 합니다. 이 컴포넌트는 항상 켜져 있는 오브젝트에 둡니다.", this);
            enabled = false;
            return;
        }
        if (_resumeButton) _resumeButton.onClick.AddListener(Resume);
        if (_settingsButton) _settingsButton.onClick.AddListener(OpenSettings);
        if (_titleButton) _titleButton.onClick.AddListener(AskTitle);
        if (_quitButton) _quitButton.onClick.AddListener(AskQuit);
        foreach (var button in new[] { _resumeButton, _settingsButton, _titleButton, _quitButton })
            UI.Common.UIButtonJuice.AddTo(button);
        _root.SetActive(false);
    }

    private void OnDisable()
    {
        if (_open) Resume();
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;

        if (_open)
        {
            GamePause.ConsumeEsc();
            if (_confirm && _confirm.IsOpen) _confirm.Cancel();
            else if (_settings && _settings.IsOpen) _settings.Close();
            else Resume();
            return;
        }

        // 엔딩처럼 다른 쪽이 멈춘 상태이거나, 보상 창·스킬창이 떠 있으면 열지 않는다
        // 이번 프레임 ESC를 다른 창(스킬창 등)이 닫는 데 썼으면 이어서 열지 않는다
        if (!GamePause.CanPause || GamePause.EscConsumedFrame == Time.frameCount) return;
        GamePause.ConsumeEsc();
        Open();
    }

    public void Open()
    {
        if (_open || !GamePause.Pause()) return;
        _open = true;
        UI.Common.UIPanelTransition.Show(_root);
        if (_resumeButton) _resumeButton.Select();
    }

    public void Resume()
    {
        if (!_open) return;
        _open = false;
        if (_settings && _settings.IsOpen) _settings.Close();
        if (_confirm && _confirm.IsOpen) _confirm.Cancel();
        if (_root) UI.Common.UIPanelTransition.Hide(_root);
        GamePause.Resume();
    }

    private void OpenSettings()
    {
        if (_settings) _settings.Open();
    }

    private void AskTitle()
    {
        if (_confirm) _confirm.Show("타이틀로 돌아갈까요?\n마지막 체크포인트 이후 진행은 저장되지 않습니다.", GoTitle);
        else GoTitle();
    }

    private void GoTitle()
    {
        _open = false;
        GamePause.Resume();
        SceneLoader.Load(_titleScene);
    }

    private void AskQuit()
    {
        if (_confirm) _confirm.Show("게임을 종료할까요?", Quit);
        else Quit();
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
