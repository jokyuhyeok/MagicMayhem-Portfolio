using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif 3페이즈 강화 패턴(강화 근거리 1·2, 강화 원거리)의 보스 쪽 연출. LusifPhase3Patterns의 단계 알림만 읽어 재생하며 판정 코드는 건드리지 않는다.
    /// 패턴·단계(와 순서)마다 이펙트를 재생하고, 내려치기 패링 신호를 보낸 순간 신호 이펙트를 구간 길이에 맞춰 재생한다. 끊기면 재생 중인 연출을 멈춘다.
    /// 장판·불기둥은 장판 프리팹이, 날아가는 참격과 창은 투사체 프리팹이 스스로 연출한다.
    /// </summary>
    public class LusifPhase3Vfx : MonoBehaviour
    {
        [Serializable]
        private class StepEffects
        {
            public LusifAttackPattern Pattern;
            public LusifPhase3Step Step;
            // 단계의 순서(타격 순서, 발사 순서). -1이면 순서와 관계없이 재생한다
            public int Index = -1;
            public ParticleSystem[] Effects;
        }

        [Header("References")]
        [SerializeField] private LusifPhase3Patterns _patterns;

        [Header("Effects")]
        [SerializeField] private StepEffects[] _steps;
        // 내려치기 패링 신호(보스의 패링 지점). 부품마다 수명을 구간 길이로 맞춰 맞는 순간 닫히게 한다
        [SerializeField] private ParticleSystem[] _parrySignal;

        private void Awake()
        {
            if (_patterns == null)
                _patterns = GetComponentInParent<LusifPhase3Patterns>();
        }

        private void OnEnable()
        {
            _patterns.OnStep += OnStep;
            _patterns.OnParrySignalSent += OnParrySignalSent;
            StopAll();
        }

        private void OnDisable()
        {
            _patterns.OnStep -= OnStep;
            _patterns.OnParrySignalSent -= OnParrySignalSent;
            StopAll();
        }

        private void OnStep(LusifAttackPattern pattern, LusifPhase3Step step, int index)
        {
            if (step == LusifPhase3Step.Cancel)
            {
                StopAll();
                return;
            }

            // 내려치기 판정 순간 신호 고리가 끝까지 닫힌 뒤 지운다
            if (step == LusifPhase3Step.Hit)
                Stop(_parrySignal, true);

            if (_steps == null)
                return;

            foreach (StepEffects entry in _steps)
            {
                if (entry.Pattern == pattern && entry.Step == step && (entry.Index < 0 || entry.Index == index))
                    Play(entry.Effects);
            }
        }

        // 구간 길이만큼 살도록 수명을 맞춰 다시 재생한다
        private void OnParrySignalSent(float duration)
        {
            if (_parrySignal == null)
                return;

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

        private void StopAll()
        {
            Stop(_parrySignal, true);

            if (_steps == null)
                return;

            foreach (StepEffects entry in _steps)
                Stop(entry.Effects, true);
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

        private static void Stop(ParticleSystem[] systems, bool clear)
        {
            if (systems == null)
                return;

            ParticleSystemStopBehavior behavior = clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting;

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                    system.Stop(true, behavior);
            }
        }
    }
}
