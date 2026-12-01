using UnityEngine;
using UnityEditor;
using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;

namespace Spawn.Wave.Editor
{
    public static class WaveCsvImporter
    {
        private const string DataFolder = "Assets/08_Data/Wave";
        private const string DatabasePath = DataFolder + "/WaveDatabase.asset";
        private const string StagesPath = DataFolder + "/WaveStages.csv";
        private const string TemplatesPath = DataFolder + "/WaveTemplates.csv";

        private static List<string[]> ReadCsv(string path)
        {
            List<string[]> rows = new();
            foreach (string line in File.ReadAllLines(path))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                rows.Add(line.Split(','));
            }

            return rows;
        }

        private static int Column(string[] header, string name)
        {
            int index = Array.FindIndex(header, cell => cell.Trim() == name);
            if (index < 0)
            {
                Debug.LogError($"[Wave] CSV 에 '{name} 열이 없음");
            }

            return index;
        }

        private static int ToInt(string cell)
        {
            return string.IsNullOrWhiteSpace(cell) ? 0 : int.Parse(cell.Trim(), CultureInfo.InvariantCulture);
        }

        private static float ToFloat(string cell)
        {
            return string.IsNullOrWhiteSpace(cell) ? 0 : float.Parse(cell, CultureInfo.InvariantCulture);
        }

        private static TEnum ToEnum<TEnum>(string cell) where TEnum : struct, Enum
        {
            return Enum.Parse<TEnum>(cell, true);
        }

        // 방식별 필수 값과 풀을 확인함. 문제가 있으면 이유를 남기고 false
        private static bool IsValidStage(WaveStageRow stage)
        {
            if (stage.Mode == WaveMode.Timed && (stage.Duration <= 0f || stage.SpawnInterval <= 0f))
                return Invalid(stage, "시간제 duration과 spawn_interval은 0보다 커야 함");

            if (stage.Mode == WaveMode.Count && (stage.RepeatCount < 0 || (stage.RepeatCount > 0 && stage.WaveInterval <= 0f)))
                return Invalid(stage, "횟수제 repeat_count는 0 이상, 추가 웨이브가 있으면 wave_interval은 0보다 커야 함");

            // 랜덤 웨이브가 실제로 나오는 스테이지만 풀이 필요함. 직전 제외 뽑기라 서로 다른 번호 2개 이상
            bool usesPool = stage.Mode == WaveMode.Timed
                ? stage.SpawnInterval < stage.Duration
                : stage.RepeatCount > 0;
            if (usesPool && new HashSet<int>(stage.Pool).Count < 2)
                return Invalid(stage, "template_pool은 서로 다른 번호 2개 이상");

            return true;
        }

        private static bool Invalid(WaveStageRow stage, string reason)
        {
            Debug.LogError($"[Wave] stage {stage.Id}: {reason}");
            return false;
        }

        // 헤더로 열을 찾고 한 줄씩 WaveStageRow로 바꿈. 하나라도 잘못되면 null
        private static List<WaveStageRow> ReadStages(List<string[]> rows)
        {
            string[] header = rows[0];
            int idColumn = Column(header, "wave_stage_id");
            int modeColumn = Column(header, "mode");
            int initialColumn = Column(header, "initial_template");
            int twoThirdsColumn = Column(header, "phase_template_two_thirds");
            int oneThirdColumn = Column(header, "phase_template_one_third");
            int poolColumn = Column(header, "template_pool");
            int durationColumn = Column(header, "duration");
            int spawnIntervalColumn = Column(header, "spawn_interval");
            int repeatCountColumn = Column(header, "repeat_count");
            int waveIntervalColumn = Column(header, "wave_interval");
            if (Mathf.Min(idColumn, modeColumn, initialColumn, twoThirdsColumn, oneThirdColumn,
                    poolColumn, durationColumn, spawnIntervalColumn, repeatCountColumn, waveIntervalColumn) < 0)
                return null;

            List<WaveStageRow> stages = new();
            HashSet<int> ids = new();
            for (int i = 1; i < rows.Count; i++)
            {
                string[] row = rows[i];
                WaveStageRow stage = new()
                {
                    Id = ToInt(row[idColumn]),
                    Mode = ToEnum<WaveMode>(row[modeColumn]),
                    InitialTemplate = ToInt(row[initialColumn]),
                    PhaseTemplateTwoThirds = ToInt(row[twoThirdsColumn]),
                    PhaseTemplateOneThird = ToInt(row[oneThirdColumn]),
                    Pool = new List<int>(Array.ConvertAll(row[poolColumn].Split(';', StringSplitOptions.RemoveEmptyEntries), ToInt)),
                    Duration = ToFloat(row[durationColumn]),
                    SpawnInterval = ToFloat(row[spawnIntervalColumn]),
                    RepeatCount = ToInt(row[repeatCountColumn]),
                    WaveInterval = ToFloat(row[waveIntervalColumn]),
                };
                stage.Label = $"Stage {stage.Id} · {stage.Mode}";

                if (!ids.Add(stage.Id))
                {
                    Invalid(stage, "같은 wave_stage_id가 두 번 있음");
                    return null;
                }

                if (!IsValidStage(stage))
                {
                    return null;
                }
                stages.Add(stage);
            }

            return stages;
        }

