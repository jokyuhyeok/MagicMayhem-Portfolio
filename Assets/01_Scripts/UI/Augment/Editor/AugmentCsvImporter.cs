using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// 메뉴 Data/Import Augment CSV : Assets/08_Data/Augment/*.csv 로 AugmentData·AugmentDatabase 갱신
// 갱신 기준은 id. 수치·이름·설명만 덮어쓰고 Icon 같은 Unity쪽 값은 그대로 둠
public static class AugmentCsvImporter
{
    private const string Root = "Assets/08_Data/Augment";
    private const string DbPath = Root + "/AugmentDatabase.asset";
    private const string AugmentsPath = Root + "/Augments.csv";
    private const string WeightsPath = Root + "/GradeWeights.csv";

    [MenuItem("Data/Import Augment CSV")]
    public static void Import()
    {
        if (!File.Exists(AugmentsPath) || !File.Exists(WeightsPath))
        {
            Debug.LogError($"[Augment] CSV 파일을 확인하세요: {AugmentsPath}, {WeightsPath}");
            return;
        }

        string augments = File.ReadAllText(AugmentsPath, Encoding.UTF8);
        string weights = File.ReadAllText(WeightsPath, Encoding.UTF8);
        var db = LoadOrCreateDb();
        ImportAugments(db, Parse(augments));
        ImportWeights(db, Parse(weights));

        EditorUtility.SetDirty(db);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Augment] 가져오기 완료: 증강 {db.Augments.Count}개, 등급 가중치 {string.Join("/", db.GradeWeights)}");
    }

    private static AugmentDatabase LoadOrCreateDb()
    {
        Directory.CreateDirectory(Root);
        var db = AssetDatabase.LoadAssetAtPath<AugmentDatabase>(DbPath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<AugmentDatabase>();
            AssetDatabase.CreateAsset(db, DbPath);
        }
        return db;
    }

    private static void ImportAugments(AugmentDatabase db, List<string[]> rows)
    {
        if (rows.Count == 0) throw new FormatException("증강 CSV가 비어 있습니다.");
        var header = rows[0];
        header[0] = header[0].TrimStart('\uFEFF');
        int Col(string name) => Array.IndexOf(header, name);
        int cId = Col("id"), cName = Col("name"), cStat = Col("stat_type"), cKind = Col("value_kind"),
            cS = Col("silver"), cG = Col("gold"), cP = Col("prism"), cDesc = Col("select_description"), cConfirm = Col("confirm_description");
        if (cDesc < 0) cDesc = Col("description_template");
        int[] required = { cId, cName, cStat, cKind, cS, cG, cP, cDesc };
        if (Array.Exists(required, col => col < 0)) throw new FormatException("증강 CSV 필수 열이 없습니다.");
        int last = Mathf.Max(required);
        var seen = new HashSet<string>();
        var imported = new List<AugmentData>();
        for (int i = 1; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.Length <= cId || string.IsNullOrWhiteSpace(r[cId])) continue;
            if (r.Length <= last || (cConfirm >= 0 && r.Length <= cConfirm)) throw new FormatException($"CSV {i + 1}행의 열이 부족합니다.");
            string id = r[cId].Trim();
            if (!seen.Add(id)) throw new FormatException($"중복 증강 ID: {id}");
            var old = db.Augments.Find(p => p != null && p.Id == id);
            var augment = old == null ? new AugmentData() : JsonUtility.FromJson<AugmentData>(JsonUtility.ToJson(old));
            augment.Id = id;
            augment.Available = true;
            augment.DisplayName = r[cName].Trim();
            if (!Enum.TryParse(r[cStat].Trim(), true, out augment.Stat) || !Enum.IsDefined(typeof(AugmentStat), augment.Stat)) throw new FormatException($"잘못된 stat_type: {r[cStat]}");
            if (!Enum.TryParse(r[cKind].Trim(), true, out augment.Kind) || !Enum.IsDefined(typeof(AugmentValueKind), augment.Kind)) throw new FormatException($"잘못된 value_kind: {r[cKind]}");
            float Number(int col)
            {
                if (!float.TryParse(r[col], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value) || float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                    throw new FormatException($"CSV {i + 1}행의 수치가 잘못되었습니다.");
                return value;
            }
            augment.Silver = Number(cS);
            augment.Gold = Number(cG);
            augment.Prism = Number(cP);
            if ((augment.Stat == AugmentStat.AttackPower || augment.Stat == AugmentStat.BasicAttackPower || augment.Stat == AugmentStat.SkillDamage || augment.Stat == AugmentStat.ElementGain) && augment.Kind != AugmentValueKind.Percent)
                throw new FormatException($"{id}: 공격·속성 강화는 Percent여야 합니다.");
            augment.DescriptionTemplate = r[cDesc];
            augment.ConfirmDescriptionTemplate = cConfirm >= 0 ? r[cConfirm] : "";
            imported.Add(augment);
        }
        if (imported.Count < 3) throw new FormatException("선택지에는 증강이 최소 3개 필요합니다.");
        // 이전 저장 기록은 조회 가능하게 남기되 신규 추첨에서는 제외한다.
        foreach (var old in db.Augments)
            if (old != null && !seen.Contains(old.Id)) { old.Available = false; imported.Add(old); }
        db.Augments = imported;
    }

    private static void ImportWeights(AugmentDatabase db, List<string[]> rows)
    {
        var w = new float[Enum.GetValues(typeof(AugmentGrade)).Length];
        for (int i = 1; i < rows.Count; i++)
        {
            if (rows[i].Length < 2 || !Enum.TryParse(rows[i][0].Trim(), true, out AugmentGrade g)) continue;
            w[(int)g] = float.Parse(rows[i][1], System.Globalization.CultureInfo.InvariantCulture);
        }
        db.GradeWeights = w;
    }

    // 따옴표·쉼표·줄바꿈을 처리하는 최소 CSV 파서
    private static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Count > 1 || row[0] != "") rows.Add(row.ToArray());
                row.Clear();
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row.ToArray()); }
        return rows;
    }
}
