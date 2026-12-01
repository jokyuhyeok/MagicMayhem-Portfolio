using UnityEngine;
using UnityEngine.UI;

namespace UI.Skill
{
    [RequireComponent(typeof(Button))]
    public sealed class SkillWindowHudButton : MonoBehaviour
    {
        private Button _button;
        private SkillWindowToggle _windowToggle;

        private void OnEnable()
        {
            _button = GetComponent<Button>();
            _button.onClick.AddListener(OpenSkillWindow);
        }

        private void OnDisable()
        {
            if (_button != null)
            {
                _button.onClick.RemoveListener(OpenSkillWindow);
            }
        }

        public void OpenSkillWindow()
        {
            if (GamePause.IsPaused || PlayerTime.RewardPaused || GamePause.IsPartyDefeated)
            {
                return;
            }

            if (_windowToggle == null)
            {
                _windowToggle = FindFirstObjectByType<SkillWindowToggle>();
            }

            if (_windowToggle == null || _windowToggle.IsOpen
                || (CursorManager.Instance != null && CursorManager.Instance.IsUiOpen))
            {
                return;
            }

            _windowToggle.ToggleFromInput();
        }
    }
}
