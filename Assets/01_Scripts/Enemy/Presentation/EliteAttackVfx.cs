using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 엘리트 공격 단계(Windup, Strike, Recovery)에 맞춰, 진행 중인 패턴(근거리 / 원거리 / 구체 일제 발사)의 이펙트를 재생한다.
    /// 판정 코드는 건드리지 않고 <see cref="EliteAttack"/>의 이벤트와 진행 패턴만 읽는다.
    /// </summary>
    public class EliteAttackVfx : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private EliteAttack _attack;

        [Header("Melee Effects")]
        [SerializeField] private ParticleSystem[] _meleeWindup;
        [SerializeField] private ParticleSystem[] _meleeStrike;
        [SerializeField] private ParticleSystem[] _meleeRecovery;

        [Header("Ranged Effects")]
        [SerializeField] private ParticleSystem[] _rangedWindup;
        [SerializeField] private ParticleSystem[] _rangedStrike;
        [SerializeField] private ParticleSystem[] _rangedRecovery;

        [Header("Melee Hit Effects")]
        // 다타 근거리(EliteAttack의 근거리 타 목록)를 쓸 때 타 번호(0부터) 순서대로 넣는다. 단발 근거리는 위 Melee Effects를 쓴다
        [SerializeField] private ComboHitEffects[] _meleeHits;

        [Header("Volley Effects")]
        // 구체 일제 발사 단계별 이펙트. 구체 자체의 모습은 구체 투사체 프리팹이 가진다
        [SerializeField] private ParticleSystem[] _volleyWindup;
        [SerializeField] private ParticleSystem[] _volleyStrike;
        [SerializeField] private ParticleSystem[] _volleyRecovery;

        [Header("Combo Effects")]
        // 타 번호(0부터) 순서대로 넣는다. 타에 이펙트가 없거나 항목이 모자라면 그 타는 아무것도 재생하지 않는다
        [SerializeField] private ComboHitEffects[] _comboHits;

        [Header("Parry Signal")]
        // 패링 구간이 열린 동안 재생한다. 수명을 구간 길이에 맞춰, 타격 순간에 함께 끝난다
        [SerializeField] private ParticleSystem[] _parrySignal;
        // 다타 근거리 마지막 타의 패링 구간 이펙트. 비워 두면 위 이펙트를 쓴다
        [SerializeField] private ParticleSystem[] _meleeParrySignal;

        [System.Serializable]
        private class ComboHitEffects
        {
            public ParticleSystem[] Windup;
            public ParticleSystem[] Strike;
            public ParticleSystem[] Recovery;
        }

        private bool _isPlaying;

        private void Awake()
        {
            if (_attack == null)
                _attack = GetComponentInParent<EliteAttack>();
        }

        private void OnEnable()
        {
            _attack.OnPhaseChanged += OnPhaseChanged;
            _attack.OnComboPhaseChanged += OnComboPhaseChanged;
            _attack.OnFinished += OnFinished;
            _attack.OnParrySignalSent += OnParrySignalSent;
            StopAll();
        }

        private void OnDisable()
        {
            _attack.OnPhaseChanged -= OnPhaseChanged;
            _attack.OnComboPhaseChanged -= OnComboPhaseChanged;
            _attack.OnFinished -= OnFinished;
            _attack.OnParrySignalSent -= OnParrySignalSent;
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
            // 콤보·다타 근거리 이펙트는 타별 단계 알림(OnComboPhaseChanged)으로 재생한다. 단발 이펙트가 잘못 나오지 않게 건너뛴다
            if (_attack.IsMultiHit)
                return;

            _isPlaying = true;

            ParticleSystem[] windup, strike, recovery;

            switch (_attack.CurrentPattern)
            {
                case EliteAttackPattern.Melee:
                    (windup, strike, recovery) = (_meleeWindup, _meleeStrike, _meleeRecovery);
                    break;
                case EliteAttackPattern.Volley:
                    (windup, strike, recovery) = (_volleyWindup, _volleyStrike, _volleyRecovery);
                    break;
                default:
                    (windup, strike, recovery) = (_rangedWindup, _rangedStrike, _rangedRecovery);
                    break;
            }

            switch (phase)
            {
                case EnemyAttackPhase.Windup:
                    Play(windup);
                    break;
                case EnemyAttackPhase.Strike:
                    Stop(windup);
                    Play(strike);
                    break;
                case EnemyAttackPhase.Recovery:
                    Play(recovery);
                    break;
            }
        }

        private void OnComboPhaseChanged(int hitIndex, EnemyAttackPhase phase)
        {
            ComboHitEffects[] hits = _attack.CurrentPattern == EliteAttackPattern.Melee ? _meleeHits : _comboHits;

            if (hits == null || hitIndex < 0 || hitIndex >= hits.Length)
                return;

            _isPlaying = true;
            ComboHitEffects hit = hits[hitIndex];

            switch (phase)
            {
                case EnemyAttackPhase.Windup:
                    Play(hit.Windup);
                    break;
                case EnemyAttackPhase.Strike:
                    Stop(hit.Windup);
                    Play(hit.Strike);
                    break;
                case EnemyAttackPhase.Recovery:
                    Play(hit.Recovery);
                    break;
            }
        }

        private void OnParrySignalSent(float duration)
        {
            bool useMelee = _attack.CurrentPattern == EliteAttackPattern.Melee && _meleeParrySignal != null && _meleeParrySignal.Length > 0;

            foreach (ParticleSystem system in useMelee ? _meleeParrySignal : _parrySignal)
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
            Stop(_meleeWindup);
            Stop(_rangedWindup);
            Stop(_volleyWindup);
            StopHits(_comboHits, windupOnly: true);
            StopHits(_meleeHits, windupOnly: true);
        }

        private static void StopHits(ComboHitEffects[] hits, bool windupOnly)
        {
            if (hits == null)
                return;

            foreach (ComboHitEffects hit in hits)
            {
                Stop(hit.Windup);

                if (windupOnly)
                    continue;

                Stop(hit.Strike);
                Stop(hit.Recovery);
            }
        }

        private void StopAll()
        {
            _isPlaying = false;
            Stop(_meleeWindup);
            Stop(_meleeStrike);
            Stop(_meleeRecovery);
            Stop(_rangedWindup);
            Stop(_rangedStrike);
            Stop(_rangedRecovery);
            Stop(_volleyWindup);
            Stop(_volleyStrike);
            Stop(_volleyRecovery);
            Stop(_parrySignal);
            Stop(_meleeParrySignal);
            StopHits(_comboHits, windupOnly: false);
            StopHits(_meleeHits, windupOnly: false);
        }

