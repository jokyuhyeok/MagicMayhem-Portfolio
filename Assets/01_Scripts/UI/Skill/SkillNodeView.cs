using UnityEngine;
using UnityEngine.Video;
using UnityEngine.UI;
using TMPro;

namespace UI.Skill
{
    // 스킬 노드 버튼. 눌리면 자기 정보로 상세 팝업을 갱신하고 다시 등장시킴
    // 강화 노드(_side가 Left/Right)는 트리 상태에 따라 잠금, 선택, 선택받지 못함 모습으로 바뀜
    [RequireComponent(typeof(Button))]
    public class SkillNodeView : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private SkillDetailPanelView _popup;

        [Header("Settings")]
        [Tooltip("기본 스킬 노드는 여기에 SkillUIData를 넣으면 이름, 설명, 아이콘을 SO에서 읽음. 비워 두면 아래 칸을 그대로 씀(강화 노드)")]
        [SerializeField] private SkillUIData _data;
        [Tooltip("강화 노드의 표시 정보. 스킬 이름은 여기 연결된 SkillUnlock SO에서 읽음")]
        [SerializeField] private SkillEnhanceUIData _enhanceData;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private string _nodeType;

        [Header("직접 입력 (Data가 비어 있을 때만 사용)")]
        [SerializeField] private string _skillName;
        [SerializeField][TextArea] private string _description;
        [SerializeField] private Sprite _icon;

        [Header("Enhance")]
        [Tooltip("스킬 강화 재화 비용. 테스트용 기본값이며 실제 밸런스는 추후 확정합니다.")]
        [InspectorName("강화 재화 비용")]
        [SerializeField, Min(1)] private int _cost = 1;
        [SerializeField][Range(0, SkillTreeState.FloorCount - 1)] private int _floor; // 0 = 1층
        [SerializeField] private EnhanceSide _side; // None이면 강화 규칙을 적용하지 않음(Learn 등)
        [SerializeField] private Graphic[] _tintTargets; // 선택받지 못했을 때 어둡게 칠할 이미지(Backing, Outline, Icon_Preview)
        [SerializeField] private GameObject _lockIcon;
        [SerializeField] private Image _iconImage; // 선택 전에는 비어 있고, 선택하면 강화 아이콘, 선택받지 못하면 잠금 아이콘
        [SerializeField] private GameObject _glow;
        [SerializeField] private Sprite _enhancedSprite;
        [SerializeField] private Sprite _rejectedSprite;
        [SerializeField] private Color _grayTint = new(0.35f, 0.35f, 0.35f, 1);

        [SerializeField] private Material _normalGemMaterial;
        [SerializeField] private Material _selectedGemMaterial;
        [SerializeField] private Graphic[] _gemLayers;

        private bool _detailSelected;
        private Button _button;
        private Color[] _baseColors;

        private SkillUIData SkillData => _enhanceData != null ? _enhanceData.Skill : _data;
        public string SkillName => SkillData != null ? SkillData.SkillName : _skillName;
        public string NodeType => _enhanceData != null ? _enhanceData.NodeName : _nodeType;
        public string Description => _enhanceData != null ? _enhanceData.Description1 : _data != null ? _data.Description : _description;
        public Sprite Icon => _data != null ? _data.Icon : _enhanceData != null && _enhanceData.Icon != null ? _enhanceData.Icon : _icon;
        public string BaseDescription => SkillData != null ? SkillData.Description : _description;
        public string EnhancementDescription => _enhanceData != null ? _enhanceData.Description2 : string.Empty;
        public bool IsChosen { get; private set; }
        public bool IsUnlocked { get; private set; }
        public VideoClip PreviewClip => _enhanceData != null && _enhanceData.PreviewClip != null
            ? _enhanceData.PreviewClip : SkillData != null ? SkillData.PreviewClip : null;
        public int Floor => _floor;
        public EnhanceSide Side => _side;
        public int Cost => _cost;
        public bool CanConfirm { get; private set; }

        private void Awake()
        {
            Init();
            RefreshLabel();
            _button.onClick.AddListener(() => _popup.Show(this));
        }

        private void RefreshLabel()
        {
            if (_label) _label.text = _side == EnhanceSide.None ? SkillName : NodeType;
        }

        // 창이 처음 켜지는 순간 Refresh가 Awake보다 먼저 불릴 수 있어서 한 곳에서 지연 초기화함
        private void Init()
        {
            if (_button != null)
            {
                return;
            }

            _button = GetComponent<Button>();
            _baseColors = new Color[_tintTargets.Length];
            for (int i = 0; i < _tintTargets.Length; i++)
            {
                _baseColors[i] = _tintTargets[i].color;
            }
        }

        public void Refresh(SkillTreeState state, int currency)
        {
            RefreshLabel();
            IsUnlocked = state.IsUnlocked(_floor);
            if (_side == EnhanceSide.None)
            {
                return;
            }

            Init();
            bool unlocked = state.IsUnlocked(_floor);
            EnhanceSide picked = state.PickedAt(_floor);
            bool chosen = picked == _side;
            IsChosen = chosen;
            bool rejected = picked != EnhanceSide.None && !chosen;

            CanConfirm = state.CanPick(_floor) && _cost > 0 && currency >= _cost;
            _button.interactable = unlocked && !rejected;
            if (_lockIcon != null)
            {
                _lockIcon.SetActive(!unlocked);
            }

            bool hasPreview = Icon != null;
            _iconImage.gameObject.SetActive(unlocked && (hasPreview || chosen || rejected));
            _iconImage.sprite = rejected ? _rejectedSprite : hasPreview ? Icon : _enhancedSprite;
            RefreshGemHighlight();

            for (int i = 0; i < _tintTargets.Length; i++)
            {
                _tintTargets[i].color = rejected ? _baseColors[i] * _grayTint : _baseColors[i];
            }
        }

        public void SetDetailSelected(bool selected)
        {
            if (_side == EnhanceSide.None) return;

            _detailSelected = selected;
            RefreshGemHighlight();
        }

        private void RefreshGemHighlight()
        {
            bool highlighted = IsChosen || (_detailSelected && IsUnlocked && _selectedGemMaterial);
            _glow.SetActive(highlighted);
            if (_gemLayers == null) return;

            Material material = highlighted ? _selectedGemMaterial : _normalGemMaterial;
            foreach (Graphic layer in _gemLayers)
            {
                layer.material = material;
            }
        }
    }
}
