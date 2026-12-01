using UnityEngine;
using UnityEngine.Video;

namespace UI.Skill
{
    public enum SkillKey { Q, E, R } // 새 키는 맨 뒤에 추가해 기존 에셋의 값이 밀리지 않게 함

    // 스킬 1개의 표시 정보. 엘리트 보상 창(SkillUnlockRowView)과 스킬창 상세 패널(SkillNodeView)이 같이 읽음
    [CreateAssetMenu(menuName = "Data/Skill UI")]
    public class SkillUIData : ScriptableObject
    {
        public string SkillName;
        [TextArea] public string Description;
        public SkillKey Key;
        public Sprite Icon;
        [Tooltip("스킬창에서 재생할 시연 영상. 비워 두면 영상 준비 상태를 표시합니다.")]
        public VideoClip PreviewClip;
        public Sprite[] EnhanceIcons;
    }
}