        // 템플릿 행을 같은 번호끼리 묶고 수량과 템플릿별 총합(최대 8)을 확인함. 잘못되면 null
        private static List<WaveTemplate> ReadTemplates(List<string[]> rows)
        {
            const int MaxMonstersPerTemplate = 8;

            string[] header = rows[0];
            int templateColumn = Column(header, "template_id");
            int typeColumn = Column(header, "monster_type");
            int monsterColumn = Column(header, "monster_id");
            int countColumn = Column(header, "count");
            if (Mathf.Min(templateColumn, typeColumn, monsterColumn, countColumn) < 0)
            {
                return null;
            }

            List<WaveTemplate> templates = new();
            Dictionary<int, WaveTemplate> byId = new();
            for (int i = 1; i < rows.Count; i++)
            {
                string[] row = rows[i];
                int id = ToInt(row[templateColumn]);
                TemplateMonster monster = new()
                {
                    Type = ToEnum<MonsterType>(row[typeColumn]),
                    MonsterId = ToInt(row[monsterColumn]),
                    Count = ToInt(row[countColumn])
                };
                monster.Label = $"{monster.Type} {monster.MonsterId} × {monster.Count}";

                if (monster.Count <= 0)
                {
                    Debug.LogError($"[Wave] template {id}: count는 1 이상이어야 함");
                    return null;
                }

                // 처음 나온 번호면 템플릿을 새로 만들고, 이미 있으면 그 템플릿에 몬스터를 추가함
                if (!byId.TryGetValue(id, out WaveTemplate template))
                {
                    template = new WaveTemplate { Id = id };
                    byId.Add(id, template);
                    templates.Add(template);
                }

                template.Monsters.Add(monster);
            }

            foreach (WaveTemplate template in templates)
            {
                int total = 0;
                foreach (TemplateMonster monster in template.Monsters)
                {
                    total += monster.Count;
                }

                if (total > MaxMonstersPerTemplate)
                {
                    Debug.LogError($"[Wave] template {template.Id}: 총 {total}마리, 최대 {MaxMonstersPerTemplate}마리");
                    return null;
                }

                template.Label = $"Template {template.Id} · {total}마리";
            }

            return templates;
        }

        [MenuItem("Data/Import WaveCSV")]
        private static void Import()
        {
            WaveDatabase database = AssetDatabase.LoadAssetAtPath<WaveDatabase>(DatabasePath);
            if (database == null)
            {
                Debug.LogError($"[Wave] {DatabasePath}에 WaveDatabase 없음");
                return;
            }

            if (!File.Exists(StagesPath) || !File.Exists(TemplatesPath))
            {
                Debug.Log($"[Wave] CSV파일 없음: {StagesPath}, {TemplatesPath}");
                return;
            }

            List<WaveStageRow> stages = ReadStages(ReadCsv(StagesPath));
            List<WaveTemplate> templates = ReadTemplates(ReadCsv(TemplatesPath));
            if (stages == null || templates == null)
            {
                return;
            }

            database.SetData(stages, templates);
            EditorUtility.SetDirty(database);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Wave] 가져오기 완료 : 스테이지 {stages.Count}개, 템플릿 {templates.Count}개");
        }
    }
}
