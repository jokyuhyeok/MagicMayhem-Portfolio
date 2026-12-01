using UnityEngine;
using UnityEngine.InputSystem;

public class CursorManager : MonoBehaviour
{
    public static CursorManager Instance { get; private set; }

    [SerializeField] private bool _lockOnStart = true;

    private bool _shouldLockCursor;
    // 선택 창(증강 등)이 열려 있는 동안 커서를 풀어 두고, 클릭이나 포커스로 다시 잠그지 않는다
    private bool _uiOpen;
    public bool IsUiOpen => _uiOpen;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        _shouldLockCursor = _lockOnStart;
    }

    private void Start()
    {
        if (Instance == this && _shouldLockCursor && Application.isFocused)
            LockCursor();
    }

    private void Update()
    {
        if (Instance != this || _uiOpen)
            return;

        // 전멸해서 암전·부활을 기다리는 동안은 ESC로 커서를 풀지 않고, 혹시 풀려 있으면 다시 잠근다
        if (GamePause.IsPartyDefeated)
        {
            if (Cursor.lockState != CursorLockMode.Locked && Application.isFocused)
                LockCursor();
            return;
        }

        // 일시정지 메뉴가 이번 프레임의 ESC를 이미 썼다 (메뉴를 닫으며 커서를 잠갔는데 같은 ESC로 다시 풀리는 것을 막음)
        if (GamePause.EscConsumedFrame == Time.frameCount)
            return;

        // 컷신처럼 일시정지 메뉴가 열리지 않는 동안의 ESC는 커서를 풀지 않는다 (메뉴 없이 커서만 풀린 채 남는 것을 막음)
        if (Cursor.lockState == CursorLockMode.Locked &&
            !PlayerTime.RewardPaused &&
            !EndingView.IsShowing &&
            Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            UnlockCursor();
            return;
        }

        if (Cursor.lockState != CursorLockMode.Locked &&
            Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame)
        {
            LockCursor();
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (Instance != this)
            return;

        if (hasFocus && _shouldLockCursor && !_uiOpen)
            LockCursor();
        else
            ReleaseCursor();
    }

    public void LockCursor()
    {
        _shouldLockCursor = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // 창이 닫히면 원래 잠금 상태로 돌아간다
    public void SetUiOpen(bool open)
    {
        _uiOpen = open;

        if (open)
            ReleaseCursor();
        else if (_shouldLockCursor)
            LockCursor();
    }

    public void UnlockCursor()
    {
        _shouldLockCursor = false;
        ReleaseCursor();
    }

    private void ReleaseCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        ReleaseCursor();
        Instance = null;
    }
}