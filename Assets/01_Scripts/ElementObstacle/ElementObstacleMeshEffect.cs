using System.Collections.Generic;
using Enemy;
using UnityEngine;

namespace ElementObstacle
{
    // 속성 공격으로 충전되는 동안 기믹을 적 속성 충전 모습(ElementChargeLookData)으로 감싼다.
    // 충전 전에는 아무것도 씌우지 않아 원래 모습이 보이고, 맞을 때마다 충전량에 맞춰 표면 밝기와 입자 밀도가 올라간다.
    // 충전이 끝나면 잠시 유지한 뒤 서서히 끈다. 충전이 0으로 돌아가면(ResetCharge) 다시 처음부터 시작한다
    public class ElementObstacleMeshEffect : MonoBehaviour
    {
        [SerializeField] private ElementChargeSource _source;
        [SerializeField] private Renderer[] _targets;
        [Tooltip("적 속성 충전 모습. 적과 같은 에셋을 쓴다")]
        [SerializeField] private ElementChargeLookData _look;
        [SerializeField] private DamageElement _element = DamageElement.Lightning;

        [Header("Density")]
        [Tooltip("첫 타격 때의 밀도(0~1). 충전량이 오를수록 최대 밀도까지 올라간다")]
        [SerializeField, Range(0f, 1f)] private float _minDensity = 0.1f;
        [Tooltip("충전이 다 찼을 때의 밀도(0~1)")]
        [SerializeField, Range(0f, 1f)] private float _maxDensity = 0.6f;
        [Tooltip("타격으로 오른 밀도를 따라가는 속도 (초당)")]
        [SerializeField, Min(0.01f)] private float _riseSpeed = 2f;
        [Tooltip("입자 방출량 배율. 적 몸보다 넓은 기믹 표면을 채우도록 늘린다")]
        [SerializeField, Min(0f)] private float _rateScale = 1f;
        [Tooltip("입자 크기 배율. 기믹 크기에 맞춘 보정 위에 곱한다")]
        [SerializeField, Min(0f)] private float _sizeScale = 1f;
        [Tooltip("이펙트 색 RGB에 적 설정(ColorScale) 위로 한 번 더 곱할 값. 배경에 묻히는 기믹만 밝힌다")]
        [SerializeField, ColorUsage(false, true)] private Color _colorScale = Color.white;
        [Tooltip("표면을 덮는 이펙트를 그린다. 잎 카드처럼 텍스처 알파로 모양을 잘라 내는 메시는 카드 사각형이 그대로 드러나므로 끄고 입자·조명만 쓴다")]
        [SerializeField] private bool _showSurface = true;

        [Header("Charged")]
        [Tooltip("충전이 끝난 뒤 최대 밀도를 유지하는 시간 (초)")]
        [SerializeField, Min(0f)] private float _holdAfterCharged = 1f;
        [SerializeField, Min(0.01f)] private float _fadeOut = 0.6f;

        private readonly List<(ParticleSystem Particles, float Rate)> _emitters = new();
        private ElementMeshEffect _effect;
        private float _density;
        private float _chargedTime = -1f;
        private bool _finished;

        private void LateUpdate()
        {
            if (!_source || !_look)
                return;

            float ratio = _source.ChargeRatio;

            if (ratio <= 0f)
            {
                // 아직 안 맞았거나 ResetCharge로 돌아왔다
                Clear();
                _density = 0f;
                _chargedTime = -1f;
                _finished = false;
                return;
            }

            if (_finished)
                return;

            float fade = 1f;

            if (_source.IsCharged)
            {
                if (_chargedTime < 0f)
                    _chargedTime = Time.time;

                float fadeTime = Time.time - _chargedTime - _holdAfterCharged;
                fade = 1f - Mathf.Clamp01(fadeTime / _fadeOut);

                if (fade <= 0f)
                {
                    Clear();
                    _finished = true;
                    return;
                }
            }

            if (_effect == null && !Create())
                return;

            float target = Mathf.Lerp(_minDensity, _maxDensity, ratio);
            _density = Mathf.MoveTowards(_density, target, _riseSpeed * Time.deltaTime);
            Apply(_density, fade);
        }

        private void OnDisable() => Clear();

        private bool Create()
        {
            ElementChargeLookData.Look look = _look.Get(_element);

            if (look == null || look.Prefab == null)
                return false;

            _emitters.Clear();
            _effect = new ElementMeshEffect(_targets, look.Prefab, vfx => Configure(vfx, look));
            _effect.ScaleColors(look.ColorScale * _colorScale);
            _effect.SetSurfaceVisible(_showSurface);
            return true;
        }

        // 적과 같은 설정을 한 뒤 기믹 크기에 맞춰 입자를 늘리고, 밀도 조절용으로 방출량 기준값을 모은다
        private void Configure(GameObject vfx, ElementChargeLookData.Look look)
        {
            look.Configure(vfx);

            foreach (ParticleSystem particles in vfx.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.startSizeMultiplier *= _sizeScale;

                ParticleSystem.EmissionModule emission = particles.emission;
                float rate = emission.rateOverTimeMultiplier * _rateScale;
                emission.rateOverTimeMultiplier = 0f;
                _emitters.Add((particles, rate));
            }
        }

        // density: 충전량에 따른 밀도, fade: 충전 뒤 꺼지는 정도 (1 = 다 켜짐)
        private void Apply(float density, float fade)
        {
            ElementChargeLookData.Look look = _look.Get(_element);
            _effect.SetOpacity(look.Opacity * density * fade);

            foreach ((ParticleSystem particles, float rate) in _emitters)
            {
                if (!particles)
                    continue;

                ParticleSystem.EmissionModule emission = particles.emission;
                emission.rateOverTimeMultiplier = rate * density * fade;
            }
        }

        private void Clear()
        {
            _effect?.Dispose();
            _effect = null;
            _emitters.Clear();
        }
    }
}
