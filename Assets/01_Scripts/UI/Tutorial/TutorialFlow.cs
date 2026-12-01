using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Video;

namespace UI
{
    // 단계가 끝나는 조건.
    public enum TutorialCondition
    {
        // 대사가 끝나면 바로 다음 단계로 간다.
        None,

        // 현재 조작 캐릭터가 Point 반경 안에 들어오면 끝난다.
        ReachPoint,

        // 캐릭터 교체가 한 번 성공하면 끝난다. (PartyManager.Switched)
        Swapped,

        // 다른 코드가 TutorialFlow.Report(ReportKey)를 부르면 끝난다. 공격·회피·처치처럼 이 스크립트가 직접 보지 않는 조건에 쓴다.
        Reported,
    }

    // 대사를 보여 주는 동안 얼마나 멈출지.
    public enum TutorialFreeze
    {
        // 멈추지 않는다.
        None,

        // 캐릭터 조작만 막는다. 몬스터와 월드는 계속 움직인다.
        ControlOnly,

        // 조작을 막고 게임 시간도 멈춘다. (보상창과 같은 방식)
        Full,
    }

    // 튜토리얼 한 단계. 대사·안내 문구·완료 조건이 모두 인스펙터에서 수정된다.
    [Serializable]
    public class TutorialStep
    {
        public string Label;

        [Header("대사 (하단 대화창)")]
        public string Speaker = "부장님";

        [Tooltip("대사 앞에 \"대리: \"처럼 이름과 쌍점을 붙이면 그 줄만 화자가 바뀐다. 이름이 없는 줄은 위 Speaker가 말한다.")]
        [TextArea]
        public string[] Lines;

        [Tooltip("대사가 나오는 동안 멈출 범위. 설명할 때는 Full(조작+시간 정지)이 기본이다.")]
        public TutorialFreeze FreezeDuringDialogue = TutorialFreeze.Full;

        [Tooltip("대사가 끝나면 이 번호의 캐릭터로 교체한다 (PartyManager 순서, 0 = 대리). -1이면 교체하지 않는다.")]
        public int SwitchToMember = -1;

        [Header("화면 안내")]
        [Tooltip("화면에 띄울 안내. 예: WASD로 이동하기. 비우면 표시하지 않는다.")]
        public string Prompt;

        [Tooltip("조작 안내 위의 작은 대사. 비우면 기존 단계 대사에서 가져온다.")]
        [TextArea] public string GuideDialogue;

        [Tooltip("안내 말풍선이 뜰 때 한 번 재생할 음성. 비우면 재생하지 않는다.")]
        public AudioClip GuideVoice;

        [Tooltip("미니맵 아래에 띄울 목표. 예: 표시 지점으로 이동하기. 비우면 표시하지 않는다.")]
        public string Objective;

        [Header("완료 조건")]
        public TutorialCondition Condition = TutorialCondition.None;

        [Tooltip("ReachPoint일 때 목적지. 이 위치로 이동 표시도 옮겨진다.")]
        public Transform Point;

        [Tooltip("PointArea가 0일 때만 쓴다. Point 중심의 원 반경 (m).")]
        public float PointRadius = 2f;

        [Tooltip("도착 판정 구역 크기 (Point 기준 가로 X · 세로 Z, 높이는 보지 않음). 통로 폭 전체를 덮게 잡으면 지점을 조금 비껴가도 지나가는 순간 인정된다. 0이면 PointRadius 원으로 판정.")]
        public Vector2 PointArea;

        [Tooltip("Reported일 때, 다른 코드가 Report로 알려 줄 이름. 예: EnemyKilled")]
        public string ReportKey;

        [Header("연결 (몬스터 웨이브 시작 등)")]
        [Tooltip("단계가 시작될 때 대사보다 먼저 실행된다.")]
        public UnityEvent OnStart;

        [Tooltip("완료 조건을 채운 직후 실행된다.")]
        public UnityEvent OnComplete;
    }

    // 튜토리얼 진행 순서를 관리한다.
    // 단계 순서: OnStart → 대사(멈춤) → 화면 안내·목표 표시 → 완료 조건 대기 → OnComplete → 다음 단계.
    // 조작 정지는 보상창(WaveAugmentReward)과 같은 방식이다: PartyManager.SetControlEnabled + (Full이면) Time.timeScale = 0.
    // 다른 담당자가 할 일: 공격·회피·처치 같은 순간에 Report("EnemyKilled") 처럼 한 줄을 호출한다.
    public class TutorialFlow : MonoBehaviour
    {
        [SerializeField] private TutorialStep[] _steps;

