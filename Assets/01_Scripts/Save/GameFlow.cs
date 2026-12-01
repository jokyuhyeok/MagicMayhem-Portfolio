using System;
using System.IO;
using UnityEngine;

public static class GameFlow
{
    public static event Action SkillProgressChanged;
    private static SaveData s_current;
    public static SaveReadResult LoadStatus { get; private set; }
    public static SaveData Current { get { EnsureLoaded(); return s_current?.Copy(); } }
    public static bool HasSave { get { EnsureLoaded(); return LoadStatus == SaveReadResult.Loaded; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        s_current = null;
        SkillProgressChanged = null;
    }

    private static void EnsureLoaded()
    {
        if (s_current == null) Continue();
    }

    public static bool Continue()
    {
        LoadStatus = SaveSystem.Read(out s_current);
        if (LoadStatus == SaveReadResult.Missing) s_current = new SaveData();
        return LoadStatus == SaveReadResult.Loaded;
    }

    public static void NewGame()
    {
        SaveSystem.Delete();
        s_current = new SaveData();
        LoadStatus = SaveReadResult.Missing;
    }

    public static bool IsRecorded(int stageId)
    {
        EnsureLoaded();
        return s_current?.ClearedStages.Contains(stageId) == true;
    }

    public static bool IsAmbientEnemyDefeated(string id)
    {
        EnsureLoaded();
        return s_current?.DefeatedAmbientEnemies.Contains(id) == true;
    }

    public static bool IsElementStoneCollected(string id)
    {
        EnsureLoaded();
        return s_current?.CollectedElementStones.Contains(id) == true;
    }

    // 수집 기록과 마력석(스킬 강화 재화) 지급을 한 번에 저장해, 같은 돌로 두 번 받지 않게 한다
    public static bool TryCollectElementStone(string id, int currency, out string error)
    {
        EnsureLoaded();
        error = null;
        if (s_current == null || string.IsNullOrWhiteSpace(id) || currency < 0)
        {
            error = "마력석 ID, 보상량 또는 저장 데이터를 확인하세요.";
            return false;
        }
        if (s_current.CollectedElementStones.Contains(id)) return true;
        if (s_current.SkillCurrency > int.MaxValue - currency)
        {
            error = "보유 마력석이 최대치를 넘습니다.";
            return false;
        }
        var next = s_current.Copy();
        next.CollectedElementStones.Add(id);
        next.SkillCurrency += currency;
        return TrySaveProgress(next, out error);
    }

    public static bool TryRecordAmbientDefeat(string id, out string error)
    {
        EnsureLoaded();
        error = null;
        if (s_current == null || string.IsNullOrWhiteSpace(id))
        {
            error = "소규모 전투의 저장 데이터 또는 개체 ID를 확인하세요.";
            return false;
        }
        // 파일 쓰기가 실패해도 이번 플레이에서 이미 처치한 개체는 되살리지 않는다.
        // 다음 정상 저장도 이 기록을 포함한다. 중복 호출은 파일 저장을 재시도한다.
        if (!s_current.DefeatedAmbientEnemies.Contains(id)) s_current.DefeatedAmbientEnemies.Add(id);
        return TrySaveProgress(s_current.Copy(), out error);
    }

    public static bool IsTutorialCompleted
    {
        get
        {
            EnsureLoaded();
            return s_current?.TutorialCompleted == true;
        }
    }

    public static bool TryCompleteTutorial(out string error)
    {
        EnsureLoaded();
        if (s_current == null)
        {
            error = "저장 데이터를 읽을 수 없습니다.";
            return false;
        }
        if (s_current.TutorialCompleted)
        {
            error = null;
            return true;
        }

        SaveData next = s_current.Copy();
        next.TutorialCompleted = true;
        return TrySaveProgress(next, out error);
    }

    public static bool IsAugmentRecorded(int stageId)
    {
        EnsureLoaded();
        return s_current?.Augments.Exists(reward => reward.StageId == stageId) == true;
    }

    public static bool TryCompleteWave(int stageId, int currency, int floor, out string error)
    {
        EnsureLoaded();
        if (s_current == null) { error = "저장 데이터를 읽을 수 없습니다."; return false; }
        if (s_current.ClearedStages.Contains(stageId)) { error = null; return true; }
        var next = s_current.Copy();
        return next.TryCompleteWave(stageId, currency, floor, out error) && TrySaveProgress(next, out error);
    }

    public static bool TryUnlockSkillFloor(int floor, out string error)
    {
        EnsureLoaded();
        if (s_current == null || floor < 0 || floor >= UI.Skill.SkillTreeState.FloorCount)
        { error = "스킬 해금 데이터를 확인하세요."; return false; }
        if (s_current.UnlockedSkillFloors.Contains(floor)) { error = null; return true; }
        var next = s_current.Copy();
        next.UnlockedSkillFloors.Add(floor);
        return TrySaveProgress(next, out error);
    }

    public static bool TryPurchaseSkill(bool isA, int floor, UI.Skill.EnhanceSide side, int cost, out string error)
    {
        EnsureLoaded();
        if (s_current == null) { error = "저장 데이터를 읽을 수 없습니다."; return false; }
        var next = s_current.Copy();
        return next.TryPurchaseSkill(isA, floor, side, cost, out error) && TrySaveProgress(next, out error);
    }

    private static bool TrySaveProgress(SaveData next, out string error)
    {
        try { SaveSystem.Write(next); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                  ex is InvalidDataException || ex is NotSupportedException)
        { error = ex.Message; return false; }
        s_current = next;
        LoadStatus = SaveReadResult.Loaded;
        error = null;
        SkillProgressChanged?.Invoke();
        return true;
    }

    // 엘리트처럼 증강 없이 클리어만 기록함
    public static bool TryRecordClear(int stageId, out string error) => TryRecord(stageId, null, out error);

    public static bool TryRecordClear(int stageId, string augmentId, AugmentGrade grade, out string error) =>
        TryRecord(stageId, new SavedAugment { StageId = stageId, AugmentId = augmentId, Grade = grade }, out error);

    private static bool TryRecord(int stageId, SavedAugment? augment, out string error)
    {
        EnsureLoaded();
        error = null;
        if (s_current == null || (augment.HasValue ? IsAugmentRecorded(stageId) : IsRecorded(stageId)))
        {
            error = s_current == null ? $"Cannot load save ({LoadStatus})" : "Reward already recorded";
            return false;
        }

        var next = s_current.Copy();
        // 스킬 보상으로 먼저 기록한 스테이지에는 증강만 추가하고 현재 체크포인트는 유지한다.
        if (!next.ClearedStages.Contains(stageId))
        {
            next.CheckpointStageId = stageId;
            next.ClearedStages.Add(stageId);
        }
        if (augment.HasValue) next.Augments.Add(augment.Value);
        try
        {
            SaveSystem.Write(next);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                   ex is InvalidDataException || ex is NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
        s_current = next;
        LoadStatus = SaveReadResult.Loaded;
        return true;
    }
}
