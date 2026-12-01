using System.Collections.Generic;
using UnityEngine;

public enum PlayerASkillEnhanceSide { None, Left, Right }

// 플레이어가 가진 증강 목록. PlayerASkill이 스킬 단계가 시작될 때마다 OnStepStarted를 불러 준다.
// 플레이어 오브젝트(PlayerASkill과 같은 캐릭터 루트 아래)에 붙인다. PlayerASkill은 시작할 때 한 번 찾는다.
// 증강을 얻고 잃는 쪽(보상 선택 등)은 Add / Remove를 부르면 된다.
public class PlayerAAugmentController : MonoBehaviour
{
    [System.Serializable]
    public class SkillEnhanceBinding
    {
        public PlayerASkillData Skill;
        public PlayerAAugmentData Left;
        public PlayerAAugmentData Right;
    }

    [Tooltip("스킬창 1~3층 순서. 각 스킬의 좌/우 강화 데이터는 플레이어 쪽에서 결정한다.")]
    [SerializeField] private SkillEnhanceBinding[] _skillEnhancements = new SkillEnhanceBinding[3];
    private readonly Dictionary<PlayerASkillData, PlayerASkillEnhanceSide> _selected = new();
    [Tooltip("처음부터 가진 증강. 게임 중에는 Add / Remove로 바꾼다")]
    [SerializeField] private List<PlayerAAugmentData> _augments = new List<PlayerAAugmentData>();

    public bool CanSetEnhance(int slot, PlayerASkillEnhanceSide side)
    {
        if (_skillEnhancements == null || slot < 0 || slot >= _skillEnhancements.Length ||
            (side != PlayerASkillEnhanceSide.Left && side != PlayerASkillEnhanceSide.Right)) return false;
        var binding = _skillEnhancements[slot];
        var effect = binding == null ? null : side == PlayerASkillEnhanceSide.Left ? binding.Left : binding.Right;
        return binding != null && binding.Skill != null && effect != null && effect.SupportsSkill(binding.Skill);
    }

    public bool SetEnhance(int slot, PlayerASkillEnhanceSide side)
    {
        if (!CanSetEnhance(slot, side)) return false;
        var binding = _skillEnhancements[slot];
        if (_selected.TryGetValue(binding.Skill, out var previous) && previous == side) return true;
        _selected[binding.Skill] = side;
        var effect = side == PlayerASkillEnhanceSide.Left ? binding.Left : binding.Right;
        Debug.Log($"[Skill 적용] A / {slot + 1}층 / {binding.Skill.name} / {side} / {effect.DisplayName}", this);
        return true;
    }

    public PlayerASkillEnhanceSide GetEnhance(int slot)
    {
        if (_skillEnhancements == null || slot < 0 || slot >= _skillEnhancements.Length ||
            _skillEnhancements[slot]?.Skill == null) return PlayerASkillEnhanceSide.None;
        return _selected.TryGetValue(_skillEnhancements[slot].Skill, out var side) ? side : PlayerASkillEnhanceSide.None;
    }

    private PlayerAAugmentData GetSelectedEffect(PlayerASkillData skill)
    {
        if (skill == null || !_selected.TryGetValue(skill, out var side)) return null;
        foreach (var binding in _skillEnhancements)
            if (binding != null && binding.Skill == skill)
                return side == PlayerASkillEnhanceSide.Left ? binding.Left : binding.Right;
        return null;
    }

    public bool Has(PlayerAAugmentData augment)
    {
        return augment != null && _augments.Contains(augment);
    }

    // 이미 있거나 비어 있으면 false
    public bool Add(PlayerAAugmentData augment)
    {
        if (augment == null || _augments.Contains(augment))
            return false;

        _augments.Add(augment);
        return true;
    }

    public bool Remove(PlayerAAugmentData augment)
    {
        return augment != null && _augments.Remove(augment);
    }

    // 가진 증강이 정한 이 스킬의 반복 횟수. 정한 증강이 없으면 0 (스킬 에셋 값을 쓴다). 여럿이면 가장 큰 값
    public int GetLoopCount(PlayerASkillData skill)
    {
        int result = 0;

        for (int i = 0; i < _augments.Count; i++)
        {
            if (_augments[i] != null)
                result = Mathf.Max(result, _augments[i].GetLoopCount(skill));
        }

        var selected = GetSelectedEffect(skill);
        if (selected != null && !_augments.Contains(selected))
            result = Mathf.Max(result, selected.GetLoopCount(skill));
        return result;
    }

    // 스킬 단계가 시작될 때 PlayerASkill이 부른다. 가진 증강이 그 단계에 붙인 효과를 낸다
    public void OnStepStarted(PlayerASkillData skill, int stepIndex, SkillContext context)
    {
        var selected = GetSelectedEffect(skill);
        if (selected != null && !_augments.Contains(selected))
            selected.OnStepStarted(skill, stepIndex, context);

        // 효과가 증강 목록을 바꾸지 않는다고 보지 않고 뒤에서부터 돈다 (도중에 Remove가 불려도 안전하게)
        for (int i = _augments.Count - 1; i >= 0; i--)
        {
            PlayerAAugmentData augment = _augments[i];

            if (augment != null)
                augment.OnStepStarted(skill, stepIndex, context);
        }
    }

    // 스킬 단계 중 애니메이션 이벤트(OnFeel)가 불렸을 때 PlayerASkill이 부른다. 그 이름을 기다리던 증강 연출이 발사된다
    public void OnFeelEvent(string eventName)
    {
        WormholeVfxInstance.NotifyEvent(eventName);
    }
}