        [Header("연결")]
        [SerializeField] private NpcDialogueView _dialogue;
        [SerializeField] private TutorialPromptView _prompt;
        private TutorialBubbleView _guideBubble;
        [Tooltip("이동 지점 표시용 오브젝트(빛기둥 등). ReachPoint 단계 동안 Point 위치로 옮겨져 켜진다. 없으면 표시하지 않는다.")]
        [SerializeField] private Transform _marker;
        [SerializeField] private PartyManager _party;

        [Header("진행")]
        [Tooltip("켜면 씬 시작 때 바로 시작한다. 컷신 뒤에 시작하려면 끄고 StartFlow()를 컷신 종료 때 호출한다.")]
        [SerializeField] private bool _playOnStart = true;

        [Tooltip("저장 기록이 없는 새 게임이면 첫 대사 전에 한 번 재생하는 컷신. ESC로 건너뛴다. 비우면 바로 시작한다.")]
        [SerializeField] private VideoClip _openingCutscene;

        [Tooltip("컷신 앞뒤로 검은 화면을 유지하는 시간(초).")]
        [SerializeField, Min(0f)] private float _openingBlackSeconds = 1f;

        [Tooltip("로딩이 끝난 뒤 게임을 멈추기 전에, 검은 화면 뒤에서 게임을 먼저 돌려 캐릭터 자세가 안정되게 하는 시간(초). 서 있기 모션이 한 바퀴(약 2초) 이상 돌아야 안정된 자세가 나온다.")]
        [SerializeField, Min(0f)] private float _openingSettleSeconds = 4f;

        [Tooltip("컷신 뒤 검은 화면에서 게임 화면이 서서히 나타나는 시간(초).")]
        [SerializeField, Min(0f)] private float _openingFadeInSeconds = 1f;

        [Tooltip("저장 데이터에 이 웨이브(스테이지 번호)를 이미 깬 기록이 있으면 튜토리얼을 건너뛴다. 이어하기용. 0이면 항상 재생.")]
        [SerializeField, Min(0)] private int _skipIfStageCleared = 1;

        [Tooltip("기록된 웨이브 이후부터 이어서 재생한다. 0이면 사용하지 않는다.")]
        [SerializeField, Min(0)] private int _resumeAfterStageCleared;
        [SerializeField] private string _resumeAfterReportKey = "Wave1Cleared";

        [SerializeField] private Key _advanceKey = Key.F;

        [Tooltip("단계를 마친 순간 하던 행동과 시간 연출(슬로우)이 끝난 뒤, 이만큼(초) 더 두고 다음 대사를 띄운다. 스킬 폭발 같은 뒤 연출이 대사에 끊기지 않게 한다")]
        [SerializeField, Min(0f)] private float _settleAfterAction = 0.6f;

        [Tooltip("행동이 끝나길 기다리는 최대 시간(초). 넘으면 그냥 다음으로 간다")]
        [SerializeField, Min(0f)] private float _actionWaitLimit = 3f;

        private Coroutine _routine;
        private Coroutine _opening;
        private bool _dialogueDone;
        private bool _forceComplete;
        private bool _swapped;
        private string _reportedKey;
        private bool _frozen;
        private bool _ownsTimeFreeze;
        private float _previousTimeScale = 1f;
        private string _guideOverride;
        private string _inputPromptOverride;
        private string _objectiveOverride;
        private Vector3? _markerOverride;

        public int CurrentIndex { get; private set; } = -1;

        // 오프닝 컷신을 보는 동안도 튜토리얼 진행 중으로 본다 (웨이브 시작·기믹 안내가 끼어들지 않게)
        public bool IsRunning => _routine != null || _opening != null;

        // 대사가 끝나고 완료 조건을 기다리는 중인지. 신호 스크립트(TutorialActionReporter)가 대사 중 입력을 세지 않게 쓴다.
        public bool IsAwaitingCondition { get; private set; }
        public int ConditionStartedFrame { get; private set; }
        internal int LastDialogueInputFrame { get; private set; } = -1;

        public bool IsWaitingFor(string key) => IsAwaitingCondition && MatchesCurrentReport(key);

        private bool MatchesCurrentReport(string key) =>
            !string.IsNullOrEmpty(key) && CurrentStep?.Condition == TutorialCondition.Reported && CurrentStep.ReportKey == key;

        // 진행 중인 단계. 진행 중이 아니면 null.
        public TutorialStep CurrentStep => _steps != null && CurrentIndex >= 0 && CurrentIndex < _steps.Length ? _steps[CurrentIndex] : null;

        // ReportKey가 key인 첫 단계의 번호. 없으면 -1
        public int IndexOfReportKey(string key)
        {
            if (_steps == null || string.IsNullOrEmpty(key)) return -1;

            for (int i = 0; i < _steps.Length; i++)
            {
                if (_steps[i].ReportKey == key) return i;
            }

            return -1;
        }

