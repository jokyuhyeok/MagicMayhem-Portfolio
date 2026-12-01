using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class StartMenuView : MonoBehaviour
{
    [SerializeField] private string _gameScene = "Assets/00_Scenes/BuildScene/IntegrationTest.unity";
    [SerializeField] private Button _newGameButton;
    [SerializeField] private Button _continueButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private Button _quitButton;
    [SerializeField] private TMP_Text _status;
    [SerializeField] private ConfirmPopupView _confirm; // 세이브가 있을 때 새 게임 확인. 비워 두면 확인 없이 시작
    [SerializeField] private SettingsView _settings;
    private bool _loading;

    private void Awake()
    {
        if (_newGameButton) _newGameButton.onClick.AddListener(NewGame);
        if (_continueButton) _continueButton.onClick.AddListener(ContinueGame);
        if (_settingsButton) _settingsButton.onClick.AddListener(OpenSettings);
        if (_quitButton) _quitButton.onClick.AddListener(Quit);
        foreach (var button in new[] { _newGameButton, _continueButton, _settingsButton, _quitButton })
            UI.Common.UIButtonJuice.AddTo(button);
    }

    private void OnEnable()
    {
        Time.timeScale = 1f;
        // 게임에서 돌아오면 CursorManager(DontDestroyOnLoad)가 남아 있다. 타이틀에서는 클릭해도 커서가 잠기지 않게 UI 열림으로 둔다
        CursorManager.Instance?.SetUiOpen(true);
        bool available = GameFlow.HasSave;
        if (_continueButton) _continueButton.interactable = available;
        if (!available && GameFlow.LoadStatus != SaveReadResult.Missing)
            ShowError($"이어하기 실패 ({GameFlow.LoadStatus})");
    }

    // 세이브가 있으면 덮어쓰기 전에 한 번 묻는다
    public void NewGame()
    {
        if (_loading) return;
        if (_confirm && GameFlow.HasSave)
            _confirm.Show("기존 저장 기록이 삭제됩니다.", () => Open(true), title: "새 게임을 시작할까요?", confirmText: "시작");
        else
            Open(true);
    }

    public void ContinueGame() => Open(false);

    public void OpenSettings()
    {
        if (_settings) _settings.Open();
    }

    public void Quit()
    {
        if (_confirm) _confirm.Show("게임을 종료할까요?", QuitNow);
        else QuitNow();
    }

    private static void QuitNow()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void Open(bool newGame)
    {
        if (_loading) return;
        if (!SceneLoader.CanLoad(_gameScene))
        {
            ShowError($"플레이 씬을 열 수 없습니다: {_gameScene}");
            return;
        }
        try
        {
            if (newGame) GameFlow.NewGame();
            else if (!GameFlow.Continue())
            {
                ShowError($"이어하기 실패 ({GameFlow.LoadStatus})");
                return;
            }
            _loading = SceneLoader.Load(_gameScene);
            if (_loading && CursorManager.Instance != null)
            {
                CursorManager.Instance.SetUiOpen(false);
                CursorManager.Instance.LockCursor();
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is UnityException)
        {
            _loading = false;
            ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        if (_status) _status.text = message;
        Debug.LogWarning(message, this);
    }
}