#if UNITY_EDITOR
        private const float PreviewDuration = 2f;

        private ParticleSystem[] _previewSystems;
        private double _previewLastTime;
        private double _previewElapsed;

        // 이펙트 확인용 버튼. 공격 로직과 상관없이 콤보 타의 타격 이펙트만 재생한다.
        // 플레이 모드가 아니면 에디터가 파티클을 진행시키지 않으므로 직접 시뮬레이션으로 진행시키고 끝나면 지운다
        [Sirenix.OdinInspector.Button("콤보 타격 이펙트 재생", Sirenix.OdinInspector.ButtonSizes.Large)]
        private void PreviewComboStrike(int hit = 1)
        {
            int index = hit - 1;

            if (_comboHits == null || index < 0 || index >= _comboHits.Length || _comboHits[index].Strike == null)
            {
                Debug.LogWarning($"{hit}타 타격 이펙트가 설정되어 있지 않다.", this);
                return;
            }

            if (Application.isPlaying)
            {
                Play(_comboHits[index].Strike);
                return;
            }

            StopPreview();
            _previewSystems = _comboHits[index].Strike;

            foreach (ParticleSystem system in _previewSystems)
            {
                if (system != null)
                    system.Simulate(0f, true, true);
            }

            _previewElapsed = 0d;
            _previewLastTime = UnityEditor.EditorApplication.timeSinceStartup;
            UnityEditor.EditorApplication.update += StepPreview;
        }

        private void StepPreview()
        {
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            float delta = (float)(now - _previewLastTime);
            _previewLastTime = now;
            _previewElapsed += delta;

            foreach (ParticleSystem system in _previewSystems)
            {
                if (system != null)
                    system.Simulate(delta, true, false);
            }

            UnityEditor.SceneView.RepaintAll();

            if (_previewElapsed >= PreviewDuration)
                StopPreview();
        }

        private void StopPreview()
        {
            UnityEditor.EditorApplication.update -= StepPreview;

            if (_previewSystems == null)
                return;

            foreach (ParticleSystem system in _previewSystems)
            {
                if (system != null)
                {
                    system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    system.Clear(true);
                }
            }

            _previewSystems = null;
            UnityEditor.SceneView.RepaintAll();
        }
#endif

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