        // 단계가 시작될 때 한 번 발생한다.
        public event Action<int> StepStarted;

        // 저장에 이미 끝난 것으로 남은 단계(먹은 마력석, 받은 증강, 연 덩굴)는 대사 없이 건너뛴다. 각 보고 스크립트가 등록한다
        private readonly System.Collections.Generic.List<Func<TutorialStep, bool>> _alreadyDoneChecks = new();

        public void AddAlreadyDoneCheck(Func<TutorialStep, bool> check) => _alreadyDoneChecks.Add(check);

        public void RemoveAlreadyDoneCheck(Func<TutorialStep, bool> check) => _alreadyDoneChecks.Remove(check);

        private bool IsAlreadyDone(TutorialStep step)
        {
            foreach (Func<TutorialStep, bool> check in _alreadyDoneChecks)
            {
                if (check(step))
                {
                    return true;
                }
            }

            return false;
        }

        // 마지막 단계를 마치면 한 번 발생한다. 스킬 습득 단계 연결 등에 쓴다.
        public event Action Finished;

        // 처음부터 시작한다. 이미 진행 중이면 무시한다.
        public void StartFlow()
        {
            StartFlowAt(0);
        }

        public void StartFlowAt(int index)
        {
            if (_routine != null || _steps == null || index < 0 || index >= _steps.Length)
            {
                return;
            }

            // 튜토리얼 동안 적의 공격은 모션·투사체만 나오고 플레이어 체력은 깎이지 않는다
            PlayerDamageGate.Blocked = true;
            _routine = StartCoroutine(Run(index));
        }

        // 진행 중인 단계의 말풍선과 HUD 목표를 갱신한다. 다음 단계는 원래 설정을 사용한다.
        public void SetGuideLine(string line, string objective = null, string inputPrompt = null)
        {
            if (!IsAwaitingCondition || CurrentStep == null)
            {
                return;
            }

            _guideOverride = line;
            _inputPromptOverride = inputPrompt;
            if (objective != null) _objectiveOverride = objective;
            ShowGuides(CurrentStep);
        }

        // 다른 코드가 조건 달성을 알린다. 현재 단계의 ReportKey와 같을 때만 끝난다. 예: Report("Dodged")
        public void Report(string key)
        {
            if (MatchesCurrentReport(key))
            {
                _reportedKey = key;
                // 어떤 코드가 단계를 끝냈는지 콘솔 스택으로 확인할 수 있게 남긴다
                Debug.Log($"[Tutorial] '{CurrentStep.Label}' 신호 받음: {key} (대기 중={IsAwaitingCondition}, 프레임 {Time.frameCount})", this);
            }
        }

        // 현재 단계를 조건과 상관없이 끝낸다. 인스펙터 UnityEvent에서 연결해도 된다.
        public void CompleteCurrentStep()
        {
            _forceComplete = true;
            Debug.Log($"[Tutorial] '{CurrentStep?.Label}' 강제 완료 (CompleteCurrentStep)", this);
        }

        private void Awake()
        {
            if (_steps == null || _steps.Length == 0)
            {
                FillDefaultSteps();
            }

            EnsureReferences();
        }

#if UNITY_EDITOR
        // 씬에 컴포넌트만 붙어 있고 단계가 비어 있으면 에디터에서 기본 단계를 채워, 인스펙터에서 바로 문구를 고칠 수 있게 한다.
        private void OnValidate()
        {
            if (!Application.isPlaying && (_steps == null || _steps.Length == 0))
            {
                FillDefaultSteps();
            }
        }
#endif

