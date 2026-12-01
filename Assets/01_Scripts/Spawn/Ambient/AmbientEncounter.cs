using System;
using System.Collections.Generic;
using System.Linq;
using Enemy;
using Spawn.Wave;
using UnityEngine;
using UnityEngine.AI;

namespace Spawn.Ambient
{
    public class AmbientEncounter : MonoBehaviour
    {
        [Serializable]
        public class SpawnEntry
        {
            public string EnemyId;
            public MonsterType Type;
            [Min(1)] public int MonsterId = 1;
            public Transform SpawnPoint;
        }

        [Tooltip("저장에 사용하는 고유 ID. 구역을 복제했다면 반드시 다른 ID로 변경하세요.")]
        [SerializeField] private string _encounterId;
        [SerializeField] private Transform _center;
        [SerializeField, Min(1f)] private float _activationRadius = 22f;
        [SerializeField, Min(2f)] private float _combatRadius = 16f;
        [SerializeField] private SpawnEntry[] _spawnEntries = Array.Empty<SpawnEntry>();
        [SerializeField] private MonsterPool _pool;

        private PartyManager _party;
        private WaveController _waves;
        private readonly Dictionary<WaveMonster, SpawnEntry> _borrowed = new();
        private bool _spawned;
        private float _nextCheck;

        private string Key(SpawnEntry entry) => _encounterId + "/" + entry.EnemyId;

        private void Start()
        {
            if (_pool == null) _pool = FindFirstObjectByType<MonsterPool>();
            _party = FindFirstObjectByType<PartyManager>();
            _waves = FindFirstObjectByType<WaveController>();
            var ids = new HashSet<string>();
            bool valid = _pool != null && _party != null && _center != null &&
                !string.IsNullOrWhiteSpace(_encounterId) && _spawnEntries.Length > 0 &&
                GameFlow.Current != null;
            foreach (var entry in _spawnEntries)
            {
                valid &= entry != null && !string.IsNullOrWhiteSpace(entry.EnemyId) && ids.Add(entry.EnemyId) &&
                    entry.SpawnPoint != null && _pool != null && _pool.Has(entry.Type, entry.MonsterId);
                if (entry?.SpawnPoint != null && _center != null)
                    valid &= FlatDistance(entry.SpawnPoint.position, _center.position) < _combatRadius - 1f;
                if (entry != null && _pool != null && _pool.Has(entry.Type, entry.MonsterId))
                {
                    var prefab = _pool.GetPrefab(entry.Type, entry.MonsterId);
                    valid &= prefab != null && prefab.GetComponent<NavMeshAgent>() != null &&
                        prefab.GetComponent<EnemyHealth>() != null && prefab.GetComponent<EnemyStateMachine>() != null;
                }
            }
            valid &= FindObjectsByType<AmbientEncounter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Count(e => e._encounterId == _encounterId) == 1;
            if (!valid)
            {
                Debug.LogError("[Ambient] 구역 ID 중복, 몬스터 ID, 스폰 지점 또는 참조를 확인하세요.", this);
                enabled = false;
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y;
            return Vector3.Distance(a, b);
        }

        private void Update()
        {
            if (_spawned || Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.2f;
            if (_party == null || _party.IsDefeated || _party.Current == null ||
                (_waves != null && _waves.BlockActivation)) return;
            if (FlatDistance(_party.Current.Transform.position, _center.position) > _activationRadius) return;
            _spawned = true;
            foreach (var entry in _spawnEntries)
            {
                if (GameFlow.IsAmbientEnemyDefeated(Key(entry))) continue;
                if (_borrowed.Values.Contains(entry)) continue;
                var prefab = _pool.GetPrefab(entry.Type, entry.MonsterId);
                var agent = prefab.GetComponent<NavMeshAgent>();
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (!NavMesh.SamplePosition(entry.SpawnPoint.position, out var hit, 2f, filter))
                {
                    Debug.LogError($"[Ambient] {entry.EnemyId}의 스폰 지점 근처에 NavMesh가 없습니다.", this);
                    _spawned = false;
                    _nextCheck = Time.time + 3f;
                    continue;
                }
                var monster = _pool.Get(entry.Type, entry.MonsterId, 0, hit.position, entry.SpawnPoint.rotation, true);
                if (monster == null)
                {
                    _spawned = false;
                    _nextCheck = Time.time + 3f;
                    continue;
                }
                _borrowed.Add(monster, entry);
                monster.OnDied += OnDied;
                monster.OnReturning += OnReturning;
                var leash = monster.GetComponent<AmbientEnemyLeash>();
                if (leash == null) leash = monster.gameObject.AddComponent<AmbientEnemyLeash>();
                leash.Bind(_center, hit.position, entry.SpawnPoint.rotation, _combatRadius);
            }
        }

        private void OnDied(WaveMonster monster)
        {
            if (_borrowed.TryGetValue(monster, out var entry) &&
                !GameFlow.TryRecordAmbientDefeat(Key(entry), out string error))
                Debug.LogError($"[Ambient] 처치 기록 저장 실패: {error}", this);
        }

        private void OnReturning(WaveMonster monster)
        {
            monster.OnDied -= OnDied;
            monster.OnReturning -= OnReturning;
            if (monster.TryGetComponent<AmbientEnemyLeash>(out var leash)) leash.Unbind();
            _borrowed.Remove(monster);
        }

        public void ResetEncounter()
        {
            foreach (var monster in _borrowed.Keys.ToArray())
            {
                if (monster == null)
                {
                    _borrowed.Remove(monster);
                    continue;
                }
                OnReturning(monster);
                monster.ForceReturn();
            }
            _spawned = false;
        }

        private void OnDisable() => ResetEncounter();

        private void OnDrawGizmosSelected()
        {
            if (_center == null) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(_center.position, _activationRadius);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(_center.position, _combatRadius);
            foreach (var entry in _spawnEntries)
                if (entry?.SpawnPoint != null)
                {
                    Gizmos.color = Color.red;
                    Gizmos.DrawWireSphere(entry.SpawnPoint.position, 0.5f);
                    Gizmos.DrawRay(entry.SpawnPoint.position, entry.SpawnPoint.forward * 2f);
                }
        }
    }
}
