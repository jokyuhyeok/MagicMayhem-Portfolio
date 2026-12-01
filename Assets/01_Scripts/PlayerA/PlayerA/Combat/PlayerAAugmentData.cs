using System;
using UnityEngine;

// 증강 하나. "어느 스킬의 몇 번째 단계가 시작될 때 어떤 효과를 더 낼지"만 담는다 (스킬 에셋은 건드리지 않는다).
// 새로 만들려면 Create > PlayerA > Augment Data. 만든 증강은 PlayerAAugmentController의 보유 증강에 넣으면 적용된다.
//
// 효과는 스킬 단계가 쓰는 것과 같은 SkillEffect 에셋이다 (예: 웜홀 = SpawnWormholeEffect).
// 같은 스킬이라도 NoAction과 NoAction-V2처럼 에셋이 다르면 다른 스킬로 본다. 둘 다 쓰려면 항목을 따로 넣는다.
[CreateAssetMenu(fileName = "Augment", menuName = "PlayerA/Augment Data")]
public class PlayerAAugmentData : ScriptableObject
{
    // 한 줄: 이 스킬의 이 단계들이 시작될 때 이 효과를 낸다
    [Serializable]
    public class StepEffect
    {
        [Label("스킬", "이 효과를 붙일 스킬 에셋 (장착한 스킬과 같은 에셋이어야 한다)")]
        public PlayerASkillData Skill;

        [Label("단계 번호", "효과를 낼 단계들 (0부터). 단계 ID를 쓰면 비워 둔다. 예: TooManyBullet의 Skill2, 3, 4번째 동작이면 1, 2, 3")]
        public int[] StepIndices;

        [Label("단계 ID", "효과를 낼 단계들의 ID (스킬 단계의 ID 칸). 번호 대신 ID로 찾으면 스킬의 단계를 넣거나 빼도 어긋나지 않는다. 번호와 ID 중 하나만 맞아도 효과가 난다")]
        public string[] StepIds;

        [Label("효과", "그 단계가 시작되는 순간 낼 효과 (Create > PlayerA > Skill Effect 아래)")]
        public SkillEffect Effect;
    }

    // 한 줄: 이 스킬의 반복 구간을 이 횟수로 돈다 (스킬 에셋의 반복 구간 설정은 그대로, 횟수만 늘린다)
    [Serializable]
    public class LoopEntry
    {
        [Label("스킬", "반복 횟수를 늘릴 스킬 에셋 (장착한 스킬과 같은 에셋이어야 한다)")]
        public PlayerASkillData Skill;

        [Label("반복 횟수", "반복 구간을 돌 횟수. 스킬 에셋의 횟수보다 클 때만 의미가 있다")]
        [Min(1)] public int LoopCount = 3;
    }

    [Label("이름", "UI나 로그에 쓸 증강 이름")]
    [SerializeField] private string _displayName = "Augment";

    [Label("단계 효과", "스킬 단계가 시작될 때 더 낼 효과들")]
    [SerializeField] private StepEffect[] _stepEffects;

    [Label("반복 횟수", "스킬의 반복 구간을 더 도는 설정")]
    [SerializeField] private LoopEntry[] _loopEntries;

    public string DisplayName => _displayName;

    public bool SupportsSkill(PlayerASkillData skill)
    {
        if (skill == null) return false;
        if (_loopEntries != null)
            foreach (var entry in _loopEntries)
                if (entry != null && entry.Skill == skill) return true;
        if (_stepEffects != null)
            foreach (var entry in _stepEffects)
                if (entry != null && entry.Skill == skill && entry.Effect != null) return true;
        return false;
    }

    // 이 증강이 정한 스킬의 반복 횟수. 해당 항목이 없으면 0
    public int GetLoopCount(PlayerASkillData skill)
    {
        int result = 0;

        if (_loopEntries == null)
            return result;

        for (int i = 0; i < _loopEntries.Length; i++)
        {
            LoopEntry entry = _loopEntries[i];

            if (entry != null && entry.Skill == skill)
                result = Mathf.Max(result, entry.LoopCount);
        }

        return result;
    }

    // 스킬 단계가 시작될 때 PlayerAAugmentController가 부른다. 스킬과 단계가 맞는 항목의 효과를 낸다
    public void OnStepStarted(PlayerASkillData skill, int stepIndex, SkillContext context)
    {
        if (_stepEffects == null)
            return;

        for (int i = 0; i < _stepEffects.Length; i++)
        {
            StepEffect entry = _stepEffects[i];

            if (entry == null || entry.Effect == null || entry.Skill != skill || !MatchesStep(entry, skill, stepIndex))
                continue;

            entry.Effect.Execute(context);
        }
    }

    // 번호가 같거나, 그 단계의 ID가 항목의 ID 목록에 있으면 맞는 단계다
    private static bool MatchesStep(StepEffect entry, PlayerASkillData skill, int stepIndex)
    {
        if (Contains(entry.StepIndices, stepIndex))
            return true;

        if (entry.StepIds == null || skill == null || skill.Steps == null || stepIndex < 0 || stepIndex >= skill.Steps.Length)
            return false;

        string id = skill.Steps[stepIndex].Id;

        if (string.IsNullOrEmpty(id))
            return false;

        for (int i = 0; i < entry.StepIds.Length; i++)
        {
            if (entry.StepIds[i] == id)
                return true;
        }

        return false;
    }

    // 스킬에서 단계를 빼거나 ID를 바꿔서 가리키던 단계가 없어졌으면 알려 준다 (편집기에서만). 안 알리면 효과가 조용히 안 나온다
    private void OnValidate()
    {
        WarnBadStepReferences();
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void WarnBadStepReferences()
    {
        if (_stepEffects == null)
            return;

        for (int i = 0; i < _stepEffects.Length; i++)
        {
            StepEffect entry = _stepEffects[i];

            if (entry == null || entry.Skill == null || entry.Skill.Steps == null)
                continue;

            int count = entry.Skill.Steps.Length;

            if (entry.StepIndices != null)
            {
                foreach (int index in entry.StepIndices)
                {
                    if (index < 0 || index >= count)
                        Debug.LogWarning($"증강 '{name}'의 단계 효과 {i}번이 스킬 '{entry.Skill.name}'에 없는 단계 번호 {index}를 가리킵니다 (단계 {count}개).", this);
                }
            }

            if (entry.StepIds != null)
            {
                foreach (string id in entry.StepIds)
                {
                    if (entry.Skill.IndexOfStep(id) < 0)
                        Debug.LogWarning($"증강 '{name}'의 단계 효과 {i}번이 스킬 '{entry.Skill.name}'에 없는 단계 ID '{id}'를 가리킵니다.", this);
                }
            }
        }
    }

    private static bool Contains(int[] indices, int value)
    {
        if (indices == null)
            return false;

        for (int i = 0; i < indices.Length; i++)
        {
            if (indices[i] == value)
                return true;
        }

        return false;
    }
}
