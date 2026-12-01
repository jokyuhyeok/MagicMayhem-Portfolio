using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 원거리 공격 단계(Windup, Strike, Recovery)에 맞춰 이펙트를 재생한다.
    /// 판정 코드는 건드리지 않고 <see cref="EnemyRangedAttack"/>의 이벤트만 구독한다.
    /// </summary>
    public class EnemyRangedAttackVfx : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private EnemyRangedAttack _attack;

        [Header("Effects")]
        [SerializeField] private ParticleSystem[] _windup;
        [SerializeField] private ParticleSystem[] _strike;
        [SerializeField] private ParticleSystem[] _recovery;

        private bool _isPlaying;

        private void Awake()
        {
            if (_attack == null)
                _attack = GetComponentInParent<EnemyRangedAttack>();
        }

        private void OnEnable()
        {
            if (_attack == null)
                return;

            _attack.OnPhaseChanged += OnPhaseChanged;
            _attack.OnFinished += OnFinished;
            StopAll();
        }

        private void OnDisable()
        {
            if (_attack != null)
            {
                _attack.OnPhaseChanged -= OnPhaseChanged;
                _attack.OnFinished -= OnFinished;
            }

            StopAll();
        }

        private void Update()
        {
            // 공격이 피격이나 사망으로 중간에 끊기면 OnFinished가 오지 않으므로 직접 정리한다
            if (_isPlaying && !_attack.enabled)
                StopAll();
        }

        private void OnPhaseChanged(EnemyAttackPhase phase)
        {
            _isPlaying = true;

            switch (phase)
            {
                case EnemyAttackPhase.Windup:
                    Play(_windup);
                    break;
                case EnemyAttackPhase.Strike:
                    Stop(_windup, true);
                    Play(_strike);
                    break;
                case EnemyAttackPhase.Recovery:
                    Play(_recovery);
                    break;
            }
        }

        private void OnFinished()
        {
            _isPlaying = false;
            Stop(_windup, true);
        }

        private void StopAll()
        {
            _isPlaying = false;
            Stop(_windup, true);
            Stop(_strike, true);
            Stop(_recovery, true);
        }

        private static void Play(ParticleSystem[] systems)
        {
            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Play(true);
            }
        }

        private static void Stop(ParticleSystem[] systems, bool clear)
        {
            ParticleSystemStopBehavior behavior = clear
                ? ParticleSystemStopBehavior.StopEmittingAndClear
                : ParticleSystemStopBehavior.StopEmitting;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Stop(true, behavior);
            }
        }
    }
}
