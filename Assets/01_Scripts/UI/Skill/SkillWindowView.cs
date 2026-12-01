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
    // 스킬 강화 창. 캐릭터 아이콘으로 A/B를 고르면 배경 영상과 노드 트리를 짧은 페이드로 바꿈
    public class SkillWindowView : MonoBehaviour
    {
        private const int VideoWidth = 1920;
        private const int VideoHeight = 1080;

        [Header("References")]
        [SerializeField] private Button _selectA;
        [SerializeField] private Button _selectB;
        [SerializeField] private GameObject _selectedTabA;
        [SerializeField] private GameObject _selectedTabB;
        [SerializeField] private CanvasGroup _treeA;
        [SerializeField] private CanvasGroup _treeB;
        [SerializeField] private VideoPlayer _videoA;
        [SerializeField] private VideoPlayer _videoB;
        [Tooltip("초록 배경 캐릭터 영상 오브젝트(CanvasGroup 필요). 있으면 위의 VideoPlayer 대신 쓰고, 창이 보일 때만 켠다")]
        [SerializeField] private GameObject _characterA;
        [SerializeField] private GameObject _characterB;
        [SerializeField] private GameObject _popupA;
        [SerializeField] private GameObject _popupB;

        [Header("Enhance")]
        [SerializeField] private PlayerAAugmentController _playerA;
        [Tooltip("1~3층에 대응하는 B 스킬. 비어 있으면 Second(Q), First(E), Third(R) 순서로 씬에서 찾는다.")]
        [SerializeField] private PlayerBSkill[] _skillsB = new PlayerBSkill[SkillTreeState.FloorCount];
        [SerializeField] private SkillNodeView[] _nodesA;
        [SerializeField] private SkillNodeView[] _nodesB;
        [SerializeField] private SkillCenterView[] _centersA;
        [SerializeField] private SkillCenterView[] _centersB;
        [SerializeField] private TMP_Text _countA;
        [SerializeField] private TMP_Text _countB;

        [Header("Settings")]
        [SerializeField][Min(0)] private float _fadeDuration = 0.2f;

        private readonly SkillTreeState _stateA = new();
        private readonly SkillTreeState _stateB = new();
        private CanvasGroup _videoGroupA;
        private CanvasGroup _videoGroupB;
        private bool _isA = true;
        private CancellationTokenSource _fadeCts;

        public int Currency => GameFlow.Current?.SkillCurrency ?? 0;
        public event Action<int> CurrencyChanged;

        private void Awake()
        {
            _videoGroupA = SetupSlot(_characterA, _videoA);
            _videoGroupB = SetupSlot(_characterB, _videoB);
            _selectA.onClick.AddListener(() => Select(true));
            _selectB.onClick.AddListener(() => Select(false));
            _popupA.GetComponent<SkillDetailPanelView>().PurchaseRequested = node => Pick(true, node);
            _popupB.GetComponent<SkillDetailPanelView>().PurchaseRequested = node => Pick(false, node);
            GameFlow.SkillProgressChanged += OnSkillProgressChanged;
            Apply(1);
            RefreshTabs();
            RefreshAll();
        }

        private void Start()
        {
            ResolvePlayers();
            ApplySavedSkills();
        }

        private void ResolvePlayers()
        {
            if (!_playerA) _playerA = FindFirstObjectByType<PlayerAAugmentController>(FindObjectsInactive.Include);
            if (_skillsB == null || _skillsB.Length != SkillTreeState.FloorCount)
                Array.Resize(ref _skillsB, SkillTreeState.FloorCount);
            var skills = FindObjectsByType<PlayerBSkill>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < _skillsB.Length; i++)
                if (!_skillsB[i])
                    foreach (var skill in skills)
                        if (skill.Slot == (i == 0 ? PlayerBSkill.SkillSlot.Second : i == 1 ? PlayerBSkill.SkillSlot.First : PlayerBSkill.SkillSlot.Third))
                        { _skillsB[i] = skill; break; }
        }

        private bool CanApplySkill(bool isA, int floor, EnhanceSide side)
        {
            if (floor < 0 || floor >= SkillTreeState.FloorCount ||
                (side != EnhanceSide.Left && side != EnhanceSide.Right)) return false;
            if (isA) return _playerA && _playerA.CanSetEnhance(floor,
                side == EnhanceSide.Left ? PlayerASkillEnhanceSide.Left : PlayerASkillEnhanceSide.Right);
            return _skillsB != null && floor < _skillsB.Length && _skillsB[floor] && _skillsB[floor].Data;
        }

        private void ApplySavedSkills()
        {
            var data = GameFlow.Current;
            if (data == null) return;
            foreach (var purchase in data.SkillPurchases)
            {
                if (!CanApplySkill(purchase.IsA, purchase.Floor, purchase.Side))
                {
                    Debug.LogWarning($"[Skill] 강화 연결 누락: {(purchase.IsA ? "A" : "B")} / {purchase.Floor + 1}층 / {purchase.Side}", this);
                    continue;
                }
                if (purchase.IsA)
                    _playerA.SetEnhance(purchase.Floor, purchase.Side == EnhanceSide.Left ? PlayerASkillEnhanceSide.Left : PlayerASkillEnhanceSide.Right);
                else
                {
                    var skill = _skillsB[purchase.Floor];
                    var side = purchase.Side == EnhanceSide.Left ? PlayerBSkillEnhanceSide.Left : PlayerBSkillEnhanceSide.Right;
                    if (skill.Enhance == side) continue;
                    skill.SetEnhance(side);
                    Debug.Log($"[Skill 적용] B / {purchase.Floor + 1}층 / {skill.Slot} / {skill.Data.name} / {side}", skill);
                }
            }
        }

        private void OnSkillProgressChanged()
        {
            RefreshAll();
            ApplySavedSkills();
        }

        // 스킬이 해금되는 이벤트에서 부르는 유일한 입구. floorIndex는 0부터(0 = 1층)
        // 두 캐릭터의 층만 해금하고 재화는 지급하지 않는다.
        public void UnlockFloor(int floorIndex)
        {
            if (floorIndex < 0 || floorIndex >= SkillTreeState.FloorCount)
            {
                Debug.LogError($"[Skill] 잘못된 해금 층: {floorIndex}", this);
                return;
            }
            if (_stateA.IsUnlocked(floorIndex))
            {
                return;
            }

            if (!GameFlow.TryUnlockSkillFloor(floorIndex, out string error))
                Debug.LogError($"[Skill] 해금 저장 실패: {error}", this);
            RefreshAll();
        }

        private bool Pick(bool isA, SkillNodeView node)
        {
            var state = isA ? _stateA : _stateB;
            var nodes = isA ? _nodesA : _nodesB;
            if (node == null || Array.IndexOf(nodes, node) < 0 || !state.CanPick(node.Floor)) return false;
            if (!CanApplySkill(isA, node.Floor, node.Side))
            {
                Debug.LogWarning($"[Skill] 플레이어 강화 데이터 연결을 확인하세요: {(isA ? "A" : "B")} / {node.Floor + 1}층 / {node.Side}", this);
                return false;
            }
            int before = Currency;
            if (!GameFlow.TryPurchaseSkill(isA, node.Floor, node.Side, node.Cost, out string error))
            {
                Debug.LogWarning($"[Skill] 강화 구매 실패: {error}", this);
                RefreshAll();
                return false;
            }
            Debug.Log($"[Skill 노드 선택] {(isA ? "A" : "B")} / {node.SkillName} / {node.Floor + 1}층 / {node.Side} / 비용 {node.Cost} / 재화 {before} → {Currency}", this);
            return true;
        }

        private void RefreshAll()
        {
            SaveData data = GameFlow.Current;
            _stateA.Restore(data, true);
            _stateB.Restore(data, false);
            int currency = data?.SkillCurrency ?? 0;
            Refresh(_stateA, _nodesA, _centersA, _countA, currency);
            Refresh(_stateB, _nodesB, _centersB, _countB, currency);
            _popupA.GetComponent<SkillDetailPanelView>().RefreshState();
            _popupB.GetComponent<SkillDetailPanelView>().RefreshState();
            CurrencyChanged?.Invoke(currency);
        }

        private static void Refresh(SkillTreeState state, SkillNodeView[] nodes, SkillCenterView[] centers, TMP_Text count, int currency)
        {
            foreach (SkillNodeView node in nodes)
            {
                node.Refresh(state, currency);
            }

            foreach (SkillCenterView center in centers)
            {
                center.Refresh(state);
            }

            if (count != null)
            {
                count.text = currency.ToString();
            }
        }

        private void OnDestroy()
        {
            GameFlow.SkillProgressChanged -= OnSkillProgressChanged;
            _fadeCts?.Cancel();
            _fadeCts?.Dispose();
            if (!_characterA) Destroy(_videoA.targetTexture);
            if (!_characterB) Destroy(_videoB.targetTexture);
        }

        // 창이 보일 때만 배경 영상을 재생한다. 숨긴 동안 1080p 영상 2개를 계속 디코딩하면 컷씬 영상이 끊긴다
        public void SetVideosPlaying(bool playing)
        {
            SetSlotPlaying(_characterA, _videoA, playing);
            SetSlotPlaying(_characterB, _videoB, playing);
            _popupA.GetComponent<SkillDetailPanelView>().SetPreviewPlaying(playing);
            _popupB.GetComponent<SkillDetailPanelView>().SetPreviewPlaying(playing);
        }

        // 캐릭터 영상 오브젝트가 있으면 그것을 쓰고(재생은 그 오브젝트의 컴포넌트가 한다), 없으면 VideoPlayer를 준비한다
        private static CanvasGroup SetupSlot(GameObject character, VideoPlayer player)
        {
            if (!character) return SetupVideo(player);

            character.SetActive(false);
            return character.GetComponent<CanvasGroup>();
        }

        private static void SetSlotPlaying(GameObject character, VideoPlayer player, bool playing)
        {
            if (character) character.SetActive(playing);
            else if (playing) player.Play();
            else player.Pause();
        }

        // 영상을 RenderTexture로 그려 같은 오브젝트의 RawImage에 보여줌. 창이 멈춰도 재생되게 unscaled 시간 사용
        // 여기서는 준비(Prepare)만 해서 첫 프레임을 미리 디코딩해 두고, 재생은 창이 열릴 때 SetVideosPlaying으로 함
        private static CanvasGroup SetupVideo(VideoPlayer player)
        {
            RenderTexture texture = new(VideoWidth, VideoHeight, 0);
            player.playOnAwake = false; // 프리팹에 켜져 있으면 창이 켜지는 순간 스스로 재생되므로 끔
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = texture;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.isLooping = true;
            player.GetComponent<RawImage>().texture = texture;
            player.Prepare();
            return player.GetComponent<CanvasGroup>();
        }

        private void Select(bool isA)
        {
            if (isA == _isA)
            {
                return;
            }

            _isA = isA;
            RefreshTabs();
            // 다른 캐릭터 노드의 팝업이 남아 있지 않게 닫음
            _popupA.SetActive(false);
            _popupB.SetActive(false);

            _fadeCts?.Cancel();
            _fadeCts?.Dispose();
            _fadeCts = new CancellationTokenSource();
            UIRevealEffect.TweenAsync(_fadeDuration, Apply, _fadeCts.Token).Forget();
        }

        private void RefreshTabs()
        {
            if (_selectedTabA != null) _selectedTabA.SetActive(_isA);
            if (_selectedTabB != null) _selectedTabB.SetActive(!_isA);
        }

        // k가 1이면 선택한 캐릭터의 영상과 트리만 보이고, 숨긴 트리는 클릭되지 않음
        private void Apply(float k)
        {
            float a = _isA ? k : 1 - k;
            _treeA.alpha = a;
            _videoGroupA.alpha = a;
            _treeB.alpha = 1 - a;
            _videoGroupB.alpha = 1 - a;
            _treeA.blocksRaycasts = _isA;
            _treeB.blocksRaycasts = !_isA;
        }
    }
}
