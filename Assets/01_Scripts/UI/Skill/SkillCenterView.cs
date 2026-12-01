using UnityEngine;
using UnityEngine.UI;

namespace UI.Skill
{
    // 층 가운데 스킬 노드(Learn). 층이 해금되면 스킬 아이콘과 글로우를 보이고, 잠겨 있으면 잠금 아이콘만 보임
    public class SkillCenterView : MonoBehaviour
    {
        [SerializeField][Range(0, SkillTreeState.FloorCount - 1)] private int _floor; // 0 = 1층
        [SerializeField] private GameObject _icon;
        [SerializeField] private GameObject _glow;
        [SerializeField] private GameObject _lockIcon;
        [SerializeField] private Graphic _outline;
        [SerializeField] private Button _button; // 상세 패널을 여는 버튼. 잠긴 동안 클릭을 막음
        [SerializeField][Range(0, 1)] private float _lockedOutlineAlpha = 0.3f;

        [SerializeField] private Material _lockedFaceMaterial;
        [SerializeField] private Material _unlockedFaceMaterial;
        [SerializeField] private Graphic[] _faceLayers;

        public void Refresh(SkillTreeState state)
        {
            bool unlocked = state.IsUnlocked(_floor);
            _icon.SetActive(unlocked);
            _glow.SetActive(unlocked);
            _lockIcon.SetActive(!unlocked);

            if (_faceLayers != null)
            {
                Material faceMaterial = unlocked ? _unlockedFaceMaterial : _lockedFaceMaterial;
                foreach (Graphic layer in _faceLayers)
                {
                    layer.material = faceMaterial;
                }
            }

            Color outline = _outline.color;
            outline.a = unlocked ? 1 : _lockedOutlineAlpha;
            _outline.color = outline;

            if (_button != null)
            {
                _button.interactable = unlocked;
            }
        }
    }
}
