using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;

namespace UI
{
    // 대화창 캐릭터 영상의 표정.
    public enum NpcDialogueEmotion
    {
        Idle,
        Angry,
        Laugh,
        Shine,
        Tired,
    }

    // 하단 대화창이 열려 있는 동안 말하는 캐릭터(Mono) 영상을 틀어 준다.
    // 표시(영상 두 겹 크로스페이드, 초록 배경 제거)는 CharacterProfileVideoView가 맡고, 여기서는 어떤 영상을 틀지만 정한다.
    // 대화창(Dialogue Window)의 자식에 두면 창이 열릴 때 같이 켜지고 기본 표정(Idle)을 반복한다.
    // 대사별 표정은 대사에 적은 태그로 정한다 (NpcDialogueView의 "{웃음}", "{대리:수줍}"). 태그가 없으면 기본 표정이다.
    // 표정 영상은 한 번 틀고 기본 표정으로 돌아온다. 이 캐릭터에 없는 표정을 적으면 기본 표정을 유지한다.
    [RequireComponent(typeof(CharacterProfileVideoView))]
    public class NpcDialogueCharacterVideo : MonoBehaviour
    {
        [Header("연결 (비우면 부모에서 찾는다)")]
        [SerializeField] private NpcDialogueView _view;
        [SerializeField] private CharacterProfileVideoView _video;

        [Header("영상 (Mono)")]
        [Tooltip("기본 표정. 대화 중 반복한다.")]
        [SerializeField] private VideoClip _idle;
        [SerializeField] private VideoClip _angry;
        [SerializeField] private VideoClip _laugh;
        [SerializeField] private VideoClip _shine;
        [SerializeField] private VideoClip _tired;

        [Header("말하는 영상 (선택)")]
        [Tooltip("이 캐릭터가 대사를 말하는 동안(글자가 나오는 동안) 반복할 영상. 비우면 기본 표정을 그대로 둔다.")]
        [SerializeField] private VideoClip _talk;

        [Tooltip("이 영상의 화자 이름. 앞부분만 맞으면 된다 (부장 = 부장님). 말하는 영상과 대사 표정 태그에 필요하다.")]
        [SerializeField] private string _speakerName;

        [Header("미리보기")]
        [Tooltip("켜 두면 대화 중에 4 화남, 5 웃음, 6 반짝, 7 피곤, 8 기본 키로 표정을 바꿔 본다. 실제 대사 표정을 정한 뒤에는 끈다.")]
        [SerializeField] private bool _previewKeys = true;

        private bool _playingEmotion;
        private bool _talking;

        private void Awake()
        {
            if (_video == null)
            {
                _video = GetComponent<CharacterProfileVideoView>();
            }

            if (_view == null)
            {
                _view = GetComponentInParent<NpcDialogueView>(true);
            }
        }

        private void OnEnable()
        {
            if (_view != null)
            {
                _view.LineShown += HandleLineShown;
            }

            // 대화창이 열리면 기본 표정부터 시작한다 (첫 대사의 표정은 LineShown이 이어서 정한다)
            _talking = false;
            Play(NpcDialogueEmotion.Idle);
        }

        private void OnDisable()
        {
            if (_view != null)
            {
                _view.LineShown -= HandleLineShown;
            }
        }

        private void Update()
        {
            if (_previewKeys)
            {
                HandlePreviewKeys();
            }

            UpdateTalking();
        }

        // 이 캐릭터가 말하는 동안은 말하는 영상, 말이 끝나면 기본 표정. 표정 영상이 나오는 중에는 건드리지 않는다.
        private void UpdateTalking()
        {
            if (_talk == null || _view == null || _video == null)
            {
                return;
            }

            bool talking = _view.IsTyping && IsMe(_view.CurrentSpeaker);

            if (talking == _talking)
            {
                return;
            }

            _talking = talking;

            if (!_playingEmotion)
            {
                _video.PlayLoop(talking ? _talk : _idle);
            }
        }

        private bool IsMe(string speaker)
        {
            return !string.IsNullOrEmpty(_speakerName) && !string.IsNullOrEmpty(speaker)
                && speaker.StartsWith(_speakerName, System.StringComparison.Ordinal);
        }

        // 표정 하나를 튼다. Idle은 반복하고, 나머지는 한 번 틀고 Idle로 돌아온다.
        public void Play(NpcDialogueEmotion emotion)
        {
            if (_video == null)
            {
                return;
            }

            VideoClip clip = ClipOf(emotion);

            if (emotion == NpcDialogueEmotion.Idle || clip == null)
            {
                _playingEmotion = false;
                _video.PlayLoop(_talking && _talk != null ? _talk : _idle);

                return;
            }

            _playingEmotion = true;
            _video.PlayOnce(clip, ReturnToIdle);
        }

        private void ReturnToIdle()
        {
            _playingEmotion = false;

            if (isActiveAndEnabled)
            {
                _video.PlayLoop(_talking && _talk != null ? _talk : _idle);
            }
        }

        private void HandleLineShown(int index, string line)
        {
            bool tagged = _view.TryGetLineEmotion(_speakerName, out NpcDialogueEmotion emotion);
            Play(tagged ? emotion : NpcDialogueEmotion.Idle);
        }

        private VideoClip ClipOf(NpcDialogueEmotion emotion)
        {
            switch (emotion)
            {
                case NpcDialogueEmotion.Angry:
                    return _angry;
                case NpcDialogueEmotion.Laugh:
                    return _laugh;
                case NpcDialogueEmotion.Shine:
                    return _shine;
                case NpcDialogueEmotion.Tired:
                    return _tired;
                default:
                    return _idle;
            }
        }

        private void HandlePreviewKeys()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
            {
                return;
            }

            if (keyboard.digit4Key.wasPressedThisFrame)
            {
                Play(NpcDialogueEmotion.Angry);
            }
            else if (keyboard.digit5Key.wasPressedThisFrame)
            {
                Play(NpcDialogueEmotion.Laugh);
            }
            else if (keyboard.digit6Key.wasPressedThisFrame)
            {
                Play(NpcDialogueEmotion.Shine);
            }
            else if (keyboard.digit7Key.wasPressedThisFrame)
            {
                Play(NpcDialogueEmotion.Tired);
            }
            else if (keyboard.digit8Key.wasPressedThisFrame)
            {
                Play(NpcDialogueEmotion.Idle);
            }
        }
    }
}
