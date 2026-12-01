using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 조작을 막지 않는 왼쪽 대사. 튜토리얼 안내는 고정하고 기믹 대사는 시간이 지나면 넘긴다.
    public class TutorialBubbleView : MonoBehaviour
    {
        internal const int SkillWindowOverlayOrder = 170;

        [SerializeField] private string _bossName = "부장";
        [SerializeField] private Sprite _bossPortrait;
        [SerializeField] private Sprite _assistantPortrait;
        [SerializeField] private bool _showSpeakerName; // 안내는 부장만 말하므로 기본은 이름표를 숨김
        private Image _portrait;
        private Sprite _templatePortrait;
        [Header("배치 (1920x1080 기준)")]
        [SerializeField] private Vector2 _topLeftPosition = new(36f, -330f);
        [SerializeField] private Vector2 _skillWindowTopLeftPosition = new(54f, -155f);
        [SerializeField, Min(120f)] private float _bubbleWidth = 470f;
        [SerializeField] private int _sortingOrder = 15;
        [Header("시간")]
        [SerializeField, Min(0.5f)] private float _minLineSeconds = 2.6f;
        [SerializeField, Min(0f)] private float _secondsPerChar = 0.07f;

        private Canvas _canvas;
        private RectTransform _root;
        private CanvasGroup _group;
        private TMP_Text _name;
        private TMP_Text _text;
        private RectTransform _bubble;
        private RectTransform _portraitRect;
        private string _defaultSpeaker;
        private string[] _lines;
        private int _lineIndex = -1;
        private float _lineTimeLeft;
        private float _pop;
        private bool _pinned;
        public bool IsShowing => _lines != null;

        // 말풍선 셰이더의 본문 왼쪽은 전체 이미지의 26/384 지점에서 시작한다.
        private float ContentLeftPadding => Mathf.Ceil(_bubbleWidth * (26f / 384f)) + 14f;

        public static TutorialBubbleView CreateRuntime()
        {
            var go = new GameObject("TutorialBubble");
            return go.AddComponent<TutorialBubbleView>();
        }

        public void Play(string speaker, string[] lines)
        {
            if (lines == null || lines.Length == 0) return;
            EnsureBuilt();
            _pinned = false;
            _defaultSpeaker = string.IsNullOrEmpty(speaker) ? _bossName : speaker;
            _lines = lines;
            _lineIndex = -1;
            TutorialGuideStyle.Keys(_bubble, _text, null, ContentLeftPadding);
            NextLine();
        }

        // 튜토리얼 안내: 대사 한 줄을 고정해 띄우고, prompt에 키가 있으면(예: "WASD로 이동하기") 말풍선 안 왼쪽에 키 그림을 같이 보인다
        public void ShowPinned(string speaker, string line, string prompt = null)
        {
            if (string.IsNullOrWhiteSpace(line)) { Hide(); return; }
            Play(speaker, new[] { line });
            TutorialGuideStyle.Keys(_bubble, _text, prompt, ContentLeftPadding);
            UpdateLayout();
            _pinned = true;
        }

        private void UpdateLayout()
        {
            RectTransform textRect = _text.rectTransform;
            float horizontalPadding = textRect.offsetMin.x - textRect.offsetMax.x;
            float verticalPadding = textRect.offsetMin.y - textRect.offsetMax.y;
            float preferredWidth = Mathf.Ceil(_text.GetPreferredValues().x + horizontalPadding);
            float width = Mathf.Clamp(preferredWidth, Mathf.Min(300f, _bubbleWidth), _bubbleWidth);
            float textWidth = Mathf.Max(1f, width - horizontalPadding);
            float height = Mathf.Max(100f, Mathf.Ceil(_text.GetPreferredValues(_text.text, textWidth, 0f).y + verticalPadding));
            _bubble.sizeDelta = new Vector2(width, height);
            Vector2 position = _portraitRect.anchoredPosition;
            position.y = _bubble.anchoredPosition.y - (height - _portraitRect.rect.height) * 0.5f;
            _portraitRect.anchoredPosition = position;
        }

        public void Hide()
        {
            _lines = null;
            _lineIndex = -1;
            _pinned = false;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        private void Awake() => EnsureBuilt();

        private void EnsureBuilt()
        {
            if (_root != null) return;
            var canvasObject = new GameObject("TutorialBubbleCanvas", typeof(RectTransform));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = _sortingOrder;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _group = canvasObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            _group.interactable = false;
            GameObject template = Resources.Load<GameObject>("TutorialChatBubble");
            if (template == null) throw new System.InvalidOperationException("TutorialChatBubble 프리팹이 없습니다.");
            _root = Instantiate(template, canvasObject.transform, false).GetComponent<RectTransform>();
            _root.name = "Bubble";
            _root.anchorMin = _root.anchorMax = new Vector2(0f, 1f);
            _root.pivot = new Vector2(0f, 1f);
            _root.anchoredPosition = _topLeftPosition;
            _bubble = (RectTransform)_root.Find("Panel");
            _text = _bubble.Find("Text").GetComponent<TMP_Text>();
            _name = _root.Find("Speaker/Name").GetComponent<TMP_Text>();
            _root.Find("Speaker").gameObject.SetActive(_showSpeakerName);
            _portraitRect = (RectTransform)_root.Find("Portrait");
            _portrait = _portraitRect.Find("ArtMask/Art").GetComponent<Image>();
            _templatePortrait = _portrait.sprite;
            _text.font = _name.font = TutorialGuideStyle.Font();
            _root.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_lines == null || _root == null) return;
            if (s_skillWindow == null) s_skillWindow = FindFirstObjectByType<Skill.SkillWindowToggle>();

            bool skillWindowOpen = s_skillWindow != null && s_skillWindow.isActiveAndEnabled && s_skillWindow.IsOpen;
            _root.anchoredPosition = skillWindowOpen ? _skillWindowTopLeftPosition : _topLeftPosition;
            _canvas.sortingOrder = skillWindowOpen ? SkillWindowOverlayOrder : _sortingOrder;

            bool hidden = ShouldHide(skillWindowOpen);
            _group.alpha = hidden ? 0f : 1f;
            if (hidden) return;
            if (_pop < 1f)
            {
                _pop = Mathf.Min(1f, _pop + Time.unscaledDeltaTime * 6f);
                float scale = 1f + 0.025f * Mathf.Sin(_pop * Mathf.PI);
                _bubble.localScale = new Vector3(scale, scale, 1f);
            }
            if (_pinned) return;
            _lineTimeLeft -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_lineTimeLeft <= 0f) NextLine();
        }

        private void NextLine()
        {
            _lineIndex++;
            if (_lines == null || _lineIndex >= _lines.Length) { Hide(); return; }
            // {웃음}, {대리:수줍} 같은 표정 태그는 대화창 전용이라 말풍선에서는 지운다
            string line = NpcDialogueView.StripEmotionTags(_lines[_lineIndex] ?? string.Empty);
            string speaker = _defaultSpeaker;
            int colon = line.IndexOf(':');
            if (colon > 0 && colon <= 6)
            {
                speaker = line.Substring(0, colon).Trim();
                line = line.Substring(colon + 1).Trim();
            }
            bool assistant = speaker.StartsWith("대리", System.StringComparison.Ordinal);
            Sprite face = assistant ? _assistantPortrait : _bossPortrait;
            if (face == null && !assistant) face = Resources.Load<Sprite>("TutorialBossPortrait"); // 부장 대화 영상에서 뜬 얼굴
            if (face == null) face = HudPortrait(assistant ? "CharCard_A" : "CharCard_B");
            _portrait.sprite = face != null ? face : _templatePortrait;
            _portrait.enabled = _portrait.sprite != null;
            _name.text = speaker;
            // 한글 낱말이 말풍선 오른쪽에서 중간에 끊기지 않도록 묶는다.
            // 마지막 낱말이 한두 글자("봐." 등)면 앞 낱말과 붙여 혼자 다음 줄로 떨어지지 않게 한다.
            _text.text = Regex.Replace(Regex.Replace(line, @" (\S{1,2})$", "\u00A0$1"), @"[가-힣]+", "<nobr>$0</nobr>");
            UpdateLayout();
            _lineTimeLeft = Mathf.Max(_minLineSeconds, line.Length * _secondsPerChar);
            _pop = 0f;
            _root.gameObject.SetActive(true);
        }

        private static bool ShouldHide(bool skillWindowOpen)
        {
            if (Time.timeScale <= 0f || PlayerTime.RewardPaused || GamePause.IsPaused || GamePause.IsPartyDefeated) return true;
            // 스킬창은 튜토리얼이 열어 보라고 시키는 창이라, 열려 있어도 안내(닫는 법)는 보여 준다
            return CursorManager.Instance != null && CursorManager.Instance.IsUiOpen && !skillWindowOpen;
        }

        private static Skill.SkillWindowToggle s_skillWindow;

        // 초상화를 따로 넣지 않았으면 전투 HUD의 캐릭터 초상화(대리 = A, 부장 = B)를 가져다 쓴다
        private static Sprite HudPortrait(string card)
        {
            CombatHudView hud = FindFirstObjectByType<CombatHudView>(FindObjectsInactive.Include);
            Transform portrait = hud != null ? hud.transform.Find("PlayerStatus/" + card + "/Portrait_Preview") : null;
            return portrait != null && portrait.TryGetComponent(out Image image) ? image.sprite : null;
        }
    }
}
