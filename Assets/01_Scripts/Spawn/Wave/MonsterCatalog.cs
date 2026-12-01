using UnityEngine;
using System;
using System.Collections.Generic;

namespace Spawn.Wave
{
    [CreateAssetMenu(fileName = "MonsterCatalog", menuName = "Wave/MonsterCatalog")]
    public class MonsterCatalog : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public MonsterType Type;
            public int Id;
            public WaveMonster Prefab;

            [Min(0)] public int Prewarm = 16;
        }

        [Header("Entries")]
        [SerializeField] private List<Entry> _entries = new();

        public IReadOnlyList<Entry> Entries => _entries;

        public bool Has(MonsterType type, int id)
        {
            return _entries.Exists(entry => entry.Type == type && entry.Id == id);
        }
    }
}