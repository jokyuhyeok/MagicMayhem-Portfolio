using System;
using System.Collections.Generic;

namespace Spawn.Wave
{
    public enum WaveMode
    {
        Timed,
        Count
    }

    public enum MonsterType
    {
        Melee,
        Ranged,
        Elite,
        Boss,
    }

    [Serializable]
    public class WaveStageRow
    {
        // 인스펙터 목록에서 Element 0 대신 보이는 이름. 가져오기 도구가 채움
        public string Label;
        public int Id;
        public WaveMode Mode;
        public int InitialTemplate;
        public int PhaseTemplateTwoThirds;
        public int PhaseTemplateOneThird;
        public List<int> Pool = new();

        public float Duration;
        public float SpawnInterval;
        public int RepeatCount;
        public float WaveInterval;
    }

    // 템플릿 하나에 들어가는 몬스터 한 종류
    [Serializable]
    public class TemplateMonster
    {
        public string Label;
        public MonsterType Type;
        public int MonsterId;
        public int Count;
    }

    // 웨이브 한 번에 나오는 몬스터 묶음. 시트에서는 여러 행이지만 가져올 때 번호별로 묶음
    [Serializable]
    public class WaveTemplate
    {
        public string Label;
        public int Id;
        public List<TemplateMonster> Monsters = new();
    }
}
