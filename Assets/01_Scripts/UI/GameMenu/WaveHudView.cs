using System.Threading;
using Cysharp.Threading.Tasks;
using Spawn.Wave;
using TMPro;
using UI.Common;
using UnityEngine;

// 웨이브 알림 UI
//   - 웨이브 시작 / 클리어 / 실패 배너 (잠깐 떴다가 사라짐)
//   - 진행 중 정보: 웨이브 이름, 남은 적 수, 시간제 웨이브면 남은 시간
// WaveController는 비워 두면 씬에서 찾는다
public class WaveHudView : MonoBehaviour
{
    [SerializeField] private WaveController _waves;

    [Header("Banner")]
    [SerializeField] private CanvasGroup _banner;
    [SerializeField] private TMP_Text _bannerTitle;
    [SerializeField] private TMP_Text _bannerSub;
    [SerializeField, Min(0.1f)] private float _bannerDuration = 2f;
    [SerializeField, Min(0.1f)] private float _abortReasonDuration = 3f; // 사유가 있는 실패 배너(구역 이탈 등)는 읽을 시간을 더 줌
    [SerializeField, Min(0f)] private float _bannerFade = 0.3f;
    [SerializeField, Min(0f)] private float _startBannerHold = 3f; // "전투 시작" 배너가 뜬 뒤 페이드 아웃을 시작할 때까지(초)

    [Header("Elite Clear Banner")]
    [SerializeField] private UIRevealEffect _bannerReveal; // 엘리트 클리어 때 빛이 왼쪽부터 훑으며 배너를 공개함. 비워 두면 바로 표시
    [SerializeField] private Gradient _bannerGlow = new();
    [SerializeField] private UIRevealEffect.Timing _bannerTiming = new();

    [Header("Progress")]
    [SerializeField] private GameObject _progressRoot;
    [SerializeField] private TMP_Text _waveName;
    [SerializeField] private TMP_Text _enemyCount;
    [SerializeField] private GameObject _enemyCountPanel;
    [SerializeField] private TMP_Text _timeLeft;

    private WavePoint _active;
    private float _bannerTimer;
    private float _shownDuration; // 지금 배너에 적용 중인 표시 시간
    private bool _bannerHeld; // 엘리트 스킬 보상이 끝날 때까지 배너를 띄워 둠
    private WavePoint _deferredStart; // 엘리트 등장 연출이 끝나고 ShowStartBanner로 띄울 웨이브 (그 전에는 시작 배너를 띄우지 않음)

    private const string ClearTitle = "전투 완료";
    private const string ClearSub = "처리반에게 보상을 받아가세요";

    private void Awake()
    {
        if (_waves == null) _waves = FindFirstObjectByType<WaveController>();
        if (_banner) _banner.alpha = 0f;
        if (_progressRoot) _progressRoot.SetActive(false);
    }

    private void OnEnable()
    {
        if (_waves == null) return;
        _waves.OnWaveStarted += HandleStarted;
        _waves.OnWaveAborted += HandleAborted;
        _waves.OnWaveCleared += HandleCleared;
    }

    private void OnDisable()
    {
        if (_waves == null) return;
        _waves.OnWaveStarted -= HandleStarted;
        _waves.OnWaveAborted -= HandleAborted;
        _waves.OnWaveCleared -= HandleCleared;
    }

    public TMP_FontAsset BannerFont => _bannerTitle ? _bannerTitle.font : null;

    // 엘리트 등장 연출(WaveIntroCamera)이 웨이브 시작 때 불러 시작 배너를 미루고, 연출이 끝나면 ShowStartBanner로 띄운다
    public void DeferStartBanner(WavePoint wave)
    {
        _deferredStart = wave;
    }

    public void ShowStartBanner(WavePoint wave)
    {
        if (_deferredStart == wave) _deferredStart = null;
        if (wave != null && _active == wave) ShowStartBannerNow(wave);
    }

    private void ShowStartBannerNow(WavePoint wave)
    {
        string sub = UI.MinimapObjectiveTracker.Describe(wave) switch
        {
            "보스 처치" => "보스를 처치하세요",
            "엘리트 마물 처치" => "엘리트 마물을 처치하세요",
            _ => "주변의 마물을 모두 처치하세요",
        };
        ShowBanner("전투 시작", sub, _startBannerHold + _bannerFade);
    }

    private void HandleStarted(WavePoint wave)
    {
        _active = wave;
        ShowStartBannerAfterRevealAsync(wave, destroyCancellationToken).Forget();
        if (_progressRoot) _progressRoot.SetActive(true);
        // 카운터 패널을 쓰고, 이전 구성에서는 숫자 텍스트만 표시한다.
        if (_progressRoot && _enemyCount)
        {
            Transform counter = _enemyCountPanel ? _enemyCountPanel.transform : _enemyCount.transform;
            foreach (Transform child in _progressRoot.transform)
                child.gameObject.SetActive(child == counter);
        }
        UpdateEnemyCount(wave);
    }

