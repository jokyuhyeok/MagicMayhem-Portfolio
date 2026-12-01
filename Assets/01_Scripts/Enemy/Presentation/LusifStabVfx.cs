using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif 사라졌다 찌르기의 연출. LusifStabSequence의 알림만 읽어 재생하며, 마지막 전환과 2·3페이즈 근거리 2가 같은 연출을 쓴다.
    /// 숨김이 바뀌면 몸을 페이드하고(LusifPhaseAppearance) 사라짐 이펙트를 낸다. 회차마다 등장 낙뢰, 돌진 잔상, 찌르기 타격 또는 충돌 섬광과
    /// 게임필을 내고, 패링 신호를 보낸 순간 신호 이펙트를 구간 길이에 맞춰 재생한다. 끊기면 모두 멈추고 몸을 보이게 한다.
    /// </summary>
    public class LusifStabVfx : MonoBehaviour
    {
        private const int MaxRounds = 8;

        [Header("References")]
        [SerializeField] private LusifStabSequence _stab;
        [SerializeField] private LusifPhaseAppearance _appearance;

        [Header("Effects")]
        [SerializeField] private ParticleSystem[] _vanishEffects;
        [SerializeField] private ParticleSystem[] _appearEffects;
        [SerializeField] private ParticleSystem[] _dashEffects;
        // 패링하지 못한 찌르기의 타격과, 패링 성공(충돌)의 섬광. 찌르기 판정 순간에 둘 중 하나를 낸다
        [SerializeField] private ParticleSystem[] _stabHitEffects;
        [SerializeField] private ParticleSystem[] _clashEffects;
        // 찌르기 패링 신호(보스의 패링 지점). 부품마다 수명을 구간 길이로 맞춰 맞는 순간 닫히게 한다
        [SerializeField] private ParticleSystem[] _parrySignal;

        [Header("Fade")]
        [SerializeField, Min(0f)] private float _fadeOutDuration = 0.25f;
        [SerializeField, Min(0f)] private float _fadeInDuration = 0.12f;

        [Header("Game Feel")]
        [SerializeField] private GameFeelProfile _appearFeel;
        [SerializeField] private GameFeelProfile _stabFeel;
        [SerializeField] private GameFeelProfile _clashFeel;

        private readonly bool[] _clashed = new bool[MaxRounds];

        private void Awake()
        {
            if (_stab == null)
                _stab = GetComponentInParent<LusifStabSequence>();

            if (_appearance == null)
                _appearance = _stab.GetComponentInChildren<LusifPhaseAppearance>();
        }

        private void OnEnable()
        {
            _stab.OnHiddenChanged += OnHiddenChanged;
            _stab.OnStep += OnStep;
            _stab.OnParrySignalSent += OnParrySignalSent;
            StopAll();
        }

        private void OnDisable()
        {
            _stab.OnHiddenChanged -= OnHiddenChanged;
            _stab.OnStep -= OnStep;
            _stab.OnParrySignalSent -= OnParrySignalSent;
            StopAll();
        }

        private void OnHiddenChanged(bool hidden, float duration)
        {
            if (hidden)
            {
                _appearance.FadeTo(0f, Mathf.Min(_fadeOutDuration, duration));
                Play(_vanishEffects);
            }
            else
            {
                _appearance.FadeTo(1f, _fadeInDuration);
            }
        }

        private void OnStep(LusifStabStep step, int index, float duration)
        {
            switch (step)
            {
                case LusifStabStep.Appear:
                    if (index == 0)
                        System.Array.Clear(_clashed, 0, _clashed.Length);

                    Play(_appearEffects);
                    PlayFeel(_appearFeel);
                    break;
                case LusifStabStep.Dash:
                    Play(_dashEffects);
                    break;
                case LusifStabStep.Clash:
                    // 패링 입력은 판정보다 먼저 들어오므로 신호는 지우지 않는다. 원이 끝까지 닫힌 뒤 판정 순간에 지운다
                    if (index >= 0 && index < _clashed.Length)
                        _clashed[index] = true;
                    break;
                case LusifStabStep.Stab:
                    Stop(_parrySignal, true);

                    if (index >= 0 && index < _clashed.Length && _clashed[index])
                    {
                        Play(_clashEffects);
                        PlayFeel(_clashFeel);
                    }
                    else
                    {
                        Play(_stabHitEffects);
                        PlayFeel(_stabFeel);
                    }
                    break;
                case LusifStabStep.Cancel:
                    StopAll();
                    break;
            }
        }

        // 구간 길이만큼 살도록 수명을 맞춰 다시 재생한다 (신호 이펙트는 수명 동안 고리가 닫혀 맞는 순간을 알린다)
        private void OnParrySignalSent(int round, float duration)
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
            if (_appearance != null)
                _appearance.ResetOpacity();

            Stop(_vanishEffects, true);
            Stop(_appearEffects, true);
            Stop(_dashEffects, true);
            Stop(_stabHitEffects, true);
            Stop(_clashEffects, true);
            Stop(_parrySignal, true);
        }

        private static void PlayFeel(GameFeelProfile profile)
        {
            if (profile != null)
                GameFeel.Play(profile);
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
