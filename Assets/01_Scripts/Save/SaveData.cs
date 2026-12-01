using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UI.Skill;

[Serializable, JsonObject(ItemRequired = Required.Always)]
public struct SavedSkillPurchase
{
    public bool IsA;
    public int Floor;
    public EnhanceSide Side;
}

[Serializable, JsonObject(ItemRequired = Required.Always)]
public struct SavedAugment
{
    public int StageId;
    public string AugmentId;
    public AugmentGrade Grade;
}

[Serializable, JsonObject(ItemRequired = Required.Always)]
public class SaveData
{
    public const int CurrentVersion = 1;
    public int Version = CurrentVersion;
    public int CheckpointStageId;
    public List<int> ClearedStages = new();
    public List<SavedAugment> Augments = new();
    [JsonProperty(Required = Required.Default)] public bool TutorialCompleted;
    [JsonProperty(Required = Required.Default)] public int SkillCurrency;
    [JsonProperty(Required = Required.Default)] public List<int> UnlockedSkillFloors = new();
    [JsonProperty(Required = Required.Default)] public List<SavedSkillPurchase> SkillPurchases = new();
    [JsonProperty(Required = Required.Default)] public List<string> DefeatedAmbientEnemies = new();
    [JsonProperty(Required = Required.Default)] public List<string> CollectedElementStones = new();

    public SaveData Copy() => new()
    {
        Version = Version,
        CheckpointStageId = CheckpointStageId,
        ClearedStages = new List<int>(ClearedStages),
        Augments = new List<SavedAugment>(Augments),
        TutorialCompleted = TutorialCompleted,
        SkillCurrency = SkillCurrency,
        UnlockedSkillFloors = new List<int>(UnlockedSkillFloors),
        SkillPurchases = new List<SavedSkillPurchase>(SkillPurchases),
        DefeatedAmbientEnemies = new List<string>(DefeatedAmbientEnemies),
        CollectedElementStones = new List<string>(CollectedElementStones)
    };

    public bool TryCompleteWave(int stageId, int currency, int floor, out string error)
    {
        error = null;
        if (stageId <= 0 || currency < 0 || floor < -1 || floor >= SkillTreeState.FloorCount)
        {
            error = "잘못된 웨이브 보상 설정입니다.";
            return false;
        }
        if (ClearedStages.Contains(stageId)) return true;
        if (SkillCurrency > int.MaxValue - currency)
        {
            error = "보유 재화가 최대치를 넘습니다.";
            return false;
        }
        ClearedStages.Add(stageId);
        CheckpointStageId = stageId;
        SkillCurrency += currency;
        if (floor >= 0 && !UnlockedSkillFloors.Contains(floor)) UnlockedSkillFloors.Add(floor);
        return true;
    }

    public bool TryPurchaseSkill(bool isA, int floor, EnhanceSide side, int cost, out string error)
    {
        error = null;
        if (floor < 0 || floor >= SkillTreeState.FloorCount || !UnlockedSkillFloors.Contains(floor) ||
            (side != EnhanceSide.Left && side != EnhanceSide.Right) || cost <= 0)
            error = "구매할 수 없는 강화 노드입니다.";
        else if (SkillPurchases.Exists(p => p.IsA == isA && p.Floor == floor))
            error = "이미 강화한 스킬입니다.";
        else if (SkillCurrency < cost)
            error = "강화 재화가 부족합니다.";
        if (error != null) return false;
        SkillCurrency -= cost;
        SkillPurchases.Add(new SavedSkillPurchase { IsA = isA, Floor = floor, Side = side });
        return true;
    }

    // 클리어한 스테이지마다 증강이 붙는 건 아님(엘리트는 스킬 해금 보상). 증강 기록은 클리어한 스테이지에만, 한 번씩만 있어야 함
    public bool IsValidCheckpoint()
    {
        if (CollectedElementStones == null) return false;
        var stoneIds = new HashSet<string>();
        foreach (string id in CollectedElementStones)
            if (string.IsNullOrWhiteSpace(id) || !stoneIds.Add(id)) return false;
        if (DefeatedAmbientEnemies == null) return false;
        var ambientIds = new HashSet<string>();
        foreach (string id in DefeatedAmbientEnemies)
            if (string.IsNullOrWhiteSpace(id) || !ambientIds.Add(id)) return false;
        if (Version != CurrentVersion || ClearedStages == null || Augments == null ||
            SkillCurrency < 0 || UnlockedSkillFloors == null || SkillPurchases == null ||
            (ClearedStages.Count == 0 ? CheckpointStageId != 0 : ClearedStages[ClearedStages.Count - 1] != CheckpointStageId)) return false;

        var floors = new HashSet<int>();
        foreach (int floor in UnlockedSkillFloors)
            if (floor < 0 || floor >= SkillTreeState.FloorCount || !floors.Add(floor)) return false;
        var purchases = new HashSet<int>();
        foreach (var purchase in SkillPurchases)
            if (!floors.Contains(purchase.Floor) ||
                (purchase.Side != EnhanceSide.Left && purchase.Side != EnhanceSide.Right) ||
                !purchases.Add(purchase.Floor * 2 + (purchase.IsA ? 0 : 1))) return false;

        var cleared = new HashSet<int>();
        foreach (int stage in ClearedStages)
        {
            if (stage <= 0 || !cleared.Add(stage)) return false;
        }

        var rewarded = new HashSet<int>();
        foreach (var reward in Augments)
        {
            if (!cleared.Contains(reward.StageId) || !rewarded.Add(reward.StageId) ||
                string.IsNullOrWhiteSpace(reward.AugmentId) || !Enum.IsDefined(typeof(AugmentGrade), reward.Grade))
                return false;
        }
        return true;
    }
}
