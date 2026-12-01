namespace UI.Skill
{
    // 전투에서 Q·E·R 스킬을 쓸 수 있는지 판단하는 유일한 기준.
    // SkillKey 값은 스킬창의 층 번호와 같다 (Q = 1층, E = 2층, R = 3층). 층이 열리면 대리와 부장의 같은 키가 함께 열린다.
    // 열린 층은 저장 데이터(SaveData.UnlockedSkillFloors)가 가진다. 웨이브 클리어와 GameFlow.TryUnlockSkillFloor가 여기에 기록한다.
    // 스킬 해금이 진행되는 씬(EliteSkillReward가 있는 씬)에서만 잠그고, 그 밖의 테스트 씬은 모두 열려 있다.
    public static class SkillUnlocks
    {
        private static int s_enforcers;

        // 해금 진행이 있는 씬이 켜지는 동안 잠금을 적용한다 (EliteSkillReward가 부른다)
        public static void Enforce() => s_enforcers++;

        public static void Release()
        {
            if (s_enforcers > 0) s_enforcers--;
        }

        public static bool IsUnlocked(SkillKey key)
        {
            if (s_enforcers <= 0) return true;

            // 저장 데이터를 읽지 못하면 잠그지 않는다 (스킬을 영영 못 쓰는 상태를 피한다)
            SaveData data = GameFlow.Current;
            return data == null || data.UnlockedSkillFloors.Contains((int)key);
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => s_enforcers = 0;
    }
}