        // 비어 있는 연결은 씬에서 찾거나 코드로 만든다. 인스펙터에서 직접 연결해 둔 값은 건드리지 않는다.
        private void EnsureReferences()
        {
            if (_party == null)
            {
                _party = FindFirstObjectByType<PartyManager>();
            }

            if (_dialogue == null)
            {
                _dialogue = FindFirstObjectByType<NpcDialogueView>(FindObjectsInactive.Include);
            }

            if (_dialogue == null)
            {
                Debug.LogWarning("[Tutorial] 씬에 NpcDialogueView가 없어 대사가 나오지 않습니다. NpcDialogueUI 프리팹을 씬에 넣어 주세요.", this);
            }

            if (_dialogue != null && _dialogue.GetComponentInParent<Canvas>(true) == null)
            {
                // 대화창 프리팹은 캔버스 없이 루트 RectTransform만 있어서, 캔버스 밖에 두면 화면에 그려지지 않는다.
                var canvasGo = new GameObject("DialogueCanvas", typeof(RectTransform));
                var canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 30;
                var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
                scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                _dialogue.transform.SetParent(canvasGo.transform, false);

                if (_dialogue.transform is RectTransform rt)
                {
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;
                }
            }

            if (_prompt == null)
            {
                _prompt = FindFirstObjectByType<TutorialPromptView>(FindObjectsInactive.Include);
            }

            if (_prompt == null)
            {
                _prompt = TutorialPromptView.CreateRuntime();
            }

            _guideBubble = FindFirstObjectByType<TutorialBubbleView>(FindObjectsInactive.Include);
            if (_guideBubble == null) _guideBubble = TutorialBubbleView.CreateRuntime();

            // 첫 이동(ReachPoint) 단계의 목적지가 비어 있으면 캐릭터 앞쪽에 하나 만든다
            TutorialStep moveStep = _steps != null ? Array.Find(_steps, s => s != null && s.Condition == TutorialCondition.ReachPoint) : null;
            Transform movePoint = moveStep != null ? moveStep.Point : null;

            if (moveStep != null && movePoint == null && _party != null && _party.Current != null && _party.Current.Transform != null)
            {
                Transform origin = _party.Current.Transform;
                Vector3 pos = origin.position + origin.forward * 8f;

                if (Physics.Raycast(pos + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
                {
                    pos = hit.point;
                }

                movePoint = new GameObject("Tutorial_Point_Move").transform;
                movePoint.position = pos;
            }

            if (_marker == null)
            {
                var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = "Tutorial_Marker";
                Destroy(marker.GetComponent<Collider>());
                marker.transform.localScale = new Vector3(3f, 0.05f, 3f);
                var mm = marker.AddComponent<MinimapMarker>();
                mm.SetKind(MinimapMarkerKind.Objective);
                marker.SetActive(false);
                _marker = marker.transform;
            }

            if (moveStep != null && moveStep.Point == null)
            {
                moveStep.Point = movePoint;
            }
        }

        private void Start()
        {
            if (_playOnStart && _openingCutscene != null && !GameFlow.HasSave)
            {
                _opening = StartCoroutine(StartAfterOpening());
                return;
            }

            StartFromSave();
        }

        private IEnumerator StartAfterOpening()
        {
            yield return OpeningCutscene.Play(_openingCutscene, _party, _openingBlackSeconds, _openingFadeInSeconds, _openingSettleSeconds);

            _opening = null;
            StartFromSave();
        }

        // 저장 기록에 따라 건너뛰거나, 이어서 또는 처음부터 시작한다
        private void StartFromSave()
        {
            if (!_playOnStart || (_skipIfStageCleared > 0 && GameFlow.IsRecorded(_skipIfStageCleared)))
            {
                return;
            }

            if (_resumeAfterStageCleared > 0 && GameFlow.IsRecorded(_resumeAfterStageCleared))
            {
                if (GameFlow.IsTutorialCompleted)
                {
                    return;
                }

                int completed = Array.FindIndex(_steps, step => step?.ReportKey == _resumeAfterReportKey);
                if (completed >= 0 && completed + 1 < _steps.Length)
                {
                    StartFlowAt(completed + 1);
                    return;
                }
            }

            StartFlow();
        }

        private void OnDisable()
        {
            if (_opening != null)
            {
                StopCoroutine(_opening);
                _opening = null;
                OpeningCutscene.End(_party);
            }

            if (_routine != null)
            {
                StopCoroutine(_routine);
                _routine = null;
            }

            IsAwaitingCondition = false;
            PlayerDamageGate.Blocked = false;
            Unfreeze();
            MinimapObjectiveTracker.ObjectiveOverride = null;

            if (_party != null)
            {
                _party.Switched -= OnSwitched;
            }

            HideGuides();
        }

        private IEnumerator Run(int from)
        {
            for (int i = from; i < _steps.Length; i++)
            {
                TutorialStep step = _steps[i];
                CurrentIndex = i;
                _forceComplete = false;
                _reportedKey = null;
                _swapped = false;
                _guideOverride = null;
                _inputPromptOverride = null;
                _objectiveOverride = null;
                _markerOverride = null;

                if (IsAlreadyDone(step))
                {
                    Debug.Log($"[Tutorial] '{step.Label}' 이미 끝난 상태라 건너뜀", this);
                    continue;
                }

                step.OnStart?.Invoke();
                StepStarted?.Invoke(i);

                // 보상창(스킬 획득·증강)이 떠 있으면 닫힐 때까지 대사를 미룬다. 두 창이 겹치지 않게.
                while (PlayerTime.RewardPaused && !_ownsTimeFreeze)
                {
                    yield return null;
                }

                yield return PlayDialogue(step);

                yield return SwitchMember(step.SwitchToMember);

                ShowGuides(step, true);
                _swapped = false;

                if (_party != null)
                {
                    _party.Switched += OnSwitched;
                }

                ConditionStartedFrame = Time.frameCount;
                IsAwaitingCondition = true;
                bool guidesHidden = false;

                while (!IsDone(step))
                {
                    RaisePromptOverSkillWindow();

                    // 보상창(스킬 획득·증강 선택)이 떠 있는 동안에는 안내를 숨겨 창 위에 겹치지 않게 한다
                    bool hide = PlayerTime.RewardPaused && !_ownsTimeFreeze;

                    if (hide != guidesHidden)
                    {
                        guidesHidden = hide;

                        if (hide)
                        {
                            HideGuides();
                        }
                        else
                        {
                            ShowGuides(step);
                        }
                    }

                    yield return null;
                }

                Debug.Log($"[Tutorial] '{step.Label}' 완료 ({step.Condition}, {Time.frameCount - ConditionStartedFrame}프레임 만에)", this);
                IsAwaitingCondition = false;

                if (_party != null)
                {
                    _party.Switched -= OnSwitched;
                }

                HideGuides();
                // 플레이어가 직접 해낸 목표만 완료 표시를 띄운다 (대사만 있는 단계·강제 완료는 조용히 넘긴다)
                if (step.Condition != TutorialCondition.None && !_forceComplete) TutorialCompleteToast.Play();
                step.OnComplete?.Invoke();

                if (i + 1 < _steps.Length)
                {
                    yield return WaitForActionToFinish();
                }
            }

            if (_resumeAfterStageCleared > 0 && GameFlow.IsRecorded(_resumeAfterStageCleared)
                && !GameFlow.TryCompleteTutorial(out string error))
            {
                Debug.LogWarning($"[Tutorial] 완료 기록 저장 실패: {error}", this);
            }

            MinimapObjectiveTracker.ObjectiveOverride = null;
            CurrentIndex = -1;
            _routine = null;
            PlayerDamageGate.Blocked = false;
            Finished?.Invoke();
        }

        // 스킬창이 열려 있을 때 목표 안내를 스킬창 위에 표시한다.
        private Skill.SkillWindowToggle _skillWindow;
        private Canvas _promptCanvas;
        private int _promptBaseOrder;

        private void RaisePromptOverSkillWindow()
        {
            if (_skillWindow == null) _skillWindow = FindFirstObjectByType<Skill.SkillWindowToggle>();
            if (_promptCanvas == null && _prompt != null)
            {
                _promptCanvas = _prompt.GetComponentInChildren<Canvas>(true) ?? _prompt.GetComponentInParent<Canvas>(true);
                if (_promptCanvas != null) _promptBaseOrder = _promptCanvas.sortingOrder;
            }

            bool over = _skillWindow != null && _skillWindow.IsOpen;
            if (_promptCanvas != null) _promptCanvas.sortingOrder = over ? TutorialBubbleView.SkillWindowOverlayOrder : _promptBaseOrder;
        }

        // 방금 한 행동이 끝날 때까지 기다린다. 바로 다음 대사를 띄우면 시간이 멈추고 조작이 꺼져서, 막 시작한 스킬·회피가 안 나간 것처럼 보인다.
        // 단계를 끝낸 순간 하던 행동(공격·회피·스킬)과 슬로우 같은 시간 연출이 끝나는 첫 순간까지만 기다리고, 그 뒤 잠깐 두고 넘어간다.
        // 그 뒤에 새로 시작한 공격은 기다리지 않는다 (계속 때리고 있으면 영영 넘어가지 않던 문제).
        // 실제 시간으로 세되 일시정지·보상창 동안에는 세지 않는다
        private IEnumerator WaitForActionToFinish()
        {
            float waited = 0f;

            while (waited < _actionWaitLimit)
            {
                if (!GamePause.IsPaused && !PlayerTime.RewardPaused)
                {
                    IPartyMember current = _party != null ? _party.Current : null;
                    bool busy = current != null && current.IsBusy;
                    bool timeEffect = Time.timeScale < 0.99f || PlayerTime.IsExempt;

                    if (!busy && !timeEffect)
                    {
                        break;
                    }

                    waited += Time.unscaledDeltaTime;
                }

                yield return null;
            }

            float settled = 0f;

            while (settled < _settleAfterAction)
            {
                if (!GamePause.IsPaused && !PlayerTime.RewardPaused)
                {
                    settled += Time.unscaledDeltaTime;
                }

                yield return null;
            }
        }

        private IEnumerator PlayDialogue(TutorialStep step)
        {
            if (_dialogue == null || step.Lines == null || step.Lines.Length == 0)
            {
                yield break;
            }

            Freeze(step.FreezeDuringDialogue);
            _dialogueDone = false;
            _dialogue.DialogueFinished += OnDialogueFinished;
            _dialogue.StartDialogue(step.Speaker, step.Lines);

            Canvas dialogueCanvas = _dialogue.GetComponentInParent<Canvas>(true);
            string canvasInfo = dialogueCanvas == null ? "없음" : dialogueCanvas.name + (dialogueCanvas.isActiveAndEnabled ? " (켜짐)" : " (꺼짐)");
            Debug.Log("[Tutorial] 대사 시작 '" + step.Label + "' | 상태=" + _dialogue.State + " | 캔버스=" + canvasInfo + " | 대화창 활성=" + _dialogue.gameObject.activeInHierarchy, _dialogue);

            while (!_dialogueDone)
            {
                Keyboard keyboard = Keyboard.current;

                if (keyboard != null && keyboard[_advanceKey].wasPressedThisFrame)
                {
                    LastDialogueInputFrame = Time.frameCount;
                    _dialogue.Advance();
                }

                yield return null;
            }

            _dialogue.DialogueFinished -= OnDialogueFinished;
            Unfreeze();
        }

        // 지정한 캐릭터로 교체한다. 이전 캐릭터가 아직 퇴장 중이면 끝날 때까지 잠시 기다렸다가 다시 시도한다.
        private IEnumerator SwitchMember(int index)
        {
            if (index < 0 || _party == null || index >= _party.MemberCount)
            {
                yield break;
            }

            float giveUpAt = Time.unscaledTime + 3f;

            while (Time.unscaledTime < giveUpAt)
            {
                IPartyMember current = _party.Current;

                if (current == null || _party.IsDefeated)
                {
                    yield break;
                }

                if (_party.SwitchTo(index) || _party.Current != current)
                {
                    yield break;
                }

                // 이미 그 캐릭터를 조작 중이면 SwitchTo가 false를 돌려준다
                if (IsCurrentMember(index))
                {
                    yield break;
                }

                yield return null;
            }

            Debug.LogWarning($"[Tutorial] {index}번 캐릭터로 교체하지 못했습니다.", this);
        }

        private bool IsCurrentMember(int index)
        {
            FieldInfo field = typeof(PartyManager).GetField("_currentIndex", BindingFlags.NonPublic | BindingFlags.Instance);

            return field != null && (int)field.GetValue(_party) == index;
        }

        private bool IsDone(TutorialStep step)
        {
            if (_forceComplete)
            {
                return true;
            }

            switch (step.Condition)
            {
                case TutorialCondition.None:
                    return true;

                case TutorialCondition.ReachPoint:
                    return HasReachedPoint(step);

                case TutorialCondition.Swapped:
                    return _swapped;

                case TutorialCondition.Reported:
                    return !string.IsNullOrEmpty(step.ReportKey) && _reportedKey == step.ReportKey;

                default:
                    return true;
            }
        }

        private bool HasReachedPoint(TutorialStep step)
        {
            if (step.Point == null)
            {
                Debug.LogWarning($"[Tutorial] '{step.Label}' 단계에 Point가 없어 바로 넘어갑니다.", this);

                return true;
            }

            IPartyMember current = _party != null ? _party.Current : null;

            if (current == null || current.Transform == null)
            {
                return false;
            }

            return IsInsidePointArea(step, current.Transform.position);
        }

        // 구역(PointArea)이 있으면 Point 방향 기준 사각형 안인지, 없으면 반경 원 안인지 본다. 높이는 무시한다.
        private static bool IsInsidePointArea(TutorialStep step, Vector3 position)
        {
            if (step.PointArea.x > 0f && step.PointArea.y > 0f)
            {
                Vector3 local = step.Point.InverseTransformPoint(position);
                Vector3 scale = step.Point.lossyScale;
                local.x *= scale.x;
                local.z *= scale.z;

                return Mathf.Abs(local.x) <= step.PointArea.x * 0.5f && Mathf.Abs(local.z) <= step.PointArea.y * 0.5f;
            }

            Vector3 delta = position - step.Point.position;
            delta.y = 0f;

            return delta.sqrMagnitude <= step.PointRadius * step.PointRadius;
        }

#if UNITY_EDITOR
        // 씬 뷰에서 TutorialFlow를 선택하면 이동 단계의 도착 구역을 보여 준다
        private void OnDrawGizmosSelected()
        {
            if (_steps == null)
            {
                return;
            }

            Gizmos.color = new Color(0.78f, 0.62f, 0.98f, 0.8f);

            foreach (TutorialStep step in _steps)
            {
                if (step == null || step.Condition != TutorialCondition.ReachPoint || step.Point == null)
                {
                    continue;
                }

                if (step.PointArea.x > 0f && step.PointArea.y > 0f)
                {
                    Gizmos.matrix = Matrix4x4.TRS(step.Point.position, Quaternion.Euler(0f, step.Point.eulerAngles.y, 0f), Vector3.one);
                    Gizmos.DrawWireCube(Vector3.up * 1.5f, new Vector3(step.PointArea.x, 3f, step.PointArea.y));
                    Gizmos.matrix = Matrix4x4.identity;
                }
                else
                {
                    Gizmos.DrawWireSphere(step.Point.position, step.PointRadius);
                }
            }
        }
#endif

        private SoundEntry _guideVoiceEntry;

        private void PlayGuideVoice(AudioClip clip)
        {
            if (clip == null) return;
            _guideVoiceEntry ??= new SoundEntry { Key = SoundKey.None, CustomChannel = SoundChannel.Ui, Cooldown = 0f, MaxInstances = 1 };
            _guideVoiceEntry.Clips = new[] { clip };
            AudioManager.Play(_guideVoiceEntry);
        }

        // playVoice는 단계에서 처음 띄울 때만 true다. 보상창 때문에 숨겼다가 다시 띄울 때는 음성을 반복하지 않는다
        private void ShowGuides(TutorialStep step, bool playVoice = false)
        {
            if (_prompt != null)
            {
                // 키 안내는 말풍선 안에 넣으므로 아래 안내 칸은 띄우지 않는다. 목표는 HUD "다음 목적지"로 간다
                _prompt.Show(null, _objectiveOverride ?? step.Objective);
            }

            if (_guideBubble != null && !string.IsNullOrWhiteSpace(step.Prompt))
            {
                string line = !string.IsNullOrWhiteSpace(_guideOverride) ? _guideOverride : step.GuideDialogue;
                if (string.IsNullOrWhiteSpace(line) && step.Lines != null)
                {
                    // 행동 지시는 보통 대사 마지막 줄이라 뒤에서부터 찾는다
                    for (int i = step.Lines.Length - 1; i >= 0; i--)
                    {
                        string candidate = NpcDialogueView.StripEmotionTags(step.Lines[i]);
                        if (!string.IsNullOrWhiteSpace(candidate) && !candidate.StartsWith("대리:", StringComparison.Ordinal))
                        { line = candidate; break; }
                    }
                }
                _guideBubble.ShowPinned(step.Speaker, line, _inputPromptOverride ?? step.Prompt);
                if (playVoice && !string.IsNullOrWhiteSpace(line)) PlayGuideVoice(step.GuideVoice);
            }

            if (_marker != null)
            {
                bool usePoint = step.Condition == TutorialCondition.ReachPoint && step.Point != null;
                bool useMarker = usePoint || _markerOverride.HasValue;

                if (usePoint)
                {
                    _marker.position = step.Point.position;
                }
                else if (_markerOverride.HasValue)
                {
                    _marker.position = _markerOverride.Value;
                }

                _marker.gameObject.SetActive(useMarker);
            }
        }

        // 이동 단계가 아니어도 가야 할 곳(예: 태울 덩굴)을 미니맵·바닥 목표로 보여 준다. null이면 끈다. 다음 단계로 가면 꺼진다
        public void SetGuideMarker(Vector3? position)
        {
            _markerOverride = position;
            if (IsAwaitingCondition && CurrentStep != null) ShowGuides(CurrentStep);
        }

        private void HideGuides()
        {
            if (_guideBubble != null) _guideBubble.Hide();
            if (_prompt != null)
            {
                _prompt.Hide();
            }

            if (_marker != null)
            {
                _marker.gameObject.SetActive(false);
            }
        }

        private void Freeze(TutorialFreeze mode)
        {
            if (mode == TutorialFreeze.None || _frozen)
            {
                return;
            }

            _frozen = true;

            if (_party != null)
            {
                _party.SetControlEnabled(false);
            }

            // 보상창이 이미 시간을 멈춰 둔 경우에는 건드리지 않는다 (끝날 때 남의 정지를 풀지 않기 위해).
            if (mode == TutorialFreeze.Full && !PlayerTime.RewardPaused)
            {
                _previousTimeScale = Time.timeScale;
                PlayerTime.RewardPaused = true;
                Time.timeScale = 0f;
                _ownsTimeFreeze = true;
            }
        }

        private void Unfreeze()
        {
            if (!_frozen)
            {
                return;
            }

            _frozen = false;

            if (_ownsTimeFreeze)
            {
                PlayerTime.RewardPaused = false;
                Time.timeScale = _previousTimeScale;
                _ownsTimeFreeze = false;
            }

            if (_party != null)
            {
                _party.SetControlEnabled(true);
            }
        }

        private void OnDialogueFinished()
        {
            _dialogueDone = true;
        }

        private void OnSwitched(IPartyMember previous, IPartyMember next)
        {
            if (!previous.IsDead) _swapped = true;
        }

        // 컴포넌트를 처음 붙일 때 기본값을 채운다.
        private void Reset()
        {
            FillDefaultSteps();
        }

        // 현재 기획 흐름의 대사·안내를 기본값으로 채운다. 이후 문구는 인스펙터에서 자유롭게 고친다.
        // 주의: 이미 고친 문구가 있으면 모두 덮어쓴다.
        [ContextMenu("기본 단계 채우기 (기존 문구 덮어씀)")]
        public void FillDefaultSteps()
        {
            // 대사 앞에 "대리: "를 붙이면 그 줄은 대리가 말한다. 이름이 없는 줄은 Speaker(부장님)가 말한다.
            _steps = new[]
            {
                new TutorialStep
                {
                    Label = "1 이동",
                    Lines = new[] { "WASD로 이동해 봐.", "대리: 네!" },
                    Prompt = "WASD로 이동하기",
                    Objective = "표시 지점으로 이동하기",
                    Condition = TutorialCondition.ReachPoint,
                    PointArea = new Vector2(30f, 10f),
                },
                new TutorialStep
                {
                    Label = "2 공격 (몬스터 웨이브 시작은 OnStart에 연결)",
                    Lines = new[] { "몬스터가 나타났어!", "대리: 앗, 진짜네요!", "마우스 왼쪽 클릭으로 공격해 봐." },
                    Prompt = "마우스 왼쪽 클릭으로 공격",
                    Objective = "마물 처치하기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "EnemyKilled",
                },
                new TutorialStep
                {
                    Label = "3 회피",
                    Lines = new[] { "이번엔 피하는 법이야.", "마우스 오른쪽 클릭으로 회피해 봐.", "대리: 알겠습니다." },
                    Prompt = "마우스 오른쪽 클릭으로 회피",
                    Objective = "회피 동작 1회 연습하기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "Dodged",
                },
                new TutorialStep
                {
                    Label = "4 교체 시범",
                    Lines = new[] { "잠깐 멈춰 봐. 내가 시범 보여줄게.", "C를 눌러서 나와 교체해 봐.", "대리: 부장님, 부탁드려요!" },
                    Prompt = "C로 캐릭터 교체",
                    Objective = "캐릭터 교체하기",
                    Condition = TutorialCondition.Swapped,
                },
                new TutorialStep
                {
                    Label = "5 교체 후 공격·회피",
                    Lines = new[] { "방금 했던 걸 내가 해 볼게. 공격하고, 피해 봐.", "대리: 잘 보고 있을게요." },
                    Prompt = "공격 후 회피하기",
                    Objective = "공격 1회 + 회피 1회",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "BAttackAndDodge",
                },
                new TutorialStep
                {
                    Label = "6 원거리 마물·적 고정 (1번 웨이브, 대사 후 대리로 교체)",
                    Lines = new[] { "앗, 다른 몬스터가 다가온다!", "대리: 저 멀리 있는 건 뭐죠?", "원거리 마물이야. 이번엔 네가 앞장서. 필요하면 휠 클릭으로 대상을 고정할 수 있어. 앞쪽 마물을 처치해 봐!" },
                    SwitchToMember = 0,
                    Prompt = "휠 클릭으로 마물 고정 / 해제",
                    Objective = "앞쪽 마물 무리 처치하기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "Wave1Cleared",
                },
                new TutorialStep
                {
                    Label = "7 처리반 보상 받기 (1번 웨이브 스킬 획득 뒤)",
                    Lines = new[] { "처리반이 도착했네. 싸움이 끝나면 저렇게 보상을 줘.", "대리: 가서 받아 올게요!" },
                    Prompt = "처리반에게 다가가 F로 대화",
                    Objective = "처리반 보상 받기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "AugmentTaken",
                },
                new TutorialStep
                {
                    Label = "8 스킬창 열기",
                    Lines = new[] { "아까 마법도 하나 배웠지?", "대리: 네, 뭔가 새로 생긴 것 같아요.", "K를 눌러서 스킬창을 열어 봐. 배운 마법이 가운데에 있어." },
                    Prompt = "K로 스킬창 열기",
                    Objective = "스킬창 열기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "SkillWindowOpened",
                },
                new TutorialStep
                {
                    Label = "9 스킬창 확인 후 닫기",
                    Prompt = "K로 스킬창 닫기",
                    Objective = "배운 스킬 확인하기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "SkillWindowClosed",
                },
                new TutorialStep
                {
                    Label = "10 첫 스킬 사용",
                    Lines = new[] { "좋아. 이제 Q를 눌러서 직접 써 봐.", "대리: 해 볼게요!" },
                    Prompt = "Q로 스킬 사용",
                    Objective = "스킬 1회 사용하기",
                    Condition = TutorialCondition.Reported,
                    ReportKey = "SkillUsed",
                },
            };
        }
    }
}
