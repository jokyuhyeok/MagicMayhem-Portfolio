using System.Collections;
using Enemy;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementObstacle
{
    // 마력석의 파티클 외형은 보존하고, 기믹과 같은 속성 메시 효과를 잠깐 겹쳐 재생한다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ElementStone))]
    public class ElementStoneReveal : MonoBehaviour
    {
        [SerializeField] private ElementChargeLookData _look;
        [SerializeField] private BoxCollider _bounds;
        [SerializeField, Min(0.1f)] private float _duration = 1f;
        [SerializeField, Min(0f)] private float _rateScale = 1f;
        [SerializeField, Min(0f)] private float _sizeScale = 1f;
        [SerializeField] private Color _colorScale = Color.white;
        [SerializeField] private bool _showSurface = true;

        private ElementMeshEffect _effect;
        private GameObject _surface;

        private void OnEnable()
        {
            StartCoroutine(Reveal());
        }

        private IEnumerator Reveal()
        {
            // ElementStone.Start의 수집 여부 검사와 HeldBurstParticles.Awake 이후에 생성한다.
            yield return null;
            var stone = GetComponent<ElementStone>();
            var look = _look != null ? _look.Get(stone.RequiredElement) : null;
            if (look == null || look.Prefab == null || _bounds == null) yield break;

            // 원본이 ParticleSystemRenderer이므로 충돌 영역 크기의 임시 메시를 효과 표면으로 쓴다.
            _surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _surface.name = "Stone Reveal Surface";
            var collider = _surface.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            _surface.transform.SetParent(transform, false);
            _surface.transform.localPosition = _bounds.center;
            _surface.transform.localScale = _bounds.size;
            var renderer = _surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = System.Array.Empty<Material>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _effect = new ElementMeshEffect(new Renderer[] { renderer }, look.Prefab, vfx =>
            {
                look.Configure(vfx);
                foreach (var particles in vfx.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = particles.main;
                    main.useUnscaledTime = true;
                    main.startSizeMultiplier *= _sizeScale;
                    var emission = particles.emission;
                    emission.rateOverTimeMultiplier *= _rateScale;
                }
            });
            _effect.ScaleColors(look.ColorScale * _colorScale);
            _effect.SetSurfaceVisible(_showSurface);
            for (float elapsed = 0; elapsed < _duration; elapsed += Time.unscaledDeltaTime)
            {
                float fadeIn = Mathf.Clamp01(elapsed / 0.08f);
                float fadeOut = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_duration * 0.4f, _duration, elapsed));
                _effect.SetOpacity(fadeIn * fadeOut * look.Opacity);
                yield return null;
            }
            Clear();
        }

        private void OnDisable()
        {
            CancelReveal();
        }

        public void CancelReveal()
        {
            StopAllCoroutines();
            Clear();
        }

        private void Clear()
        {
            _effect?.Dispose();
            _effect = null;
            if (_surface != null)
            {
                _surface.SetActive(false);
                Destroy(_surface);
                _surface = null;
            }
        }
    }
}
