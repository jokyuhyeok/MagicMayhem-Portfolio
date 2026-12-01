using Cysharp.Threading.Tasks;
using System;
using System.Threading;
using TMPro;
using UI.Common;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace UI.Skill
{
    // 스킬 강화 상세 팝업. 켜질 때 화면 밖에서 슬라이드해 들어온 뒤 테두리만 은은하게 한 번 빛남
    [RequireComponent(typeof(CanvasGroup))]
    public class SkillDetailPanelView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CanvasGroup _group;
        [SerializeField] private RectTransform _content;
        [SerializeField] private Image _frameGlow; // 열릴 때 빛나는 테두리. 색은 이미지 색을 쓰고 알파만 바꿈
        [SerializeField] private Image _icon;
        [SerializeField] private TMP_Text _skillName;
        [SerializeField] private TMP_Text _nodeType;
        [SerializeField] private TMP_Text _description;
        [SerializeField] private Button _actionButton;

        [Header("Right-side details")]
        [SerializeField] private TMP_Text _currentEffect;
        [SerializeField] private TMP_Text _enhancedEffect;
        [SerializeField] private TMP_Text _costText;
        [SerializeField] private TMP_Text _stateText;
        [SerializeField] private TMP_Text _actionLabel;
        [SerializeField] private GameObject _costGroup;
        [SerializeField] private GameObject _enhanceGroup;

        [Header("Skill demonstration")]
        [SerializeField] private VideoPlayer _previewPlayer;
        [SerializeField] private RawImage _previewImage;
        [SerializeField] private GameObject _previewPlaceholder;

        [Header("Settings")]
        [SerializeField] private Vector2 _slideOffset = new(860, 0); // 도착 위치 기준 시작 위치. 얼굴과 가까운 쪽 화면 밖에서 출발함
        [SerializeField][Min(0)] private float _slideDuration = 0.3f;
        [SerializeField][Range(0, 1)] private float _frameGlowPeak = 0.5f;
        [SerializeField][Min(0)] private float _frameGlowDuration = 0.35f;

        private RectTransform _rect;
        private Vector2 _shownPosition;
        private CancellationTokenSource _cts;
        private SkillNodeView _node;
        private RenderTexture _previewTexture;
        private CanvasGroup _outgoingContent;
        private RenderTexture _outgoingPreview;
        private bool _previewAllowed = true;

        // 강화 확정 버튼이 눌렸을 때. 규칙 판단은 받는 쪽이 함
        public Func<SkillNodeView, bool> PurchaseRequested;

        // 프리팹에 놓인 자리를 도착 위치로 기억함
        private void Awake()
        {
            _rect = (RectTransform)transform;
            _shownPosition = _rect.anchoredPosition;
            _actionButton.onClick.AddListener(Confirm);
        }

        private void Confirm()
        {
            if (_node == null || !_node.CanConfirm) return;
            _actionButton.interactable = false;
            if (PurchaseRequested?.Invoke(_node) == true)
            {
                PlayConfirmFx(_node);
                gameObject.SetActive(false);
            }
            else
                RefreshState();
        }

        // 강화 확정: 노드가 튕기고 같은 모양의 빛이 퍼지며 소리가 난다
        private static void PlayConfirmFx(SkillNodeView node)
        {
            if (node == null) return;
            AudioManager.Play(SoundKey.UiSkillUnlock);
            var rect = (RectTransform)node.transform;
            Graphic shape = node.GetComponent<Graphic>();
            if (shape == null) shape = node.GetComponentInChildren<Image>();
            UI.Common.UIFx.Ghost(shape, new Color(1f, 0.93f, 0.7f, 0.85f), 2.1f, 0.55f);
            UI.Common.UIFx.Punch(rect, 0.25f, 0.5f);
        }

        public void RefreshState()
        {
            if (!_node) return;

            bool enhancement = _node.Side != EnhanceSide.None;
            if (_costGroup) _costGroup.SetActive(enhancement);
            if (_enhanceGroup) _enhanceGroup.SetActive(enhancement);
            if (_actionButton)
            {
                _actionButton.gameObject.SetActive(enhancement);
                _actionButton.interactable = _node.CanConfirm;
            }

            if (_currentEffect)
            {
                _currentEffect.text = _node.BaseDescription;
                // 기본 스킬은 위 설명과 '현재 효과'가 같은 문장이라 강화 노드에서만 보인다
                Transform currentBlock = _currentEffect.transform.parent;
                if (currentBlock != null && currentBlock != _content) currentBlock.gameObject.SetActive(enhancement);
            }
            if (_enhancedEffect) _enhancedEffect.text = _node.EnhancementDescription;
            if (_costText) _costText.text = _node.Cost.ToString();
            if (_actionLabel) _actionLabel.text = _node.IsChosen ? "강화 완료" : "강화";
            if (_stateText)
            {
                _stateText.text = !enhancement ? "기본 스킬"
                    : _node.IsChosen ? "강화 적용 중"
                    : !_node.IsUnlocked ? "미해금"
                    : _node.CanConfirm ? "강화 가능" : "강화 불가";
            }
        }

        // 다른 노드를 누르면 이전 내용을 오른쪽으로 보내면서 새 내용을 그 위로 슬라이드함
        public void Show(SkillNodeView node)
        {
            bool switching = isActiveAndEnabled;
            if (switching && _node == node) return;

            if (switching)
            {
                StopTransition();
                CaptureOutgoingContent();
            }

            _node?.SetDetailSelected(false);
            _node = node;
            _node.SetDetailSelected(true);
            _icon.sprite = node.Icon;
            _icon.preserveAspect = true;
            _skillName.text = node.SkillName;
            _nodeType.text = node.NodeType;
            _description.text = node.Description;
            RefreshState();

            if (switching)
                Play(PlaySwitchAsync);
            else
                gameObject.SetActive(true);

            StartPreview();
        }

        // 켜질 때마다 OnEnable에서 등장 연출을 시작함
        private void OnEnable()
        {
            Play(PlayOpenAsync);
        }

        // 연출 도중 닫히면 진행을 멈춤. 남은 테두리 빛은 다음에 열릴 때 PlayOpenAsync가 끔(부모가 꺼지는 중에 자식을 건드리지 않음)
        private void OnDisable()
        {
            StopPreview(false);
            StopTransition();
            _node?.SetDetailSelected(false);
            _node = null;
        }

        public void SetPreviewPlaying(bool playing)
        {
            _previewAllowed = playing;
            if (playing && isActiveAndEnabled && _node != null) StartPreview();
            else
            {
                StopPreview();
                if (isActiveAndEnabled)
                {
                    StopTransition();
                    SettlePanel();
                }
            }
        }

        private void StartPreview()
        {
            StopPreview();
            if (!_previewAllowed || !_previewPlayer || !_previewImage || !_node || !_node.PreviewClip) return;

            _previewTexture = new RenderTexture(960, 540, 0)
            {
                name = "SkillDemonstration",
                filterMode = FilterMode.Bilinear,
            };
            _previewTexture.Create();
            _previewImage.texture = _previewTexture;
            _previewPlayer.playOnAwake = false;
            _previewPlayer.source = VideoSource.VideoClip;
            _previewPlayer.clip = _node.PreviewClip;
            _previewPlayer.renderMode = VideoRenderMode.RenderTexture;
            _previewPlayer.targetTexture = _previewTexture;
            _previewPlayer.aspectRatio = VideoAspectRatio.FitInside;
            _previewPlayer.audioOutputMode = VideoAudioOutputMode.None;
            _previewPlayer.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            _previewPlayer.waitForFirstFrame = true;
            _previewPlayer.isLooping = true;
            _previewPlayer.prepareCompleted += OnPreviewPrepared;
            _previewPlayer.errorReceived += OnPreviewError;
            _previewPlayer.Prepare();
        }

        private void OnPreviewPrepared(VideoPlayer player)
        {
            if (!_previewAllowed || !isActiveAndEnabled || player != _previewPlayer) return;
            if (_previewPlaceholder) _previewPlaceholder.SetActive(false);
            _previewImage.enabled = true;
            player.Play();
        }

        private void OnPreviewError(VideoPlayer player, string message)
        {
            Debug.LogWarning($"[Skill] 시연 영상을 재생할 수 없습니다: {message}", this);
            StopPreview();
        }

        private void StopPreview(bool resetPlaceholder = true)
        {
            if (_previewPlayer)
            {
                _previewPlayer.prepareCompleted -= OnPreviewPrepared;
                _previewPlayer.errorReceived -= OnPreviewError;
                _previewPlayer.Stop();
                _previewPlayer.targetTexture = null;
                _previewPlayer.clip = null;
            }

            if (_previewImage)
            {
                _previewImage.enabled = false;
                _previewImage.texture = null;
            }

            if (resetPlaceholder && _previewPlaceholder) _previewPlaceholder.SetActive(true);
            if (!_previewTexture) return;
            _previewTexture.Release();
            if (Application.isPlaying) Destroy(_previewTexture);
            else DestroyImmediate(_previewTexture);
            _previewTexture = null;
        }

        private void OnDestroy()
        {
            StopPreview(false);
        }

        private void StopTransition()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            ReleaseOutgoingContent();
        }

        private void ReleaseOutgoingContent()
        {
            if (_outgoingContent)
            {
                _outgoingContent.gameObject.SetActive(false);
                Destroy(_outgoingContent.gameObject);
                _outgoingContent = null;
            }

            if (_outgoingPreview)
            {
                _outgoingPreview.Release();
                Destroy(_outgoingPreview);
                _outgoingPreview = null;
            }
        }

        private void Play(Func<CancellationToken, UniTask> play)
        {
            _cts = new CancellationTokenSource();
            play(_cts.Token).Forget();
        }

        private async UniTask PlayOpenAsync(CancellationToken token)
        {
            // 슬라이드가 끝날 때까지 입력을 막음. 테두리 빛은 기다리지 않음
            _group.blocksRaycasts = false;
            _group.interactable = false;
            _frameGlow.gameObject.SetActive(false);

            if (_content) _content.anchoredPosition = Vector2.zero;

            Vector2 from = _shownPosition + _slideOffset;
            await UIRevealEffect.TweenAsync(_slideDuration, k =>
            {
                float eased = 1 - (1 - k) * (1 - k) * (1 - k);
                _rect.anchoredPosition = Vector2.LerpUnclamped(from, _shownPosition, eased);
                _group.alpha = eased;
            }, token);

            SettlePanel();
            await GlowFrameAsync(token);
        }

        private void CaptureOutgoingContent()
        {
            if (!_content) return;

            _frameGlow.gameObject.SetActive(false);
            RectTransform copy = Instantiate(_content, _rect, false);
            copy.name = "OutgoingSkillDetail";
            copy.SetAsFirstSibling();
            copy.anchoredPosition += _rect.anchoredPosition - _shownPosition;
            _outgoingContent = copy.gameObject.AddComponent<CanvasGroup>();
            _outgoingContent.alpha = _group.alpha;
            _outgoingContent.interactable = false;
            _outgoingContent.blocksRaycasts = false;

            VideoPlayer player = copy.GetComponentInChildren<VideoPlayer>(true);
            if (player)
            {
                player.targetTexture = null;
                player.enabled = false;
            }

            if (_previewTexture && _previewImage.enabled)
            {
                RawImage preview = copy.GetComponentInChildren<RawImage>(true);
                _outgoingPreview = new RenderTexture(_previewTexture.descriptor);
                Graphics.Blit(_previewTexture, _outgoingPreview);
                preview.texture = _outgoingPreview;
            }
        }

        private async UniTask PlaySwitchAsync(CancellationToken token)
        {
            if (!_outgoingContent)
            {
                await PlayOpenAsync(token);
                return;
            }

            _rect.anchoredPosition = _shownPosition;
            _group.alpha = 1;
            _group.blocksRaycasts = false;
            _group.interactable = false;
            var outgoingRect = (RectTransform)_outgoingContent.transform;
            Vector2 outgoingStart = outgoingRect.anchoredPosition;
            float outgoingAlpha = _outgoingContent.alpha;
            await UIRevealEffect.TweenAsync(_slideDuration, k =>
            {
                float incoming = Mathf.SmoothStep(0, 1, k);
                _content.anchoredPosition = (1 - incoming) * _slideOffset;
                outgoingRect.anchoredPosition = outgoingStart + k * k * _slideOffset;
                _outgoingContent.alpha = outgoingAlpha * (1 - incoming);
            }, token);

            ReleaseOutgoingContent();
            SettlePanel();
            await GlowFrameAsync(token);
        }

        private void SettlePanel()
        {
            _rect.anchoredPosition = _shownPosition;
            if (_content) _content.anchoredPosition = Vector2.zero;
            _group.alpha = 1;
            _group.blocksRaycasts = true;
            _group.interactable = true;
            _frameGlow.gameObject.SetActive(false);
        }

        // 테두리 알파를 0 → 최대 → 0으로 한 번 부드럽게 올렸다 내림
        private async UniTask GlowFrameAsync(CancellationToken token)
        {
            Color color = _frameGlow.color;
            _frameGlow.gameObject.SetActive(true);
            await UIRevealEffect.TweenAsync(_frameGlowDuration, k =>
            {
                color.a = _frameGlowPeak * Mathf.Sin(k * Mathf.PI);
                _frameGlow.color = color;
            }, token);
            _frameGlow.gameObject.SetActive(false);
        }
    }
}
