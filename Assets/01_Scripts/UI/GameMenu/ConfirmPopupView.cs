using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 예/아니오 확인 팝업. 새 게임(세이브 덮어쓰기), 타이틀로 가기, 게임 종료 확인에 쓴다
public class ConfirmPopupView : MonoBehaviour
{
    [SerializeField] private GameObject _root;
    [SerializeField] private TMP_Text _message;
    [SerializeField] private TMP_Text _heading;
    [SerializeField] private Button _yesButton;
    [SerializeField] private Button _noButton;

    private Action _onYes;
    private Action _onNo;

    public bool IsOpen => UI.Common.UIPanelTransition.IsShown(_root);

    private void Awake()
    {
        if (_root == null) _root = gameObject;
        if (_yesButton) _yesButton.onClick.AddListener(() => Answer(true));
        if (_noButton) _noButton.onClick.AddListener(() => Answer(false));
        _root.SetActive(false);
    }

    public void Show(string message, Action onYes, Action onNo = null, string title = null, string confirmText = "확인")
    {
        _onYes = onYes;
        _onNo = onNo;
        if (_message) _message.text = message;
        if (_heading) _heading.text = title ?? "확인";
        if (_yesButton)
        {
            TMP_Text label = _yesButton.GetComponentInChildren<TMP_Text>(true);
            if (label) label.text = confirmText;
        }
        UI.Common.UIPanelTransition.Show(_root);
        _root.transform.SetAsLastSibling();
        if (_noButton) _noButton.Select();
    }

    // ESC 등으로 닫으면 "아니오"와 같다
    public void Cancel() => Answer(false);

    private void Answer(bool yes)
    {
        if (!IsOpen) return;
        UI.Common.UIPanelTransition.Hide(_root);
        Action callback = yes ? _onYes : _onNo;
        _onYes = null;
        _onNo = null;
        callback?.Invoke();
    }
}
