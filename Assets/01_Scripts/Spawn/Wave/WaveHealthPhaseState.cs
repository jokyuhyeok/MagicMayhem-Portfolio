namespace Spawn.Wave
{
    // 각 전투에서 체력 경계가 한 번씩만 발동하도록 기억한다.
    public sealed class WaveHealthPhaseState
    {
        private int _triggered;

        // bit 1: 체력 2/3, bit 2: 체력 1/3. 즉사 시에는 증원을 소환하지 않는다.
        public int Advance(float healthRatio)
        {
            if (healthRatio <= 0f)
            {
                _triggered = 3;
                return 0;
            }

            int reached = healthRatio <= 1f / 3f ? 3 : healthRatio <= 2f / 3f ? 1 : 0;
            int newTriggers = reached & ~_triggered;
            _triggered |= reached;
            return newTriggers;
        }

        public void Reset()
        {
            _triggered = 0;
        }
    }
}
