using System;
using System.Collections.Generic;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif 마지막 전환의 연출. LusifFinalTransition의 단계 알림만 읽어 재생하며 판정 코드는 건드리지 않는다.
    /// 단계마다 이펙트를 재생하고, 공중 등장·참격 패링·참격에 게임필(히트스톱·흔들림)을 낸다.
    /// 찌르기 3회의 연출(등장 낙뢰, 돌진 잔상, 찌르기 타격·충돌, 찌르기 패링 신호)과 숨김·나타남의 몸 페이드는 LusifStabVfx가 맡는다.
    /// 휘두르기를 마치면 거대한 참격을 보스 앞에서 플레이어까지 점점 커지며 날아가게 옮기고, 닿는 순간(판정) 참격을 지우고
    /// 화면 갈라짐(ScreenSplitEffect)의 진행도를 이징으로 움직인다(빠르게 벌어짐 → 잠시 유지 → 부드럽게 합쳐짐).
    /// 참격 패링 신호를 보낸 순간 신호 이펙트를 구간 길이에 맞춰 재생하고, 날아오는 참격을 따라다니게 둔다.
    /// 거대한 참격을 날리는 순간 보스 자리에서 화면 전체 임팩트(깜빡이는 보라 빗살)와 버티는 카메라(ImpactBurstSequence)를 재생한다.
    /// 전기 구름처럼 바닥에 머무는 이펙트는 전환을 시작한 자리에 두고 보스를 따라가지 않게 떼어 낸다. 끊기면 모두 즉시 원래대로 돌린다.
    /// </summary>
    public class LusifFinalTransitionVfx : MonoBehaviour
    {
        [Serializable]
        private class StepEffects
        {
            public LusifFinalStep Step;
            // 단계의 순서(찌르기 회차 등). -1이면 순서와 관계없이 재생한다
            public int Index = -1;
            public ParticleSystem[] Effects;
            // 반복 재생하는 이펙트(전기 구름, 기 모으기 등)를 이 단계에서 멈춘다
            public bool StopOnStep;
            public LusifFinalStep StopStep;
        }

        [Header("References")]
        [SerializeField] private LusifFinalTransition _transition;

        [Header("Effects")]
        [SerializeField] private StepEffects[] _steps;
        // 참격 패링 성공(충돌)에 참격 순간 재생한다
        [SerializeField] private ParticleSystem[] _clashEffects;
        // 패링하지 못한 참격의 타격 이펙트
        [SerializeField] private ParticleSystem[] _slashHitEffects;
        // 참격을 패링했을 때 참격이 깨지는 이펙트
        [SerializeField] private ParticleSystem[] _slashShatterEffects;
        // 전환을 시작한 자리에 두고 보스를 따라가지 않는 이펙트(전기 구름 등)
        [SerializeField] private Transform[] _groundAnchored;

        [Header("Screen Slash")]
        // 참격의 화면 쪽 이펙트(타격·깨짐)를 담는 곳. 휘두르기 순간 카메라 앞에 기울여 놓는다.
        // 화면을 가르는 참격 자체는 화면 갈라짐 셰이더의 빛줄기로 그린다
        [SerializeField] private Transform _screenSlash;
        [SerializeField, Min(0.1f)] private float _screenSlashDistance = 6f;
        // 수직에서 시계 방향으로 기운 각도(도). 화면 갈라짐과 같은 기울기를 쓴다
        [SerializeField] private float _slashAngle = 14f;

        [Header("Slash Wave")]
        // 날아가는 거대한 참격. 진행 방향이 z축이고, 진행 축을 기준으로 세우고 기울여 다가오는 쪽에서 '/'로 보이게 놓는다
        [SerializeField] private Transform _slashWave;
        [SerializeField] private ParticleSystem[] _slashWaveEffects;
        // 날아가기 시작하는 곳(보스 기준 로컬 위치)과 닿는 곳(대상 발밑에서의 높이)
        [SerializeField] private Vector3 _waveStartOffset = new Vector3(0f, 0.6f, 0.6f);
        [SerializeField, Min(0f)] private float _waveTargetHeight = 1.2f;
        // 월드 크기. 다가오면서 시작 크기에서 끝 크기로 커진다
        [SerializeField, Min(0.01f)] private float _waveStartScale = 3f;
        [SerializeField, Min(0.01f)] private float _waveEndScale = 6f;
        // 진행 축을 기준으로 세우는 각도(원본은 바닥에 누운 초승달)와, 초승달 면이 조금 보이도록 돌리는 각도
        [SerializeField] private float _waveStandAngle = 90f;
        [SerializeField] private float _waveYaw = 15f;

        [Header("Parry Signal")]
        // 참격 패링 신호. 날아오는 참격을 따라다니며, 월드 크기를 일정하게 유지한다
        [SerializeField] private Transform _slashParrySignalRoot;
        [SerializeField] private ParticleSystem[] _slashParrySignal;
        [SerializeField, Min(0.01f)] private float _slashParrySignalScale = 1.5f;

        [Header("Screen Split")]
        // 진행도 1일 때 각 쪽이 밀리는 거리(화면 높이 비율)
        [SerializeField, Min(0f)] private float _splitOffset = 0.05f;
        [SerializeField, ColorUsage(true, true)] private Color _splitColor = new Color(2.2f, 1.2f, 3f, 1f);
        [SerializeField, Min(0f)] private float _splitGlow = 0.03f;
        [SerializeField, Min(0.01f)] private float _splitOpenDuration = 0.1f;
        [SerializeField, Min(0f)] private float _splitHoldDuration = 0.35f;
        [SerializeField, Min(0.01f)] private float _splitCloseDuration = 0.5f;
        // 참격 순간 선을 따라 번쩍이는 빛줄기가 가늘어지며 사라지는 시간
        [SerializeField, Min(0.01f)] private float _flashDuration = 0.35f;

        [Header("Impact Burst")]
        // 참격을 날리는 순간의 화면 전체 임팩트와 폭발에 버티는 카메라 (보라색, 깜빡이는 빗살만 재생)
        [SerializeField]
        private ImpactBurstSequence _releaseBurst = new ImpactBurstSequence(new Color(0.55f, 0.08f, 1f), new Color(0.95f, 0.45f, 1f), false, false, false);

        [Header("Game Feel")]
        [SerializeField] private GameFeelProfile _appearFeel;
        [SerializeField] private GameFeelProfile _slashFeel;

        private readonly List<(Transform target, Transform parent, Vector3 position, Quaternion rotation)> _anchorHomes =
            new List<(Transform, Transform, Vector3, Quaternion)>();
        private bool _splitting;
        private float _splitStart;
        private bool _waveFlying;
        private float _waveStart;
        private float _waveDuration;
        private Vector3 _waveFrom;
        private Transform _waveTarget;
        private Vector3 _waveLastTarget;
        // 전환을 시작할 때의 바닥 높이. 공중에 떠 있는 동안에도 빛을 가리는 물체를 바닥 기준으로 고른다
        private float _groundHeight;

        private void Awake()
        {
            if (_transition == null)
                _transition = GetComponentInParent<LusifFinalTransition>();

            // 떼어 낼 이펙트는 보스 기준 원래 자리를 기억해 두고, 전환을 시작할 때마다 그 자리(보스 위치)로 옮겨 놓는다
            foreach (Transform anchored in _groundAnchored)
            {
                if (anchored != null)
                    _anchorHomes.Add((anchored, anchored.parent, anchored.localPosition, anchored.localRotation));
            }
        }

        private void OnEnable()
        {
            _transition.OnStep += OnStep;
            _transition.OnParrySignalSent += OnParrySignalSent;
            StopAll();
        }

        private void OnDisable()
        {
            _transition.OnStep -= OnStep;
            _transition.OnParrySignalSent -= OnParrySignalSent;
            StopAll();
        }

        private void OnDestroy()
        {
            _releaseBurst.Dispose();

            // 떼어 낸 이펙트는 보스와 함께 치운다
            foreach (var home in _anchorHomes)
            {
                if (home.target != null && home.target.parent != home.parent)
                    Destroy(home.target.gameObject);
            }
        }

        private void Update()
        {
            UpdateWave();

            if (_releaseBurst.IsPlaying)
                _releaseBurst.Tick(null, 0);

            if (!_splitting)
                return;

            // 화면 효과는 참격의 히트스톱(시간 배속 낮춤) 동안에도 멈추지 않도록 실제 시간으로 센다
            float elapsed = Time.unscaledTime - _splitStart;
            float progress;

            if (elapsed < _splitOpenDuration)
                progress = EnemyEasing.OutExpo(elapsed / _splitOpenDuration);
            else if (elapsed < _splitOpenDuration + _splitHoldDuration)
                progress = 1f;
            else
                progress = 1f - EnemyEasing.InOutCubic((elapsed - _splitOpenDuration - _splitHoldDuration) / _splitCloseDuration);

            ScreenSplitEffect.SetProgress(progress);
            ScreenSplitEffect.SetFlash(elapsed < _flashDuration ? 1f - EnemyEasing.OutCubic(elapsed / _flashDuration) : 0f);

            if (elapsed >= _splitOpenDuration + _splitHoldDuration + _splitCloseDuration)
            {
                _splitting = false;
                ScreenSplitEffect.SetProgress(0f);
                ScreenSplitEffect.SetFlash(0f);
            }
        }

        private void OnStep(LusifFinalStep step, int index, float duration)
        {
            switch (step)
            {
                case LusifFinalStep.Begin:
                    PlaceGroundAnchored();
                    _groundHeight = _transition.transform.position.y;
                    break;
                case LusifFinalStep.AerialAppear:
                    PlayFeel(_appearFeel);
                    break;
                case LusifFinalStep.Release:
                    LaunchWave(duration);
                    _releaseBurst.Play(_transition.transform.position, _groundHeight);
                    break;
                case LusifFinalStep.Slash:
                    Stop(_slashParrySignal, true);
                    StopWave(true);
                    PlaceScreenSlash();
                    StartSplit();
                    PlayFeel(_slashFeel);

                    if (index == 1)
                    {
                        Play(_clashEffects);
                        Play(_slashShatterEffects);
                    }
                    else
                    {
                        Play(_slashHitEffects);
                    }
                    break;
                case LusifFinalStep.Cancel:
                    StopAll();
                    return;
            }

            if (_steps == null)
                return;

            foreach (StepEffects entry in _steps)
            {
                if (entry.StopOnStep && entry.StopStep == step)
                    Stop(entry.Effects, false);

                if (entry.Step == step && (entry.Index < 0 || entry.Index == index))
                    Play(entry.Effects);
            }
        }

        // 바닥에 머무는 이펙트를 지금 보스 자리(원래 상대 위치)에 놓고 보스에게서 떼어 낸다
        private void PlaceGroundAnchored()
        {
            foreach (var home in _anchorHomes)
            {
                if (home.target == null)
                    continue;

                home.target.SetParent(home.parent, false);
                home.target.SetLocalPositionAndRotation(home.position, home.rotation);
                home.target.SetParent(null, true);
            }
        }

        // 구간 길이만큼 살도록 수명을 맞춰 다시 재생한다 (신호 이펙트는 수명 동안 고리가 닫혀 맞는 순간을 알린다)
        private void OnParrySignalSent(int window, float duration)
        {
            if (_slashParrySignal == null)
                return;

            foreach (ParticleSystem system in _slashParrySignal)
            {
                if (system == null)
                    continue;

                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = system.main;
                main.startLifetime = duration;
                system.Play(false);
            }
        }

        // 보스 앞에서 날아가기 시작한다. 대상은 참격을 날린 순간의 조작 중인 캐릭터다
        private void LaunchWave(float duration)
        {
            if (_slashWave == null)
                return;

            _waveFrom = _transition.transform.TransformPoint(_waveStartOffset);
            _waveTarget = _transition.SlashTarget;
            _waveLastTarget = _waveTarget != null ? _waveTarget.position : _waveFrom + _transition.transform.forward * 10f;
            _waveStart = Time.time;
            _waveDuration = Mathf.Max(0.01f, duration);
            _waveFlying = true;
            _slashWave.gameObject.SetActive(true);
            UpdateWave();
            Play(_slashWaveEffects);
        }

        // 대상이 움직여도 따라가 정확히 닿는다. 처음엔 천천히, 닿을수록 빨라지며 커진다
        private void UpdateWave()
        {
            if (!_waveFlying)
                return;

            if (_waveTarget != null)
                _waveLastTarget = _waveTarget.position;

            Vector3 to = _waveLastTarget + Vector3.up * _waveTargetHeight;
            float progress = Mathf.Clamp01((Time.time - _waveStart) / _waveDuration);
            float eased = EnemyEasing.InQuad(progress);
            Vector3 position = Vector3.LerpUnclamped(_waveFrom, to, eased);
            Vector3 direction = to - _waveFrom;

            if (direction.sqrMagnitude < 0.0001f)
                direction = _transition.transform.forward;

            // 진행 방향을 z축으로 두고, 진행 축을 기준으로 세운 뒤 '/'로 기울인다 (다가오는 쪽에서 보면 시계 방향으로 기운 세로 칼날)
            Quaternion rotation = Quaternion.LookRotation(direction.normalized, Vector3.up) * Quaternion.Euler(0f, _waveYaw, _waveStandAngle + _slashAngle);
            _slashWave.SetPositionAndRotation(position, rotation);

            float scale = Mathf.Lerp(_waveStartScale, _waveEndScale, eased);
            Vector3 parentScale = _slashWave.parent != null ? _slashWave.parent.lossyScale : Vector3.one;
            _slashWave.localScale = new Vector3(scale / parentScale.x, scale / parentScale.y, scale / parentScale.z);

            if (_slashParrySignalRoot != null)
            {
                Vector3 signalParent = _slashParrySignalRoot.parent != null ? _slashParrySignalRoot.parent.lossyScale : Vector3.one;
                _slashParrySignalRoot.position = position;
                _slashParrySignalRoot.localScale = new Vector3(_slashParrySignalScale / signalParent.x, _slashParrySignalScale / signalParent.y, _slashParrySignalScale / signalParent.z);
            }
        }

        private void StopWave(bool clear)
        {
            _waveFlying = false;
            Stop(_slashWaveEffects, clear);

            if (_slashWave != null && clear)
                _slashWave.gameObject.SetActive(false);
        }

        // 카메라 앞에 '/' 모양으로 기울여 놓아 화면 전체를 가르게 한다
        private void PlaceScreenSlash()
        {
            Camera camera = Camera.main;

            if (_screenSlash == null || camera == null)
                return;

            Transform cameraTransform = camera.transform;
            _screenSlash.SetPositionAndRotation(
                cameraTransform.position + cameraTransform.forward * _screenSlashDistance,
                cameraTransform.rotation * Quaternion.AngleAxis(-_slashAngle, Vector3.forward));
        }

        private void StartSplit()
        {
            ScreenSplitEffect.Configure(_slashAngle, _splitOffset, _splitColor, _splitGlow);
            _splitStart = Time.unscaledTime;
            _splitting = true;
        }

        private void StopAll()
        {
            _releaseBurst.Stop();
            StopWave(true);
            _splitting = false;
            ScreenSplitEffect.SetProgress(0f);
            ScreenSplitEffect.SetFlash(0f);

            Stop(_slashParrySignal, true);
            Stop(_clashEffects, true);
            Stop(_slashHitEffects, true);
            Stop(_slashShatterEffects, true);

            if (_steps == null)
                return;

            foreach (StepEffects entry in _steps)
                Stop(entry.Effects, true);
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
