using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif의 공격 이펙트. LusifAttack의 알림만 읽어 패턴별 예고·타격 이펙트와 패링 신호 이펙트를 재생한다.
    /// 판정 코드는 건드리지 않는다. 타격 이펙트는 패턴 안의 타격 순서(근거리 1은 왼쪽 0, 오른쪽 1)대로 넣으며,
    /// 휘두르기를 시작하는 순간(OnSwing) 재생해 발톱이 지나가는 동안 그어지게 한다. 휘두르기 알림이 없는 타격(원거리)은 타격 순간 재생한다.
    /// 착탄 이펙트(Impacts)는 패턴과 관계없이 타격 순간 재생한다.
    /// </summary>
    public class LusifAttackVfx : MonoBehaviour
    {
        [Serializable]
        private class PatternEffects
        {
            // 공격이 시작될 때 재생하고, 첫 타격에서 멈춘다
            public ParticleSystem[] Windup;
            // 타격 순서대로. 항목이 모자라면 그 타격은 아무것도 재생하지 않는다
            public HitEffects[] Hits;
        }

        [Serializable]
        private class HitEffects
        {
            public ParticleSystem[] Effects;
            // 타격 순간(OnStrike)에 재생한다. 근거리 패턴의 착탄처럼 휘두르기보다 늦게 나와야 하는 이펙트용
            public ParticleSystem[] Impacts;
        }

        [Header("References")]
        [SerializeField] private LusifAttack _attack;

        [Header("Patterns")]
        [SerializeField] private PatternEffects _melee1;
        [SerializeField] private PatternEffects _melee2;
        [SerializeField] private PatternEffects _ranged;
        [SerializeField] private PatternEffects _approach;

        [Header("Parry Signal")]
        // 패링 구간이 열린 동안 재생한다. 수명을 구간 길이에 맞춰 타격 순간에 함께 끝난다
        [SerializeField] private ParticleSystem[] _parrySignal;

        private bool _isPlaying;

        private void Awake()
        {
            if (_attack == null)
                _attack = GetComponentInParent<LusifAttack>();
        }

        private void OnEnable()
        {
            _attack.OnPhaseChanged += OnPhaseChanged;
            _attack.OnSwing += OnSwing;
            _attack.OnStrike += OnStrike;
            _attack.OnFinished += OnFinished;
            _attack.OnParrySignalSent += OnParrySignalSent;
            StopAll();
        }

        private void OnDisable()
        {
            _attack.OnPhaseChanged -= OnPhaseChanged;
            _attack.OnSwing -= OnSwing;
            _attack.OnStrike -= OnStrike;
            _attack.OnFinished -= OnFinished;
            _attack.OnParrySignalSent -= OnParrySignalSent;
            StopAll();
        }

        private void Update()
        {
            // 공격이 경직·그로기·사망으로 중간에 끊기면 끝 알림이 오지 않으므로 직접 정리한다
            if (_isPlaying && !_attack.enabled)
                StopAll();
        }

        private void OnPhaseChanged(EnemyAttackPhase phase)
        {
            if (phase != EnemyAttackPhase.Windup)
                return;

            _isPlaying = true;
            Play(GetEffects(_attack.CurrentPattern)?.Windup);
        }

        private void OnSwing(LusifAttackPattern pattern, int hitIndex)
        {
            PlayHit(pattern, hitIndex);
        }

        // 휘두르기 알림이 있는 패턴(근거리, 접근)은 타격 이펙트를 이미 재생했으므로 타격 순간에는 착탄 이펙트만 재생한다
        private void OnStrike(LusifAttackPattern pattern, int hitIndex)
        {
            if (pattern == LusifAttackPattern.Ranged)
                PlayHit(pattern, hitIndex);

            HitEffects hit = GetHit(GetEffects(pattern), hitIndex);

            if (hit != null)
                Play(hit.Impacts);
        }

        private void PlayHit(LusifAttackPattern pattern, int hitIndex)
        {
            PatternEffects effects = GetEffects(pattern);

            if (effects == null)
                return;

            _isPlaying = true;
            Stop(effects.Windup);
            Play(GetHit(effects, hitIndex)?.Effects);
        }

        private static HitEffects GetHit(PatternEffects effects, int hitIndex)
        {
            if (effects?.Hits == null || hitIndex < 0 || hitIndex >= effects.Hits.Length)
                return null;

            return effects.Hits[hitIndex];
        }

        private void OnParrySignalSent(float duration)
        {
            foreach (ParticleSystem system in _parrySignal)
            {
                if (system == null)
                    continue;

                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = system.main;
                main.startLifetime = duration;
                system.Play(false);
            }
        }

        private void OnFinished()
        {
            _isPlaying = false;

            foreach (PatternEffects effects in new[] { _melee1, _melee2, _ranged, _approach })
                Stop(effects?.Windup);
        }

        private PatternEffects GetEffects(LusifAttackPattern pattern)
        {
            return pattern switch
            {
                LusifAttackPattern.Melee1 => _melee1,
                LusifAttackPattern.Melee2 => _melee2,
                LusifAttackPattern.Ranged => _ranged,
                LusifAttackPattern.Approach => _approach,
                // 페이즈 전환 연출은 LusifPhaseTransitionVfx가 맡는다
                _ => null
            };
        }

        private void StopAll()
        {
            _isPlaying = false;
            Stop(_parrySignal);

            foreach (PatternEffects effects in new[] { _melee1, _melee2, _ranged, _approach })
            {
                if (effects == null)
                    continue;

                Stop(effects.Windup);

                if (effects.Hits == null)
                    continue;

                foreach (HitEffects hit in effects.Hits)
                {
                    Stop(hit.Effects);
                    Stop(hit.Impacts);
                }
            }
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

        private static void Stop(ParticleSystem[] systems)
        {
            if (systems == null)
                return;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
