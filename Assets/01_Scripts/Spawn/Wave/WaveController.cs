using UnityEngine;
using System;
using System.Collections.Generic;

namespace Spawn.Wave
{
    public class WaveController : MonoBehaviour
    {
        [SerializeField] private WaveDatabase _database;
        [SerializeField] private MonsterPool _monsterPool;
        [SerializeField] private MonsterSpawnEffect _spawnEffect;

        public bool BlockActivation { get; internal set; }
        public WavePoint ActiveWave { get; internal set; }
        public WaveDatabase Database => _database;
        public MonsterPool MonsterPool => _monsterPool;

        private readonly Dictionary<int, WavePoint> _waves = new();

        public bool Register(WavePoint wave)
        {
            if (_waves.TryAdd(wave.StageId, wave)) return true;
            Debug.LogError($"Duplicate wave stage ID {wave.StageId}", wave);
            return false;
        }

        public void Unregister(WavePoint wave)
        {
            if (TryGetWave(wave.StageId, out var registered) && registered == wave)
                _waves.Remove(wave.StageId);
        }

        public bool TryGetWave(int id, out WavePoint wave) => _waves.TryGetValue(id, out wave);

        // 웨이브 UI(WaveHudView)용 알림. 시작 / 취소(전멸·중단)는 WavePoint가 부른다. 클리어는 OnWaveCleared
        public event Action<WavePoint> OnWaveStarted;
        public event Action<WavePoint> OnWaveAborted;
        internal void ReportStarted(WavePoint wave) => OnWaveStarted?.Invoke(wave);
        internal void ReportAborted(WavePoint wave) => OnWaveAborted?.Invoke(wave);

        // 취소 사유 문구. AbortRun 직전에 넣으면 WaveHudView가 실패 배너에 쓰고 비운다. 비어 있으면 기본 문구
        public string AbortReason { get; set; }

        // 엘리트 웨이브면 해금할 스킬 층을 돌려줌. 일반 웨이브거나 등록되지 않은 스테이지면 false
        public bool TryGetSkillFloor(int stageId, out int floor)
        {
            floor = TryGetWave(stageId, out WavePoint wave) ? wave.UnlockSkillFloor : -1;
            return floor >= 0;
        }

        // 이 층을 클리어 보상으로 여는 웨이브가 있는지 (예: 튜토리얼 웨이브가 1층을 엶)
        public bool HasSkillFloorReward(int floor)
        {
            foreach (WavePoint wave in _waves.Values)
                if (wave.UnlockSkillFloor == floor) return true;
            return false;
        }

        // 보상 NPC 연결 여부. NPC 활성화 시점은 WavePoint가 결정한다.
        public bool HasRewardNpc(int stageId) => TryGetWave(stageId, out WavePoint wave) && wave.HasRewardNpc;

        public void AbortAll()
        {
            foreach (var wave in _waves.Values) wave.AbortRun();
        }

        public event Action<int> OnWaveCleared;

        public void ReportCleared(int stageId)
        {
            Debug.Log($"[Wave] stage {stageId} 클리어");
            OnWaveCleared?.Invoke(stageId);
        }

        // skipSpawnEffect: 생성 연출을 건너뜀. 속성 기믹 웨이브는 입구 뒤에서 원래 모습으로 보여 준다.
        // 그 밖의 웨이브는 보스를 뺀 몬스터를 투명 효과로 숨겨 두었다가 웨이브가 시작되면 디졸브로 드러낸다 (MonsterSpawnEffect.PlayHidden)
        // revealNow: 숨겨 둔 몬스터를 바로 드러낼지 (웨이브 전 미리 배치면 false). alignToGround: 꺼낸 몬스터를 바닥 경사에 맞출지 (MonsterPool.Get)
        public List<WaveMonster> Spawn(int templateId, int batch, IReadOnlyDictionary<MonsterType, SpawnArea> spawnAreas, bool skipSpawnEffect = false, bool revealNow = true,
            bool alignToGround = true)
        {
            WaveTemplate template = _database.GetTemplate(templateId);

            // 종류별 마릿수를 먼저 세고, 영역마다 그만큼 위치를 한 번에 받음. occupied를 공유해 다른 영역 몬스터와도 겹치지 않게 함
            Dictionary<MonsterType, int> counts = new();
            foreach (TemplateMonster entry in template.Monsters)
            {
                counts[entry.Type] = counts.GetValueOrDefault(entry.Type) + entry.Count;
            }

            List<Vector3> occupied = new();
            Dictionary<MonsterType, List<Pose>> poses = new();
            foreach (KeyValuePair<MonsterType, int> pair in counts)
            {
                List<Pose> list = new();
                spawnAreas[pair.Key].GetPoses(pair.Value, occupied, list);
                poses[pair.Key] = list;
            }

            List<WaveMonster> spawned = new();
            Dictionary<MonsterType, int> next = new();
            foreach (TemplateMonster entry in template.Monsters)
            {
                for (int i = 0; i < entry.Count; i++)
                {
                    int index = next.GetValueOrDefault(entry.Type);
                    next[entry.Type] = index + 1;

                    Pose pose = poses[entry.Type][index];
                    WaveMonster monster = _monsterPool.Get(entry.Type, entry.MonsterId, batch, pose.position, pose.rotation, alignToGround);

                    if (monster == null)
                    {
                        Debug.LogError($"[Wave] 몬스터를 꺼내지 못함: {entry.Type} {entry.MonsterId}");
                        foreach (WaveMonster done in spawned)
                        {
                            done.ForceReturn();
                        }
                        return null;
                    }

                    if (_spawnEffect && !skipSpawnEffect && entry.Type != MonsterType.Boss)
                        _spawnEffect.PlayHidden(monster, _monsterPool.GetPrefab(entry.Type, entry.MonsterId), revealNow);
                    spawned.Add(monster);
                }
            }

            return spawned;
        }
    }
}

