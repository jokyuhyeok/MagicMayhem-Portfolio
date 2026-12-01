namespace UI.Skill
{
    public enum EnhanceSide { None, Left, Right }

    // 트리의 표시 상태. 구매와 재화 차감은 GameFlow에서 저장에 성공한 뒤 복원한다.
    public class SkillTreeState
    {
        public const int FloorCount = 3;

        private readonly bool[] _unlocked = new bool[FloorCount];
        private readonly EnhanceSide[] _picked = new EnhanceSide[FloorCount];

        public bool IsUnlocked(int floor) => _unlocked[floor];

        public EnhanceSide PickedAt(int floor) => _picked[floor];

        public void UnlockFloor(int floor) => _unlocked[floor] = true;

        public bool CanPick(int floor) => floor >= 0 && floor < FloorCount && _unlocked[floor] && _picked[floor] == EnhanceSide.None;

        public void Restore(SaveData data, bool isA)
        {
            System.Array.Clear(_unlocked, 0, FloorCount);
            System.Array.Clear(_picked, 0, FloorCount);
            if (data == null) return;
            foreach (int floor in data.UnlockedSkillFloors) _unlocked[floor] = true;
            foreach (var purchase in data.SkillPurchases)
                if (purchase.IsA == isA) _picked[purchase.Floor] = purchase.Side;
        }
    }
}
