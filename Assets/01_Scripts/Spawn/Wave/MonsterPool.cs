using Enemy;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using Redcode.Pools;

namespace Spawn.Wave
{
    public class MonsterPool : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private MonsterCatalog _catalog;
        [SerializeField] private Enemy.EnemySlotAllocator _slotAllocator;

        private readonly Dictionary<(MonsterType, int), Pool<WaveMonster>> _pools = new();

        private void Awake()
        {
            foreach (MonsterCatalog.Entry entry in _catalog.Entries)
            {
                // 미리 만든 뒤 상한을 0(무제한)으로 풀고 부족하면 Get이 null 대신 새로 만들게 함
                Pool<WaveMonster> pool = Pool.Create(entry.Prefab, entry.Prewarm, transform).NonLazy().SetCount(0);
                _pools.Add((entry.Type, entry.Id), pool);
            }
        }

        public bool Has(MonsterType type, int id)
        {
            return _catalog.Has(type, id);
        }

        public WaveMonster GetPrefab(MonsterType type, int id)
        {
            foreach (MonsterCatalog.Entry entry in _catalog.Entries)
                if (entry.Type == type && entry.Id == id) return entry.Prefab;
            return null;
        }

        // 신규 SpawnArea/전투 구역도 별도 설정 없이 실제 바닥 높이를 따라간다.
        public WaveMonster Get(MonsterType type, int id, int batch, Vector3 position, Quaternion rotation, bool alignToGround = true)
        {
            Pool<WaveMonster> pool = _pools[(type, id)];
            WaveMonster monster = pool.Get();

            if (monster == null)
            {
                return null;
            }

            monster.Setup(pool, batch, type);

            // 풀 인스턴스는 재사용되므로 꺼낼 때마다 슬롯 할당기를 넣어 준다 (원거리 적은 EnemyChase가 없다)
            if (monster.TryGetComponent(out Enemy.EnemyChase chase))
                chase.Initialize(_slotAllocator);

            // NavMeshAgent는 transform을 옮겨도 따라오지 않아서 Warp로 에이전트째 옮김
            if (monster.TryGetComponent(out NavMeshAgent agent))
            {
                agent.baseOffset = GetPrefab(type, id).GetComponent<NavMeshAgent>().baseOffset;
                agent.Warp(position);
                monster.transform.rotation = rotation;
            }
            else
            {
                monster.transform.SetPositionAndRotation(position, rotation);
            }

            // 풀에서 다시 나온 몬스터는 죽은 상태(HP 0)로 남아 있으므로 HP·상태·발견·공격·속성을 처음 값으로 되돌림
            if (monster.TryGetComponent(out EnemyRestorer restorer))
            {
                restorer.ResetToInitial();
            }

            if (agent != null)
            {
                var grounding = monster.GetComponent<MonsterGroundAlignment>();
                if (alignToGround && grounding == null) grounding = monster.gameObject.AddComponent<MonsterGroundAlignment>();
                if (grounding != null)
                    grounding.Configure(agent, GetPrefab(type, id).GetComponent<NavMeshAgent>().baseOffset, alignToGround);
            }

            return monster;
        }
    }
}
