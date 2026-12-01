using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 페이즈 전환 양초의 연출. 생성될 때(OnEnable) 불씨를, 켜질 때 불꽃과 보호막을 재생하고,
    /// 필드 전체 공격을 막아 낼 때 LusifPhaseTransitionVfx의 요청으로 막아 내기 섬광을 재생한다.
    /// </summary>
    [RequireComponent(typeof(LusifCandle))]
    public class LusifCandleVfx : MonoBehaviour
    {
        [SerializeField] private ParticleSystem[] _onSpawn;
        [SerializeField] private ParticleSystem[] _onLit;
        [SerializeField] private ParticleSystem[] _onBlock;

        private LusifCandle _candle;

        private void Awake()
        {
            _candle = GetComponent<LusifCandle>();
        }

        private void OnEnable()
        {
            _candle.OnLit += OnLit;
            Play(_onSpawn);
        }

        private void OnDisable()
        {
            _candle.OnLit -= OnLit;
        }

        public void PlayBlock()
        {
            Play(_onBlock);
        }

        private void OnLit()
        {
            Play(_onLit);
        }

        private static void Play(ParticleSystem[] systems)
        {
            if (systems == null)
                return;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Play(true);
            }
        }
    }
}
