using System;
using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 보스 Lusif 2페이즈 공격의 보스 쪽 연출. LusifPhase2Patterns의 단계 알림만 읽어 재생하며 판정 코드는 건드리지 않는다.
    /// 단계(와 근거리 1의 타격 순서)마다 이펙트를 재생하고, 레이저가 켜져 있는 동안 빔과 끝점 이펙트를 레이저 길이에 맞춘다.
    /// 끊기면 재생 중인 연출을 멈춘다. 근거리 2(사라졌다 찌르기)의 연출과 몸 페이드는 LusifStabVfx가 맡는다.
    /// 번개 낙하 지점의 장판·낙뢰 연출은 그 프리팹이 스스로 재생한다.
    /// </summary>
    public class LusifPhase2Vfx : MonoBehaviour
    {
        [Serializable]
        private class StepEffects
        {
            public LusifPhase2Step Step;
            // 근거리 1의 타격 순서(0, 1, 2). -1이면 순서와 관계없이 재생한다
            public int Index = -1;
            public ParticleSystem[] Effects;
            // 반복 재생하는 이펙트(전기 모으기 등)를 이 단계에서 멈춘다
            public bool StopOnStep;
            public LusifPhase2Step StopStep;
        }

        [Header("References")]
        [SerializeField] private LusifPhase2Patterns _patterns;
        [SerializeField] private LusifEyeLaser _laser;

        [Header("Effects")]
        [SerializeField] private StepEffects[] _steps;

        [Header("Laser")]
        // 빔. 레이저가 켜진 동안만 활성화하고 눈 위치·레이저 방향(z축)에 맞춘다
        [SerializeField] private Transform _laserBeam;
        // 켜면 길이 1 기준 빔의 z 크기를 레이저 길이로 늘린다. 빔이 스스로 길이를 맞추면 끈다
        [SerializeField] private bool _scaleBeamByLength;
        // 눈에서 레이저 끝점까지 잇는 선. 길이에 맞춰 텍스처 반복 횟수를 바꾼다
        [SerializeField] private LineRenderer _laserLine;
        [SerializeField, Min(0.01f)] private float _laserLineTileLength = 1f;
        // 선 안쪽의 단색 심. 텍스처를 늘려 한 번만 그린다
        [SerializeField] private LineRenderer _laserCore;
        [SerializeField] private ParticleSystem[] _laserBeamEffects;
        // 레이저 끝점(바닥에 닿는 곳)에 붙어 다니는 이펙트
        [SerializeField] private Transform _laserImpact;

        private static readonly int s_mainTexStId = Shader.PropertyToID("_MainTex_ST");

        private Vector3 _beamBaseScale = Vector3.one;
        private MaterialPropertyBlock _lineProperties;

        private void Awake()
        {
            if (_patterns == null)
                _patterns = GetComponentInParent<LusifPhase2Patterns>();

            if (_laserBeam != null)
                _beamBaseScale = _laserBeam.localScale;
        }

        private void OnEnable()
        {
            _patterns.OnStep += OnStep;
            StopAll();
        }

        private void OnDisable()
        {
            _patterns.OnStep -= OnStep;
            StopAll();
        }

        private void LateUpdate()
        {
            if (_laser == null || !_laser.IsFiring)
                return;

            if (_laserBeam != null)
            {
                _laserBeam.SetPositionAndRotation(_laser.Origin, Quaternion.LookRotation(_laser.Direction, Vector3.up));

                if (_scaleBeamByLength)
                    _laserBeam.localScale = new Vector3(_beamBaseScale.x, _beamBaseScale.y, _beamBaseScale.z * _laser.Length);
            }

            if (_laserImpact != null)
                _laserImpact.position = _laser.EndPoint;

            UpdateLaserLine();
        }

        private void UpdateLaserLine()
        {
            if (_laserCore != null)
            {
                _laserCore.SetPosition(0, _laser.Origin);
                _laserCore.SetPosition(1, _laser.EndPoint);
            }

            if (_laserLine == null)
                return;

            _laserLine.SetPosition(0, _laser.Origin);
            _laserLine.SetPosition(1, _laser.EndPoint);

            _lineProperties ??= new MaterialPropertyBlock();
            _laserLine.GetPropertyBlock(_lineProperties);
            float tiles = Vector3.Distance(_laser.Origin, _laser.EndPoint) / _laserLineTileLength;
            _lineProperties.SetVector(s_mainTexStId, new Vector4(tiles, 1f, 0f, 0f));
            _laserLine.SetPropertyBlock(_lineProperties);
        }

        private void OnStep(LusifPhase2Step step, int index)
        {
            switch (step)
            {
                case LusifPhase2Step.LaserStart:
                    SetBeamActive(true);
                    Play(_laserBeamEffects);
                    break;
                case LusifPhase2Step.LaserEnd:
                    SetBeamActive(false);
                    Stop(_laserBeamEffects, false);
                    break;
                case LusifPhase2Step.Cancel:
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

        private void SetBeamActive(bool active)
        {
            if (_laserBeam == null)
                return;

            if (active && _laser != null)
                _laserBeam.SetPositionAndRotation(_laser.Origin, Quaternion.LookRotation(_laser.Direction, Vector3.up));

            _laserBeam.gameObject.SetActive(active);

            if (active && _laser != null)
                UpdateLaserLine();
        }

        private void StopAll()
        {
            SetBeamActive(false);
            Stop(_laserBeamEffects, true);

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
