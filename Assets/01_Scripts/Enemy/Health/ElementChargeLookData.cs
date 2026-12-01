using System;
using UnityEngine;

namespace Enemy
{
    // 적 속성 충전(게이지 100, 준비 상태) 모습. 모든 적이 같은 에셋 하나를 참조한다.
    // 속성마다 몸 메시를 감싸는 Mesh Effect 프리팹(ThirdParty 원본은 실행 중 복사본만 쓴다)과, 몸이 가려지지 않게 덜어낼 입자 설정을 둔다
    [CreateAssetMenu(fileName = "ElementChargeLookData", menuName = "Enemy/Element Charge Look Data")]
    public class ElementChargeLookData : ScriptableObject
    {
        [Serializable]
        public struct LayerRate
        {
            [Tooltip("입자 레이어 이름")]
            public string Name;
            [Tooltip("이 레이어만 따로 쓸 방출량 배율 (ParticleRate 대신)")]
            [Range(0f, 5f)] public float Rate;
        }

        [Serializable]
        public class Look
        {
            [Tooltip("몸 메시를 감쌀 Mesh Effect 프리팹 (ME_MeshMaterialEffect가 있는 것)")]
            public GameObject Prefab;
            [Tooltip("끌 입자 레이어 이름. 몸을 덮는 큰 불길·연기처럼 형태를 가리는 것을 뺀다")]
            public string[] HiddenParticles = Array.Empty<string>();
            [Tooltip("남는 입자의 방출량 배율")]
            [Range(0f, 3f)] public float ParticleRate = 1f;
            [Tooltip("레이어별로 방출량 배율을 따로 정한다. 여기 없는 레이어는 ParticleRate를 쓴다")]
            public LayerRate[] LayerRates = Array.Empty<LayerRate>();
            [Tooltip("이펙트 색(표면·입자 머티리얼)의 RGB에 곱할 값. 원본 HDR 색이 너무 밝아 노랗게 날아갈 때 채널별로 낮춰 색을 잡는다")]
            [ColorUsage(false, true)] public Color ColorScale = Color.white;
            [Tooltip("남는 입자의 크기 배율. 몸 크기에 맞춘 보정 위에 곱한다")]
            [Min(0f)] public float ParticleSize = 1f;
            [Tooltip("켜져 있는 동안의 밝기(0~1). 켜지는 순간에는 1까지 번쩍였다가 이 값으로 내려온다")]
            [Range(0f, 1f)] public float Opacity = 1f;
            [Tooltip("이펙트 조명이 닿는 거리(m). 0이면 조명을 끈다")]
            [Min(0f)] public float LightRange = 4f;

            // 몸 형태가 보이도록 큰 입자 레이어를 끄고, 남는 입자를 줄이고, 조명 범위를 좁힌다 (복사본에만 적용).
            // 이펙트는 몸 렌더러 아래에 붙어 그 스케일을 물려받으므로, 원본 팩(PSMeshRendererUpdater)처럼 입자 크기·속도를 몸 크기 ÷ 스케일로 맞춘다
            // ElementMeshEffect의 configure 콜백으로 넘긴다 (적 몸과 속성 기믹이 같이 쓴다)
            public void Configure(GameObject vfx)
            {
                // ElementMeshEffect가 효과를 몸 렌더러 → 보관 오브젝트 → 효과 순으로 붙인다
                Transform holder = vfx.transform.parent;
                Renderer body = holder != null && holder.parent != null ? holder.parent.GetComponent<Renderer>() : null;
                float scale = 1f;

                if (body != null)
                {
                    float lossy = body.transform.lossyScale.magnitude;
                    scale = lossy > 0.0001f ? body.bounds.size.magnitude / lossy : 1f;
                }

                foreach (ParticleSystem particles in vfx.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (Array.IndexOf(HiddenParticles, particles.name) >= 0)
                    {
                        particles.gameObject.SetActive(false);
                        continue;
                    }

                    ParticleSystem.EmissionModule emission = particles.emission;
                    emission.rateOverTimeMultiplier *= RateOf(particles.name);

                    ParticleSystem.MainModule main = particles.main;
                    main.startSizeMultiplier *= scale * ParticleSize;
                    main.startSpeedMultiplier *= scale;
                }

                foreach (Light light in vfx.GetComponentsInChildren<Light>(true))
                {
                    light.enabled = LightRange > 0f;
                    light.range = LightRange;

                    if (body != null)
                        light.transform.position = body.bounds.center;
                }
            }

            private float RateOf(string layer)
            {
                foreach (LayerRate entry in LayerRates)
                {
                    if (entry.Name == layer)
                        return entry.Rate;
                }

                return ParticleRate;
            }
        }

        [SerializeField] private Look _lightning = new();
        [SerializeField] private Look _fire = new();

        [Header("Timing (초)")]
        // 켜질 때 0에서 1까지 번쩍이는 시간, 1에서 유지 밝기로 내려오는 시간, 풀릴 때 꺼지는 시간
        [SerializeField, Min(0f)] private float _flashIn = 0.06f;
        [SerializeField, Min(0f)] private float _settle = 0.3f;
        [SerializeField, Min(0f)] private float _fadeOut = 0.35f;

        public float FlashIn => _flashIn;
        public float Settle => _settle;
        public float FadeOut => _fadeOut;

        public Look Get(DamageElement element)
        {
            return element switch
            {
                DamageElement.Lightning => _lightning,
                DamageElement.Fire => _fire,
                _ => null,
            };
        }
    }
}
