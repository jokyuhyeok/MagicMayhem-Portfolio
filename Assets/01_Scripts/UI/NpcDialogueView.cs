using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace UI
{
    // 처리반 NPC 표시 상태.
    public enum NpcTalkState
    {
        // 아무것도 표시하지 않는다.
        Hidden,

        // 먼 거리: 작은 말풍선만 보인다. F 안내는 없다.
        Far,

        // 상호작용 거리 안: 같은 말풍선 위에 F 안내가 보인다.
        Near,

        // 대화 중: 머리 위 표시를 숨기고 하단 대화창을 보인다.
        Talking,
    }

    // 처리반 말풍선·F 안내·하단 대화창의 표시만 담당한다.
    // 게임 정지, 카메라 고정, 보상 지급 같은 규칙은 넣지 않는다. 기능 담당자는 아래 public 메서드만 호출하면 된다.
    // 게임이 멈춰 있어도 글자 출력이 진행되도록 unscaled 시간을 쓴다.
    public class NpcDialogueView : MonoBehaviour
    {
        [Serializable]
        private class Preset
        {
            [FormerlySerializedAs("label")] public string Label;
            [FormerlySerializedAs("bubble"), TextArea] public string Bubble;
            [FormerlySerializedAs("prompt")] public string Prompt;
            [FormerlySerializedAs("speaker")] public string Speaker;
            [FormerlySerializedAs("lines"), TextArea] public string[] Lines;
        }

        // 대화창 옆 캐릭터 영상 하나와 그 화자 이름
        [Serializable]
        private class SpeakerVideo
        {
            [Tooltip("이 영상의 화자 이름. 앞부분만 맞으면 된다 (부장 = 부장님)")]
            public string Name;

            [Tooltip("캐릭터 영상 오브젝트 (CharacterVideo). 그 아래 그림 전체가 회색 처리된다")]
            public GameObject Root;
        }

        [Header("머리 위 말풍선")]
        [SerializeField] private RectTransform _bubble;
        [SerializeField] private TMP_Text _bubbleText;
        [SerializeField] private GameObject _prompt;
        [SerializeField] private TMP_Text _promptText;

        [Header("따라갈 대상 (비우면 프리팹에 놓인 위치 그대로)")]
        [SerializeField] private Transform _target;
        [SerializeField] private Vector3 _worldOffset = new Vector3(0f, 2.2f, 0f);
        [SerializeField] private Camera _camera;

        [Header("거리 자동 판정 (선택. 둘 다 연결하면 먼 거리/접근을 스스로 바꾼다)")]
        [SerializeField] private Transform _player;
        [SerializeField] private float _nearDistance = 3f;

        [Header("하단 대화창")]
        [SerializeField] private GameObject _window;
        [SerializeField] private TMP_Text _speakerText;
        [SerializeField] private TMP_Text _lineText;
        [SerializeField] private GameObject _continueHint;
        [SerializeField] private Graphic _continueMark;
        [SerializeField] private float _charsPerSecond = 30f;

        [Header("화자 영상 (대화창 양옆)")]
        [Tooltip("말하는 사람의 영상은 원래 색, 나머지는 회색으로 보인다. 목록에 없는 화자(처리반 등)가 말할 때는 모두 원래 색.")]
        [SerializeField] private SpeakerVideo[] _speakerVideos;
        [SerializeField] private Color _inactiveTint = new Color(0.42f, 0.42f, 0.46f, 1f);

        [Header("대화 중 숨길 화면")]
        [Tooltip("대화창이 반투명이라 아래 전투 HUD(HP 카드·스킬 칸)가 비쳐 보인다. 켜 두면 대화하는 동안 HUD를 숨긴다.")]
        [SerializeField] private bool _hideCombatHud = true;

        [Header("승인된 문구")]
        [SerializeField] private Preset[] _presets;

        [Header("미리보기")]
        [Tooltip("켜 두면 1(먼 거리) 2(접근) 3(다음 문구) 0(숨김) F(대화/넘기기) 키로 외형만 미리 본다. 실제 NPC를 연결한 뒤에는 끈다.")]
        [SerializeField] private bool _previewKeys = true;

        // 대사에 넣는 표정 태그. "{웃음}"은 그 줄의 화자, "{대리:수줍}"은 이름을 적은 캐릭터의 표정이다. 화면에는 보이지 않는다
        private static readonly Regex s_emotionTag =
            new Regex(@"\{(?:(?<who>[^{}:]+):)?(?<emotion>기본|화남|웃음|수줍|피곤)\}\s*");

        // 지금 줄에 적힌 표정 태그. Who가 비어 있으면 화자의 표정이다
        private readonly List<(string Who, NpcDialogueEmotion Emotion)> _lineTags = new();

        private int _presetIndex = -1;
        private string[] _lines;
        private string _defaultSpeaker;
        private string _currentSpeaker;
        private int _lineIndex;
        private float _visibleChars;
        private int _totalChars;
        private CanvasGroup _hudGroup;
        private bool _hudHidden;

        public NpcTalkState State { get; private set; } = NpcTalkState.Hidden;

        // 현재 문장을 한 글자씩 출력하는 중이면 true.
        public bool IsTyping { get; private set; }

        // 지금 대사를 말하는 사람 이름 ("대리: " 같은 접두어로 바뀐 화자 포함)
        public string CurrentSpeaker => _currentSpeaker;

        // 마지막 대사에서 F를 눌러 대화가 끝났을 때 한 번 발생한다. 증강 선택창 열기 등을 여기에 연결한다.
        public event Action DialogueFinished;

        // 대화창에 새 대사가 나올 때 발생한다. (대사 번호, 대사 문장)
        public event Action<int, string> LineShown;


        private void Awake()
        {
            if (_presets != null && _presets.Length > 0)
            {
                ApplyPreset(0);
            }

            NpcTalkState initial = _previewKeys ? NpcTalkState.Far : NpcTalkState.Hidden;
            State = initial == NpcTalkState.Hidden ? NpcTalkState.Far : NpcTalkState.Hidden; // 아래 SetState가 반드시 적용되게 함
            SetState(initial);
        }

        // 말풍선이 따라갈 NPC와(선택) 거리 판정에 쓸 플레이어를 연결한다.
        public void SetTarget(Transform target, Transform player = null)
        {
            _target = target;
            _player = player;
        }

        // 말풍선 문구와 F 안내 문구를 직접 지정한다.
        public void SetBubble(string bubble, string prompt)
        {
            if (_bubbleText != null)
            {
                _bubbleText.text = bubble;
            }

            if (_promptText != null)
            {
                _promptText.text = prompt;
            }
        }

        // 인스펙터의 '승인된 문구' 목록에서 하나를 골라 말풍선·안내·대사를 준비한다.
        public void ApplyPreset(int index)
        {
            if (_presets == null || index < 0 || index >= _presets.Length)
            {
                return;
            }

            _presetIndex = index;
            SetBubble(_presets[index].Bubble, _presets[index].Prompt);
        }

        public void SetState(NpcTalkState state)
        {
            if (state == State)
            {
                return;
            }

            State = state;
            bool overhead = state == NpcTalkState.Far || state == NpcTalkState.Near;

            if (_bubble != null)
            {
                _bubble.gameObject.SetActive(overhead);
            }

            if (_prompt != null)
            {
                _prompt.SetActive(state == NpcTalkState.Near);
            }

            if (_window != null)
            {
                _window.SetActive(state == NpcTalkState.Talking);
            }

            SetCombatHudHidden(_hideCombatHud && state == NpcTalkState.Talking);
        }

        private void OnDisable()
        {
            SetCombatHudHidden(false);
        }

        // 전투 HUD를 투명하게 숨기거나 되돌린다. HUD 코드는 건드리지 않고, HUD 맨 위에 CanvasGroup을 붙여 투명도만 바꾼다.
        private void SetCombatHudHidden(bool hidden)
        {
            // 편집 모드에서 부르면 CanvasGroup이 씬에 저장되어 플레이 시작부터 HUD가 안 보인다
            if (hidden == _hudHidden || !Application.isPlaying)
            {
                return;
            }

            if (hidden && _hudGroup == null)
            {
                CombatHudView hud = FindFirstObjectByType<CombatHudView>(FindObjectsInactive.Include);

                if (hud == null)
                {
                    return;
                }

                GameObject root = hud.transform.root.gameObject;

                if (!root.TryGetComponent(out _hudGroup))
                {
                    _hudGroup = root.AddComponent<CanvasGroup>();
                }
            }

            _hudHidden = hidden;

            if (_hudGroup != null)
            {
                _hudGroup.alpha = hidden ? 0f : 1f;
            }
        }

        // 지금 고른 승인 문구로 대화를 시작한다.
        public void StartDialogue()
        {
            if (_presets == null || _presetIndex < 0 || _presetIndex >= _presets.Length)
            {
                return;
            }

            StartDialogue(_presets[_presetIndex].Speaker, _presets[_presetIndex].Lines);
        }

        // 화자와 대사 목록을 직접 넘겨 대화를 시작한다. 머리 위 표시는 숨겨지고 하단 대화창이 열린다.
        // 대사 앞에 "대리: 네!"처럼 이름과 쌍점을 붙이면 그 줄만 화자가 바뀐다. 이름이 없는 줄은 speaker가 말한다.
        public void StartDialogue(string speaker, string[] lines)
        {
            if (lines == null || lines.Length == 0)
            {
                return;
            }

            _lines = lines;
            _lineIndex = 0;
            _defaultSpeaker = speaker;

            SetState(NpcTalkState.Talking);
            _currentSpeaker = speaker;
            ShowLine();
        }

        // "이름: 본문" 형식이면 이름과 본문을 나눈다. 이름은 6글자 이하, 띄어쓰기 없을 때만 화자로 본다.
        private static void SplitSpeaker(string raw, string fallback, out string speaker, out string text)
        {
            speaker = fallback;
            text = raw ?? string.Empty;
            int colon = text.IndexOf(':');

            if (colon <= 0 || colon > 6)
            {
                return;
            }

            string name = text.Substring(0, colon).Trim();

            if (name.Length == 0 || name.IndexOf(' ') >= 0)
            {
                return;
            }

            speaker = name;
            text = text.Substring(colon + 1).TrimStart();
        }

        // 대사에서 표정 태그를 뺀 문장. 대사를 대화창 밖(안내 말풍선 등)에 쓸 때 부른다
        public static string StripEmotionTags(string line)
        {
            return string.IsNullOrEmpty(line) ? line : s_emotionTag.Replace(line, string.Empty);
        }

        // 지금 줄에서 이 캐릭터가 지을 표정. 태그가 없으면 false
        public bool TryGetLineEmotion(string characterName, out NpcDialogueEmotion emotion)
        {
            emotion = NpcDialogueEmotion.Idle;

            if (string.IsNullOrEmpty(characterName))
            {
                return false;
            }

            foreach ((string who, NpcDialogueEmotion tagged) in _lineTags)
            {
                string target = string.IsNullOrEmpty(who) ? _currentSpeaker : who;

                if (!string.IsNullOrEmpty(target) && target.StartsWith(characterName, StringComparison.Ordinal))
                {
                    emotion = tagged;

                    return true;
                }
            }

            return false;
        }

        private void ReadEmotionTags(string line)
        {
            _lineTags.Clear();

            foreach (Match match in s_emotionTag.Matches(line))
            {
                _lineTags.Add((match.Groups["who"].Value.Trim(), ToEmotion(match.Groups["emotion"].Value)));
            }
        }

        private static NpcDialogueEmotion ToEmotion(string tag)
        {
            switch (tag)
            {
                case "화남":
                    return NpcDialogueEmotion.Angry;
                case "웃음":
                    return NpcDialogueEmotion.Laugh;
                case "수줍":
                    return NpcDialogueEmotion.Shine;
                case "피곤":
                    return NpcDialogueEmotion.Tired;
                default:
                    return NpcDialogueEmotion.Idle;
            }
        }

        private static bool IsSpeaker(SpeakerVideo video, string speaker)
        {
            return video != null && !string.IsNullOrEmpty(video.Name) && !string.IsNullOrEmpty(speaker)
                && speaker.StartsWith(video.Name, StringComparison.Ordinal);
        }

        // 말하는 사람의 영상은 원래 색, 다른 사람의 영상은 회색으로 둔다.
        // 영상 쪽 코드(CharacterProfileVideoView)가 그림 색(투명도)을 직접 바꾸므로, 그와 겹치지 않는 CanvasRenderer 색으로 칠한다.
        // 영상 그림은 재생을 시작할 때 만들어지므로 대화 중에는 매 프레임 다시 칠한다.
        private void TintSpeakerVideos()
        {
            if (_speakerVideos == null || _speakerVideos.Length == 0)
            {
                return;
            }

            bool listed = false;

            foreach (SpeakerVideo video in _speakerVideos)
            {
                listed |= IsSpeaker(video, _currentSpeaker);
            }

            foreach (SpeakerVideo video in _speakerVideos)
            {
                if (video == null || video.Root == null)
                {
                    continue;
                }

                Color tint = !listed || IsSpeaker(video, _currentSpeaker) ? Color.white : _inactiveTint;

                foreach (Graphic graphic in video.Root.GetComponentsInChildren<Graphic>(true))
                {
                    graphic.canvasRenderer.SetColor(tint);
                }
            }
        }

        // F 입력 한 번. 출력 중이면 문장 전체를 즉시 보여 주고, 출력이 끝난 뒤면 다음 대사로 넘어간다.
        public void Advance()
        {
            if (State != NpcTalkState.Talking || _lines == null)
            {
                return;
            }

            if (IsTyping)
            {
                CompleteLine();

                return;
            }

            // 다음 줄로 넘기거나 대화를 닫을 때 키보드 엔터 소리
            AudioManager.Play(SoundKey.UiDialogueNext);
            _lineIndex++;

            if (_lineIndex < _lines.Length)
            {
                ShowLine();

                return;
            }

            _lines = null;
            SetState(NpcTalkState.Hidden);
            DialogueFinished?.Invoke();
        }

        private void Update()
        {
            if (_previewKeys)
            {
                HandlePreviewKeys();
            }

            if (_target != null && _player != null && (State == NpcTalkState.Far || State == NpcTalkState.Near))
            {
                bool near = Vector3.Distance(_target.position, _player.position) <= _nearDistance;
                SetState(near ? NpcTalkState.Near : NpcTalkState.Far);
            }

            UpdateBubble();
            UpdateTyping();

            if (State == NpcTalkState.Talking)
            {
                TintSpeakerVideos();
            }
        }

        private void UpdateBubble()
        {
            if (_bubble == null || !_bubble.gameObject.activeSelf)
            {
                return;
            }

            if (_target == null)
            {
                return;
            }

            Camera cam = _camera != null ? _camera : Camera.main;

            if (cam == null)
            {
                return;
            }

            Vector3 screen = cam.WorldToScreenPoint(_target.position + _worldOffset);

            if (screen.z <= 0f)
            {
                // 카메라 뒤에 있으면 화면 밖으로 보낸다.
                _bubble.position = new Vector3(-10000f, -10000f, 0f);

                return;
            }

            _bubble.position = new Vector3(screen.x, screen.y, 0f);
        }

        private void UpdateTyping()
        {
            if (State != NpcTalkState.Talking || _lineText == null)
            {
                return;
            }

            if (IsTyping)
            {
                _visibleChars += _charsPerSecond * Time.unscaledDeltaTime;
                _lineText.maxVisibleCharacters = Mathf.Min(_totalChars, Mathf.FloorToInt(_visibleChars));

                if (_visibleChars >= _totalChars)
                {
                    CompleteLine();
                }
            }
            else if (_continueMark != null)
            {
                Color color = _continueMark.color;
                color.a = 0.35f + 0.65f * Mathf.PingPong(Time.unscaledTime * 1.6f, 1f);
                _continueMark.color = color;
                // "다음" 화살표가 오른쪽으로 살짝 까딱인다
                RectTransform mark = _continueMark.rectTransform;
                if (!_continueMarkBaseSet) { _continueMarkBase = mark.anchoredPosition; _continueMarkBaseSet = true; }
                mark.anchoredPosition = _continueMarkBase + new Vector2(Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) * 5f, 0f);
            }
        }

        private Vector2 _continueMarkBase;
        private bool _continueMarkBaseSet;

        private void ShowLine()
        {
            IsTyping = true;
            _visibleChars = 0f;
            // 태그에도 쌍점이 들어가므로 화자를 나누기 전에 태그를 뺀다
            string raw = _lines[_lineIndex] ?? string.Empty;
            ReadEmotionTags(raw);
            SplitSpeaker(StripEmotionTags(raw), _defaultSpeaker, out string speaker, out string text);

            if (_speakerText != null)
            {
                _speakerText.text = speaker;
            }

            _currentSpeaker = speaker;
            TintSpeakerVideos();

            if (_lineText != null)
            {
                _lineText.text = System.Text.RegularExpressions.Regex.Replace(text, @" (\S{1,2})$", "\u00A0$1"); // 마지막 한두 글자만 다음 줄로 떨어지지 않게
                _lineText.maxVisibleCharacters = 0;
                _lineText.ForceMeshUpdate();
                _totalChars = _lineText.textInfo.characterCount;
            }
            else
            {
                _totalChars = 0;
            }

            if (_continueHint != null)
            {
                _continueHint.SetActive(false);
            }

            LineShown?.Invoke(_lineIndex, text);
        }

        private void CompleteLine()
        {
            IsTyping = false;

            if (_lineText != null)
            {
                _lineText.maxVisibleCharacters = _totalChars;
            }

            if (_continueHint != null)
            {
                _continueHint.SetActive(true);
            }
        }

        private void HandlePreviewKeys()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame)
            {
                SetState(NpcTalkState.Far);
            }
            else if (keyboard.digit2Key.wasPressedThisFrame)
            {
                SetState(NpcTalkState.Near);
            }
            else if (keyboard.digit3Key.wasPressedThisFrame && _presets != null && _presets.Length > 0)
            {
                ApplyPreset((_presetIndex + 1) % _presets.Length);
                SetState(NpcTalkState.Near);
            }
            else if (keyboard.digit0Key.wasPressedThisFrame)
            {
                SetState(NpcTalkState.Hidden);
            }
            else if (keyboard.fKey.wasPressedThisFrame)
            {
                if (State == NpcTalkState.Near)
                {
                    StartDialogue();
                }
                else if (State == NpcTalkState.Talking)
                {
                    Advance();
                }
            }
        }
    }
}