    // 몬스터가 디졸브로 다 드러난 뒤 시작 배너를 띄운다. 엘리트 등장 연출이 맡은 웨이브는 연출이 띄우므로 건너뛴다
    // (연출은 같은 시작 알림에서 미루기를 걸므로, 알림 순서와 상관없이 한 프레임 뒤에 확인한다)
    private async UniTaskVoid ShowStartBannerAfterRevealAsync(WavePoint wave, CancellationToken token)
    {
        await UniTask.Yield(token);
        while (_active == wave && _deferredStart != wave && wave.IsRevealing)
            await UniTask.Yield(token);

        if (_active == wave && _deferredStart != wave) ShowStartBannerNow(wave);
    }

    private void HandleAborted(WavePoint wave)
    {
        if (_deferredStart == wave) _deferredStart = null;
        if (_active != wave) return;
        _active = null;
        if (_progressRoot) _progressRoot.SetActive(false);
        string reason = _waves.AbortReason;
        _waves.AbortReason = null;
        bool hasReason = !string.IsNullOrEmpty(reason);
        ShowBanner(hasReason ? "전투 중단" : "전투 실패", hasReason ? reason : "체크포인트에서 다시 시작합니다", hasReason ? _abortReasonDuration : _bannerDuration);
    }

    private void HandleCleared(int stageId)
    {
        _active = null;
        if (_progressRoot) _progressRoot.SetActive(false);
        if (_waves.TryGetSkillFloor(stageId, out _)) return; // 엘리트 웨이브는 EliteSkillReward가 슬로우 뒤에 ShowClearBannerHeldAsync로 띄움
        ShowBanner(ClearTitle, GetClearSubtitle(stageId));
    }

    // 엘리트 클리어: 빛 연출로 배너를 공개하고 ReleaseBanner 전까지 띄워 둔다
    public async UniTask ShowClearBannerHeldAsync(int stageId, CancellationToken token)
    {
        if (!_banner) return;

        ShowBanner(ClearTitle, GetClearSubtitle(stageId));
        _bannerHeld = true;
        _banner.alpha = 0f;
        if (_bannerReveal) await _bannerReveal.PlayAsync(_bannerGlow, _bannerTiming, () => _banner.alpha = 1f, token);
        else _banner.alpha = 1f;
    }

    // 띄워 둔 배너를 기존 페이드 규칙으로 사라지게 한다
    public void ReleaseBanner()
    {
        if (!_bannerHeld) return;

        _bannerHeld = false;
        _bannerTimer = _bannerFade;
        if (_bannerReveal) _bannerReveal.Stop(); // 연출 도중 취소됐어도 빛이 남지 않게 함
    }

    private void ShowBanner(string title, string sub, float duration = -1f)
    {
        if (_bannerTitle) _bannerTitle.text = title;
        if (_bannerSub)
        {
            _bannerSub.text = sub;
            _bannerSub.gameObject.SetActive(!string.IsNullOrEmpty(sub));
        }
        _shownDuration = duration > 0f ? duration : _bannerDuration;
        _bannerTimer = _shownDuration;
    }

    private string GetClearSubtitle(int stageId)
    {
        return _waves != null && _waves.TryGetWave(stageId, out WavePoint wave) && wave.GrantsAugmentReward
            ? ClearSub : string.Empty;
    }

    private void Update()
    {
        // 배너: 보상 창(timeScale 0) 중에도 사라지도록 실제 시간으로 줄이되, ESC 일시정지 중에는 멈춘다
        if (_banner && !_bannerHeld)
        {
            // 고정 프레임 녹화(Time.captureDeltaTime) 중에는 녹화 간격만큼 줄여 영상에서도 같은 길이로 보이게 한다
            float dt = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
            if (_bannerTimer > 0f) _bannerTimer -= dt * (GamePause.IsPaused ? 0f : 1f);
            float a = _bannerTimer <= 0f ? 0f
                : _bannerFade <= 0f ? 1f
                : Mathf.Min(1f, _bannerTimer / _bannerFade, (_shownDuration - _bannerTimer) / _bannerFade);
            _banner.alpha = a;
        }

        if (_active == null || !_active.IsRunning) return;
        UpdateEnemyCount(_active);
    }

    private void UpdateEnemyCount(WavePoint wave)
    {
        if (_enemyCount)
        {
            _enemyCount.SetText(_enemyCountPanel ? "{0}" : "남은 몬스터 수: {0}", wave.AliveCount);
        }
    }
}
