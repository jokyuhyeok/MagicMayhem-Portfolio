using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 스킬 단계에 ID를 채우고, 증강과 반복 구간이 번호 대신 ID로 단계를 찾게 바꾼다.
// 이미 ID가 있는 단계는 건드리지 않으므로 여러 번 실행해도 안전하다. 새로 만든 스킬에 단계를 더한 뒤 다시 실행하면 빈 칸만 채운다.
public static class SkillStepIdTools
{
    [MenuItem("PlayerA/Skill/Assign Step IDs And Convert Augments")]
    private static void AssignAndConvert()
    {
        int filledSteps = 0;
        int convertedEntries = 0;
        int skippedEntries = 0;

        foreach (PlayerASkillData skill in LoadAll<PlayerASkillData>())
            filledSteps += FillIds(skill);

        foreach (PlayerAAugmentData augment in LoadAll<PlayerAAugmentData>())
        {
            ConvertAugment(augment, ref convertedEntries, ref skippedEntries);
        }

        AssetDatabase.SaveAssets();

        Debug.Log($"단계 ID 정리: 빈 ID {filledSteps}개 채움, 증강 항목 {convertedEntries}개를 ID로 바꿈, {skippedEntries}개는 번호가 범위를 벗어나 그대로 둠.");
    }

    // 비어 있는 단계 ID를 상태 이름으로 채운다 (한 스킬 안에서 겹치면 번호를 붙인다). 반복 구간의 ID도 함께 채운다
    private static int FillIds(PlayerASkillData skill)
    {
        var serialized = new SerializedObject(skill);
        SerializedProperty steps = serialized.FindProperty("_steps");
        var used = new HashSet<string>();
        int filled = 0;

        for (int i = 0; i < steps.arraySize; i++)
        {
            string existing = steps.GetArrayElementAtIndex(i).FindPropertyRelative("Id").stringValue;

            if (!string.IsNullOrEmpty(existing))
                used.Add(existing);
        }

        for (int i = 0; i < steps.arraySize; i++)
        {
            SerializedProperty step = steps.GetArrayElementAtIndex(i);
            SerializedProperty id = step.FindPropertyRelative("Id");

            if (!string.IsNullOrEmpty(id.stringValue))
                continue;

            string candidate = step.FindPropertyRelative("StateName").stringValue;

            if (used.Contains(candidate))
                candidate = $"{candidate}_{i}";

            used.Add(candidate);
            id.stringValue = candidate;
            filled++;
        }

        // 반복 구간은 지금 번호가 가리키는 단계의 ID로 고정한다
        if (steps.arraySize > 0 && skill.LoopCount > 1)
        {
            SetLoopId(serialized, "_loopStartId", steps, skill.LoopStart);
            SetLoopId(serialized, "_loopEndId", steps, skill.LoopEnd);
        }

        if (serialized.ApplyModifiedPropertiesWithoutUndo())
            EditorUtility.SetDirty(skill);

        return filled;
    }

    private static void SetLoopId(SerializedObject serialized, string field, SerializedProperty steps, int index)
    {
        SerializedProperty loopId = serialized.FindProperty(field);

        if (loopId == null || !string.IsNullOrEmpty(loopId.stringValue) || index < 0 || index >= steps.arraySize)
            return;

        loopId.stringValue = steps.GetArrayElementAtIndex(index).FindPropertyRelative("Id").stringValue;
    }

    // 증강의 단계 번호를 ID로 바꾼다. 번호가 스킬의 단계 범위를 벗어난 항목은 사람이 보도록 그대로 둔다
    private static void ConvertAugment(PlayerAAugmentData augment, ref int converted, ref int skipped)
    {
        var serialized = new SerializedObject(augment);
        SerializedProperty entries = serialized.FindProperty("_stepEffects");

        for (int i = 0; i < entries.arraySize; i++)
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(i);
            var skill = entry.FindPropertyRelative("Skill").objectReferenceValue as PlayerASkillData;
            SerializedProperty indices = entry.FindPropertyRelative("StepIndices");

            if (skill == null || indices.arraySize == 0)
                continue;

            var ids = new List<string>();
            bool valid = true;

            for (int k = 0; k < indices.arraySize; k++)
            {
                int index = indices.GetArrayElementAtIndex(k).intValue;

                if (index < 0 || index >= skill.Steps.Length || string.IsNullOrEmpty(skill.Steps[index].Id))
                {
                    valid = false;
                    break;
                }

                ids.Add(skill.Steps[index].Id);
            }

            if (!valid)
            {
                skipped++;
                continue;
            }

            SerializedProperty stepIds = entry.FindPropertyRelative("StepIds");
            stepIds.arraySize = ids.Count;

            for (int k = 0; k < ids.Count; k++)
                stepIds.GetArrayElementAtIndex(k).stringValue = ids[k];

            indices.arraySize = 0;
            converted++;
        }

        if (serialized.ApplyModifiedPropertiesWithoutUndo())
            EditorUtility.SetDirty(augment);
    }

    private static List<T> LoadAll<T>() where T : Object
    {
        var result = new List<T>();

        foreach (string guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));

            if (asset != null)
                result.Add(asset);
        }

        return result;
    }
}
