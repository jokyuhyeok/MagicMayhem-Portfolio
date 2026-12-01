using UnityEngine;
using UnityEngine.Video;

namespace UI.Skill
{
    [CreateAssetMenu(menuName = "Data/Skill Enhance UI")]
    public class SkillEnhanceUIData : ScriptableObject
    {
        public SkillUIData Skill;
        public string NodeName;
        public Sprite Icon;
        [Tooltip("스킬창에서 재생할 시연 영상. 비워 두면 영상 준비 상태를 표시합니다.")]
        public VideoClip PreviewClip;
        [TextArea] public string Description1;
        [TextArea] public string Description2;
    }
}
