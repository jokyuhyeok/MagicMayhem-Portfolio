using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif의 페이즈별 외형과 몸의 보이기. 2페이즈(번개 속성)에서는 보라색으로 팔레트를 바꾼 머티리얼을, 3페이즈에서는 원래 텍스처(T_Lusif) 머티리얼을 쓴다.
    /// 전환 공격의 폭발 순간 섬광에 맞춰 바꾸고, 그 밖에는 현재 페이즈에 맞춘다(복구로 1페이즈가 되면 원래대로, 폭발 뒤 끊기면 원래대로).
    /// 페이드 요청을 받으면 현재 페이즈 머티리얼의 투명 사본으로 바꿔 투명도를 이징으로 움직이고, 완전히 보이면 원래 머티리얼로 돌린다.
    /// 몸 머티리얼은 이 컴포넌트만 바꾼다.
    /// </summary>
    public class LusifPhaseAppearance : MonoBehaviour
    {
        private static readonly int s_tweakTransparencyId = Shader.PropertyToID("_Tweak_transparency");

        // 투명 사본의 투명도 조정값. 이 범위를 불투명도 0~1에 대응시킨다 (UTS: -1이면 보이지 않고 0.3부터 완전히 불투명하다)
        private const float HiddenTweak = -1f;
        private const float OpaqueTweak = 0.3f;

        [SerializeField] private LusifAttack _attack;
        [SerializeField] private LusifPhaseTransition _transition;
        [SerializeField] private Renderer _body;
        // 1페이즈 머티리얼(몸에 처음 붙어 있던 것)의 투명 사본. 페이드 중에만 쓴다. 비워 두면 2페이즈 사본을 쓴다
        [SerializeField] private Material _phase1FadeMaterial;
        [SerializeField] private Material _phase2Material;
        // 2페이즈 머티리얼의 투명 사본 (UTS 투명 모드). 페이드 중에만 쓴다
        [SerializeField] private Material _phase2FadeMaterial;
        [SerializeField] private Material _phase3Material;
        // 3페이즈 머티리얼의 투명 사본 (UTS 투명 모드). 페이드 중에만 쓴다
        [SerializeField] private Material _phase3FadeMaterial;

        private Material _phase1Material;
        // 원래 머티리얼을 잡았는지. 씬 로드에서는 다른 컴포넌트(LusifStabVfx)의 OnEnable이 이 Awake보다 먼저 ResetOpacity를 부를 수 있어,
        // 몸 머티리얼을 처음 바꾸기 전에 반드시 잡는다
        private bool _phase1Captured;
        private Material _fadeInstance;
        // 지금 투명 사본을 만든 원본. 페이즈가 바뀌어 원본이 달라지면 사본을 다시 만든다
        private Material _fadeSource;
        private int _phase = 1;
        private float _opacity = 1f;
        private bool _fading;
        private float _fadeFrom;
        private float _fadeTo;
        private float _fadeStart;
        private float _fadeDuration;

        public float Opacity => _opacity;

        private void Awake()
        {
            if (_attack == null)
                _attack = GetComponentInParent<LusifAttack>();

            if (_transition == null)
                _transition = GetComponentInParent<LusifPhaseTransition>();

            CapturePhase1Material();
        }

        // 몸에 처음 붙어 있던 머티리얼을 1페이즈 머티리얼로 한 번만 기억한다. 몸 머티리얼을 바꾸는 모든 곳보다 먼저 부른다
        private void CapturePhase1Material()
        {
            if (_phase1Captured)
                return;

            _phase1Material = _body.sharedMaterial;
            _phase1Captured = true;
        }

        private void OnEnable()
        {
            _attack.OnBossPhaseChanged += OnBossPhaseChanged;
            _transition.OnStep += OnStep;
            Apply(_attack.BossPhase);
        }

        private void OnDisable()
        {
            _attack.OnBossPhaseChanged -= OnBossPhaseChanged;
            _transition.OnStep -= OnStep;
        }

        private void OnDestroy()
        {
            if (_fadeInstance != null)
                Destroy(_fadeInstance);
        }

        private void Update()
        {
            if (!_fading)
                return;

            float progress = _fadeDuration > 0f ? Mathf.Clamp01((Time.time - _fadeStart) / _fadeDuration) : 1f;
            // 사라질 때는 빠르게 흐려졌다가 끝에서 느려지고, 나타날 때는 느리게 시작해 끝에서 또렷해진다
            float eased = _fadeTo < _fadeFrom ? EnemyEasing.OutCubic(progress) : EnemyEasing.InQuad(progress);
            SetOpacity(Mathf.Lerp(_fadeFrom, _fadeTo, eased));

            if (progress >= 1f)
                _fading = false;
        }

        // 현재 불투명도에서 target까지 duration초 동안 바꾼다. 0이면 몸을 감추고, 1이면 원래 머티리얼로 돌린다
        public void FadeTo(float target, float duration)
        {
            _fadeFrom = _opacity;
            _fadeTo = Mathf.Clamp01(target);
            _fadeStart = Time.time;
            _fadeDuration = duration;
            _fading = true;

            if (duration <= 0f)
                Update();
        }

        // 진행 중인 페이드를 멈추고 바로 완전히 보이게 한다 (끊김·복구)
        public void ResetOpacity()
        {
            _fading = false;
            SetOpacity(1f);
        }

        private void OnBossPhaseChanged(int phase)
        {
            Apply(phase);
        }

        private void OnStep(LusifPhaseTransitionStep step, bool blocked)
        {
            if (step == LusifPhaseTransitionStep.Blast)
                Apply(2);
            else if (step == LusifPhaseTransitionStep.Cancel)
                Apply(_attack.BossPhase);
        }

        private void Apply(int phase)
        {
            CapturePhase1Material();
            _phase = phase;

            if (_opacity >= 1f)
                _body.sharedMaterial = PhaseMaterial;
        }

        private Material PhaseMaterial => _phase >= 3 && _phase3Material != null ? _phase3Material : _phase >= 2 ? _phase2Material : _phase1Material;

        private Material PhaseFadeMaterial => _phase >= 3 && _phase3FadeMaterial != null ? _phase3FadeMaterial
            : _phase <= 1 && _phase1FadeMaterial != null ? _phase1FadeMaterial
            : _phase2FadeMaterial;

        private void SetOpacity(float opacity)
        {
            CapturePhase1Material();
            _opacity = opacity;

            if (opacity >= 1f)
            {
                _body.enabled = true;
                _body.sharedMaterial = PhaseMaterial;
                return;
            }

            // 다 사라지면 그림자도 남지 않도록 렌더러를 끈다
            if (opacity <= 0f)
            {
                _body.enabled = false;
                return;
            }

            if (_fadeInstance == null || _fadeSource != PhaseFadeMaterial)
            {
                if (_fadeInstance != null)
                    Destroy(_fadeInstance);

                _fadeSource = PhaseFadeMaterial;
                _fadeInstance = new Material(_fadeSource);
            }

            _fadeInstance.SetFloat(s_tweakTransparencyId, Mathf.Lerp(HiddenTweak, OpaqueTweak, opacity));
            _body.enabled = true;
            _body.sharedMaterial = _fadeInstance;
        }
    }
}
