using System.Collections;
using Spawn.Wave;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// 엔딩: 클리어 결과 → 크레딧 → 타이틀
//
// 띄우는 방법 두 가지
//   1. _finalStageId에 마지막 스테이지(보스 웨이브) ID를 넣으면, 그 웨이브를 클리어하고 보상 창이 닫힌 뒤 자동으로 뜬다
//   2. 코드에서 EndingView.ShowEnding() 호출 (예: 보스 사망 이벤트). 0이면 1번은 쓰지 않는다
public class EndingView : MonoBehaviour
{
    private static EndingView s_instance;

    [SerializeField] private WaveController _waves;
    [SerializeField, Min(0)] private int _finalStageId;
    [SerializeField, Min(0f)] private float _delay = 2f;
    [SerializeField] private string _titleScene = "Assets/00_Scenes/BuildScene/Title.unity";
    [SerializeField] private EndingCutscene _cutscene;

    [Header("Result")]
    [SerializeField] private GameObject _resultRoot;
    [SerializeField] private TMP_Text _playTime;
    [SerializeField] private TMP_Text _clearedWaves;
    [SerializeField] private TMP_Text _augments;
    [SerializeField] private Button _creditsButton;

    [Header("Credits")]
    [SerializeField] private GameObject _creditsRoot;
    [SerializeField] private RectTransform _creditsContent; // 아래에서 위로 올라가는 내용
    [SerializeField, Min(1f)] private float _creditsSpeed = 80f; // 초당 픽셀
    [SerializeField] private Button _skipButton;
    [SerializeField] private Button _titleButton;
    [SerializeField] private Image _transitionShade;
    [SerializeField, Min(0f)] private float _creditsFadeDuration = 0.6f;

    private bool _shown;
    private bool _scrolling;
    private bool _transitioning;

    public static bool IsShowing => s_instance != null && s_instance._shown;

    private void Awake()
    {
        s_instance = this;
        if (_waves == null) _waves = FindFirstObjectByType<WaveController>();
        if (_creditsButton) _creditsButton.onClick.AddListener(BeginCredits);
        if (_skipButton) _skipButton.onClick.AddListener(GoTitle);
        if (_titleButton) _titleButton.onClick.AddListener(GoTitle);
        if (_resultRoot) _resultRoot.SetActive(false);
        if (_creditsRoot) _creditsRoot.SetActive(false);
        if (_transitionShade) _transitionShade.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        if (_waves != null) _waves.OnWaveCleared += HandleCleared;
    }

    private void OnDisable()
    {
        if (_waves != null) _waves.OnWaveCleared -= HandleCleared;
    }

    private void OnDestroy()
    {
        if (s_instance == this) s_instance = null;
    }

    public static void ShowEnding()
    {
        if (s_instance == null) Debug.LogWarning("[EndingView] 씬에 EndingView가 없습니다.");
        else if (!s_instance._shown) s_instance.StartCoroutine(s_instance.PlayEnding());
    }

    private void HandleCleared(int stageId)
    {
        if (_finalStageId > 0 && stageId == _finalStageId && !_shown) StartCoroutine(ShowWhenReady());
    }

    // 클리어 직후에는 보상 NPC·보상 창이 나올 수 있으므로 잠깐 기다리고, 보상 창이 닫힐 때까지 기다린다
    private IEnumerator ShowWhenReady()
    {
        float t = 0f;
        while (t < _delay) { t += Time.unscaledDeltaTime; yield return null; }
        while (PlayerTime.RewardPaused || GamePause.IsPaused || BossDefeatSequence.IsPlaying) yield return null;
        yield return PlayEnding();
    }

    private IEnumerator PlayEnding()
    {
        if (_shown)
        {
            yield break;
        }

        _shown = true;
        if (_cutscene == null)
        {
            _cutscene = FindFirstObjectByType<EndingCutscene>();
        }

        if (_cutscene != null)
        {
            yield return _cutscene.Play();
        }

        ShowResult();
    }

    public void Show()
    {
        if (_shown)
        {
            return;
        }

        _shown = true;
        ShowResult();
    }

    private void ShowResult()
    {
        EndingCutscene.HideCombatHud();
        GamePause.Pause();

        SaveData data = GameFlow.Current;
        float seconds = Time.timeSinceLevelLoad;
        if (_playTime) _playTime.text = $"<size=22>플레이 시간</size>\n<size=35>{Mathf.FloorToInt(seconds / 3600f)}:{Mathf.FloorToInt(seconds / 60f % 60f):00}:{Mathf.FloorToInt(seconds % 60f):00}</size>";
        if (_clearedWaves) _clearedWaves.text = $"<size=22>클리어한 웨이브</size>\n<size=35>{(data != null ? data.ClearedStages.Count : 0)}</size>";
        if (_augments) _augments.text = $"<size=22>획득한 증강</size>\n<size=35>{(data != null ? data.Augments.Count : 0)}</size>";

        if (_resultRoot) _resultRoot.SetActive(true);
        if (_creditsButton) _creditsButton.Select();
    }

    private void BeginCredits()
    {
        if (_transitioning || !_resultRoot || !_resultRoot.activeSelf)
        {
            return;
        }

        if (!_creditsRoot)
        {
            GoTitle();
            return;
        }

        StartCoroutine(TransitionToCredits());
    }

    private IEnumerator TransitionToCredits()
    {
        _transitioning = true;
        if (_creditsButton)
        {
            _creditsButton.interactable = false;
        }

        if (_transitionShade)
        {
            _transitionShade.gameObject.SetActive(true);
            yield return FadeShade(0f, 1f);
        }

        _resultRoot.SetActive(false);
        if (_skipButton) _skipButton.interactable = false;
        _creditsRoot.SetActive(true);
        if (_creditsContent)
        {
            var parent = (RectTransform)_creditsContent.parent;
            _creditsContent.anchoredPosition = new Vector2(_creditsContent.anchoredPosition.x, -parent.rect.height);
        }
        if (_titleButton) _titleButton.gameObject.SetActive(false);

        if (_transitionShade)
        {
            yield return FadeShade(1f, 0f);
            _transitionShade.gameObject.SetActive(false);
        }

        _transitioning = false;
        _scrolling = true;
        if (_skipButton)
        {
            _skipButton.interactable = true;
            _skipButton.Select();
        }
    }

    private IEnumerator FadeShade(float from, float to)
    {
        for (float elapsed = 0f; elapsed < _creditsFadeDuration; elapsed += Time.unscaledDeltaTime)
        {
            float amount = Mathf.SmoothStep(from, to, elapsed / _creditsFadeDuration);
            _transitionShade.color = new Color(0f, 0f, 0f, amount);
            yield return null;
        }

        _transitionShade.color = new Color(0f, 0f, 0f, to);
    }

    private void Update()
    {
        if (!_scrolling || !_creditsContent) return;
        Vector2 p = _creditsContent.anchoredPosition;
        p.y += _creditsSpeed * Time.unscaledDeltaTime;
        _creditsContent.anchoredPosition = p;
        if (p.y >= _creditsContent.rect.height)
        {
            _scrolling = false;
            if (_titleButton) { _titleButton.gameObject.SetActive(true); _titleButton.Select(); }
        }
    }

    private void GoTitle()
    {
        _scrolling = false;
        SceneLoader.Load(_titleScene);
    }
}
