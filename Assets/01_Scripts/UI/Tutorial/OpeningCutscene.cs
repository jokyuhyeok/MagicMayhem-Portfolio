using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;

namespace UI
{
    // 새 게임에서 튜토리얼 첫 대사 전에 보여 주는 컷신. TutorialFlow가 부른다.
    // 순서: 검은 화면 → 컷신 → 검은 화면 → 게임 화면이 서서히 나타남.
    // 그동안 게임과 조작을 멈추고 배경 음악을 끈다. ESC를 누르면 게임 화면이 나타나는 단계로 건너뛴다.
    public static class OpeningCutscene
    {
        private const Key SkipKey = Key.Escape;
        private const float BgmFadeSeconds = 0.2f;

        // 컷신 영상(CutsceneVideoPlayer, 5000) 바로 아래, 로딩 화면과 게임 UI 위
        private const int BlackScreenOrder = 4999;

        // 씬을 연 직후처럼 한 프레임이 길어져도 검은 화면과 페이드가 한 번에 지나가지 않게 한다
        private const float MaxFrameStep = 0.1f;

        private static CanvasGroup s_black;
        private static bool s_pausing;

        public static bool IsPlaying { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsPlaying = false;
            s_black = null;
            s_pausing = false;
        }

        // 게임 화면이 다 나타나면 돌아온다. blackSeconds는 컷신 앞뒤로 검은 화면을 유지하는 시간.
        // settleSeconds는 로딩이 걷힌 뒤 게임을 멈추기 전에 검은 화면 뒤에서 게임을 먼저 돌려 두는 시간이다.
        // 씬을 연 직후에는 캐릭터가 아직 첫 자세로 정리되는 중이라, 그대로 멈추면 어정쩡한 자세로 굳는다
        public static IEnumerator Play(VideoClip clip, PartyManager party, float blackSeconds, float fadeInSeconds, float settleSeconds = 4f)
        {
            IsPlaying = true;
            if (party != null) party.SetControlEnabled(false);
            AudioManager.StopBgm(BgmFadeSeconds);
            s_black = CreateBlackScreen();

            // 로딩 화면이 걷힌 뒤부터 시간을 잰다
            while (SceneLoader.IsLoading)
            {
                yield return null;
            }

            bool skipped = false;

            for (float elapsed = 0f; !skipped && elapsed < settleSeconds; elapsed += FrameStep())
            {
                yield return null;
                skipped = ConsumeSkip();
            }

            Pause();

            for (float elapsed = 0f; !skipped && elapsed < blackSeconds; elapsed += FrameStep())
            {
                yield return null;
                skipped = ConsumeSkip();
            }

            if (!skipped)
            {
                // 재생하는 동안은 영상 재생기가 게임을 멈춘다
                Resume();

                // 영상 소리는 AudioListener를 거치지 않으므로 설정 창의 볼륨을 직접 곱한다
                CutsceneVideoPlayer.Play(clip, 0f, GameSettings.MasterVolume * GameSettings.SfxVolume,
                    pauseGame: true, endFlash: false);

                while (CutsceneVideoPlayer.IsPlaying)
                {
                    if (ConsumeSkip())
                    {
                        skipped = true;
                        CutsceneVideoPlayer.Stop();
                    }

                    yield return null;
                }

                Pause();
            }

            for (float elapsed = 0f; !skipped && elapsed < blackSeconds; elapsed += FrameStep())
            {
                yield return null;
                skipped = ConsumeSkip();
            }

            AudioManager.ResumeAutoBgm();

            for (float elapsed = 0f; elapsed < fadeInSeconds;)
            {
                yield return null;
                elapsed += FrameStep();
                if (s_black != null) s_black.alpha = 1f - Mathf.SmoothStep(0f, 1f, elapsed / fadeInSeconds);
            }

            End(party);
        }

        // 컷신이 끝났거나 중간에 끊겼을 때 되돌린다
        public static void End(PartyManager party)
        {
            if (!IsPlaying) return;

            IsPlaying = false;
            CutsceneVideoPlayer.Stop();
            Resume();
            if (s_black != null) Object.Destroy(s_black.gameObject);
            s_black = null;
            AudioManager.ResumeAutoBgm();
            if (party != null) party.SetControlEnabled(true);
        }

        private static float FrameStep() => Mathf.Min(Time.unscaledDeltaTime, MaxFrameStep);

        private static bool ConsumeSkip()
        {
            if (Keyboard.current == null || !Keyboard.current[SkipKey].wasPressedThisFrame) return false;

            GamePause.ConsumeEsc();
            return true;
        }

        // 보상 창과 같은 방식으로 멈춘다 (일시정지 메뉴도 열리지 않는다). 이미 다른 곳이 멈췄으면 건드리지 않는다
        private static void Pause()
        {
            if (s_pausing || PlayerTime.RewardPaused) return;

            s_pausing = true;
            PlayerTime.RewardPaused = true;
            Time.timeScale = 0f;
        }

        private static void Resume()
        {
            if (!s_pausing) return;

            s_pausing = false;
            PlayerTime.RewardPaused = false;
            Time.timeScale = 1f;
        }

        private static CanvasGroup CreateBlackScreen()
        {
            var root = new GameObject("OpeningBlackScreen");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = BlackScreenOrder;
            var group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            var black = new GameObject("Black", typeof(RectTransform), typeof(Image));
            black.transform.SetParent(root.transform, false);
            var image = black.GetComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            var rect = (RectTransform)black.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            return group;
        }
    }
}
