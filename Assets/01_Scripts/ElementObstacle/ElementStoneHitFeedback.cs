using UnityEngine;

namespace ElementObstacle
{
    // 마력석을 때릴 때마다 타격음·불꽃·섬광을, 다 차서 깨질 때 깨지는 소리를 낸다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ElementStone))]
    public class ElementStoneHitFeedback : MonoBehaviour
    {
        [Tooltip("불꽃 입자 재질 (가산 혼합 파티클). 비우면 불꽃 없이 소리와 섬광만 낸다.")]
        [SerializeField] private Material _sparkMaterial;
        [SerializeField, ColorUsage(false, true)] private Color _fireColor = new Color(1f, 0.56f, 0.37f) * 2f;
        [SerializeField, ColorUsage(false, true)] private Color _lightningColor = new Color(0.45f, 0.5f, 1f) * 2f;
        [Tooltip("속성이 맞아 충전되는 타격의 불꽃 수. 속성이 다르면 절반만 튄다.")]
        [SerializeField, Min(0)] private int _sparkCount = 22;
        [SerializeField, Min(0f)] private float _flashIntensity = 14f;
        [SerializeField, Min(0.01f)] private float _flashDuration = 0.22f;
        [SerializeField, Min(0f)] private float _flashRange = 6f;

        private ElementStone _stone;
        private ParticleSystem _sparks;
        private Light _flash;
        private float _flashStart = -1f;
        private float _flashPeak;

        private void Awake()
        {
            _stone = GetComponent<ElementStone>();
            Color color = Tint;
            // 정점 색은 1을 넘으면 하얗게 날아가므로 색조만 남긴다
            if (_sparkMaterial != null) _sparks = CreateSparks(color.maxColorComponent > 1f ? color / color.maxColorComponent : color);
            var lightObject = new GameObject("HitFlash");
            lightObject.transform.SetParent(transform, false);
            _flash = lightObject.AddComponent<Light>();
            _flash.type = LightType.Point;
            _flash.color = color.maxColorComponent > 1f ? color / color.maxColorComponent : color;
            _flash.range = _flashRange;
            _flash.intensity = 0f;
            _flash.shadows = LightShadows.None;
            _flash.enabled = false;
        }

        private void OnEnable()
        {
            _stone.Hit += OnHit;
            _stone.Collected += OnCollected;
        }

        private void OnDisable()
        {
            _stone.Hit -= OnHit;
            _stone.Collected -= OnCollected;
            if (_flash != null) _flash.enabled = false;
            _flashStart = -1f;
        }

        private Color Tint => _stone.Element == DamageElement.Fire ? _fireColor : _lightningColor;

        private void OnHit(ElementStone stone, DamageInfo info, bool charged)
        {
            Vector3 point = info.Point != Vector3.zero ? info.Point : transform.position + Vector3.up;
            AudioManager.Play(SoundKey.ElementStoneHit, point);
            if (_sparks != null)
            {
                _sparks.transform.position = point;
                // 공격이 날아온 방향의 반대쪽(때린 사람 쪽)으로 튀게 한다
                if (info.Direction.sqrMagnitude > 0.001f) _sparks.transform.rotation = Quaternion.LookRotation(-info.Direction);
                _sparks.Emit(charged ? _sparkCount : Mathf.Max(1, _sparkCount / 2));
            }
            // 충전될수록 섬광이 세진다
            Flash(charged ? Mathf.Lerp(0.6f, 1.3f, stone.ChargeRatio) : 0.35f, point);
        }

        private void OnCollected(ElementStone stone)
        {
            AudioManager.Play(SoundKey.ElementStoneShatter, transform.position + Vector3.up);
            if (_sparks != null)
            {
                // 깨질 때는 사방으로 크게 튄다
                _sparks.transform.SetPositionAndRotation(transform.position + Vector3.up, Quaternion.LookRotation(Vector3.up));
                var shape = _sparks.shape;
                float angle = shape.angle;
                shape.angle = 80f;
                _sparks.Emit(_sparkCount * 3);
                shape.angle = angle;
            }
            Flash(1.6f, transform.position + Vector3.up);
        }

        private void Flash(float strength, Vector3 point)
        {
            if (_flash == null || _flashIntensity <= 0f) return;
            _flash.transform.position = point;
            _flashPeak = _flashIntensity * strength;
            _flashStart = Time.time;
            _flash.enabled = true;
        }

        private void Update()
        {
            if (_flashStart < 0f) return;
            float t = (Time.time - _flashStart) / _flashDuration;
            if (t >= 1f)
            {
                _flash.intensity = 0f;
                _flash.enabled = false;
                _flashStart = -1f;
                return;
            }
            // 빠르게 켜지고 천천히 꺼진다
            _flash.intensity = _flashPeak * (t < 0.15f ? t / 0.15f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.15f) / 0.85f));
        }

        private ParticleSystem CreateSparks(Color color)
        {
            var go = new GameObject("HitSparks");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.5f));
            main.gravityModifier = 1.6f;
            main.maxParticles = 128;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.05f;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = fade;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 1.5f;
            renderer.sharedMaterial = _sparkMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }
    }
}
