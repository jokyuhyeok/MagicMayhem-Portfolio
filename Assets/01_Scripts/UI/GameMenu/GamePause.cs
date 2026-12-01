using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// 게임 전체 일시정지. 일시정지 메뉴(ESC)와 엔딩 화면이 쓴다.
//
// 멈출 때 하는 일
//   1. Time.timeScale = 0 (이전 값은 기억했다가 풀 때 되돌린다)
//   2. 소리 멈춤 (AudioListener.pause). UI 효과음은 AudioSource.ignoreListenerPause = true로 두면 계속 난다
//   3. "UI" 맵을 뺀 모든 입력 액션을 끈다 → 플레이어 이동·시점·공격 입력이 안 들어간다
//   4. 커서를 풀고(CursorManager.SetUiOpen) 상호작용(F), 스킬창(K)이 열리지 않게 한다
//
// TimeScaleController(히트스톱·슬로우)는 IsPaused 동안 Time.timeScale을 덮어쓰지 않는다.
public static class GamePause
{
    public static bool IsPaused { get; private set; }

    // 보상 창이나 스킬창처럼 다른 UI가 떠 있거나, 전멸해서 부활을 기다리는 중이거나, 엔딩이 진행 중이면 일시정지를 열지 않는다
    // (엔딩 중에 연 메뉴를 닫으면 클리어 화면에서 커서가 잠겨 버튼을 누를 수 없게 된다)
    public static bool CanPause =>
        !IsPaused && !PlayerTime.RewardPaused && !IsPartyDefeated && !EndingView.IsShowing &&
        (CursorManager.Instance == null || !CursorManager.Instance.IsUiOpen);

    // 두 캐릭터가 모두 쓰러져 암전·부활을 기다리는 중. 이 동안은 커서를 잠근 채로 두고 마우스·ESC를 받지 않는다
    public static bool IsPartyDefeated
    {
        get
        {
            // 파티가 없는 씬(타이틀 등)에서 매 프레임 찾지 않도록 30프레임에 한 번만 다시 찾는다
            if (s_party == null && Time.frameCount - s_partyLookupFrame > 30)
            {
                s_partyLookupFrame = Time.frameCount;
                s_party = UnityEngine.Object.FindFirstObjectByType<PartyManager>();
            }
            // 부활 위치로 옮기는 순간 IsDefeated는 풀리지만, 사망 화면이 걷힐 때까지는 계속 막는다
            return (s_party != null && s_party.IsDefeated) || DeathScreenView.IsShowing;
        }
    }

    private static PartyManager s_party;
    private static int s_partyLookupFrame = -1000;

    public static event Action<bool> Changed;

    // ESC를 일시정지가 처리한 프레임. CursorManager가 같은 ESC로 커서를 다시 풀지 않게 한다
    public static int EscConsumedFrame { get; private set; } = -1;

    private static float s_previousScale = 1f;
    private static readonly List<InputAction> s_disabledActions = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsPaused = false;
        s_previousScale = 1f;
        s_disabledActions.Clear();
        EscConsumedFrame = -1;
        Changed = null;
        s_party = null;
        s_partyLookupFrame = -1000;
    }

    public static void ConsumeEsc() => EscConsumedFrame = Time.frameCount;

    public static bool Pause()
    {
        if (IsPaused) return false;
        IsPaused = true;

        s_previousScale = Time.timeScale;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        DisableGameplayInput();
        CursorManager.Instance?.SetUiOpen(true);

        Changed?.Invoke(true);
        return true;
    }

    public static void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;

        // 일시정지 중에 보상 창이 timeScale을 바꿨을 리는 없지만(열리지 않게 막음), 0으로 되돌리는 실수는 피한다
        Time.timeScale = s_previousScale > 0f ? s_previousScale : 1f;
        AudioListener.pause = false;
        RestoreGameplayInput();
        CursorManager.Instance?.SetUiOpen(false);

        Changed?.Invoke(false);
    }

    private static void DisableGameplayInput()
    {
        s_disabledActions.Clear();
        foreach (InputAction action in InputSystem.ListEnabledActions())
        {
            if (action.actionMap != null && action.actionMap.name == "UI") continue;
            s_disabledActions.Add(action);
        }
        foreach (InputAction action in s_disabledActions)
            action.Disable();
    }

    private static void RestoreGameplayInput()
    {
        foreach (InputAction action in s_disabledActions)
        {
            if (action != null && !action.enabled) action.Enable();
        }
        s_disabledActions.Clear();
    }
}
