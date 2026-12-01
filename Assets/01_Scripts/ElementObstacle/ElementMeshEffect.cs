using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementObstacle
{
    // One application owns its material instances; disposing it never edits the source prefab/materials.
    public sealed class ElementMeshEffect : IDisposable
    {
        private static readonly string[] s_colorProperties = { "_TintColor", "_Color", "_EmissionColor", "_BorderColor", "_MainColor", "_CoreColor", "_FresnelColor" };
        private readonly List<GameObject> _objects = new();
        private readonly List<Material> _materials = new();
        private readonly List<(Material Material, string Property, Color Color)> _colors = new();
        private readonly List<(Renderer Renderer, Material[] Original, Material Effect)> _replaced = new();
        private readonly List<(Light Light, float Intensity)> _lights = new();
        private readonly List<Renderer> _overlays = new();
        private bool _disposed;

        // configure: called on each spawned effect copy before it plays (e.g. to hide or thin out particle layers). Optional.
        public ElementMeshEffect(Renderer[] targets, GameObject prefab, Action<GameObject> configure = null)
        {
            if (!prefab) throw new ArgumentNullException(nameof(prefab));
            ME_MeshMaterialEffect template = prefab.GetComponentInChildren<ME_MeshMaterialEffect>(true);
            if (!template || !template.Material) throw new ArgumentException("Mesh effect material is missing.", nameof(prefab));

            foreach (Renderer target in targets)
            {
                if (!target || !target.enabled || !target.gameObject.activeInHierarchy) continue;
                if (!(target is MeshRenderer || target is SkinnedMeshRenderer)) continue; // 파티클·트레일 등 메쉬 없는 렌더러는 건너뜀
                Mesh mesh = target is SkinnedMeshRenderer skin ? skin.sharedMesh : target.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
                if (!mesh) continue;

                var holder = new GameObject("Element Mesh Effect");
                holder.SetActive(false);
                holder.transform.SetParent(target.transform, false);
                holder.layer = target.gameObject.layer;
                _objects.Add(holder);
                GameObject vfx = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
                foreach (PSMeshRendererUpdater updater in vfx.GetComponentsInChildren<PSMeshRendererUpdater>(true))
                {
                    updater.enabled = false;
                    updater.MeshObject = null;
                }
                configure?.Invoke(vfx);

                Material effect = CopyMaterial(template.Material);
                Material[] originals = target.sharedMaterials;
                int count = Mathf.Max(mesh.subMeshCount, originals.Length);
                var effectSlots = new Material[count];
                Array.Fill(effectSlots, effect);
                if (template.IsFirstMaterial)
                {
                    _replaced.Add((target, originals, effect));
                    target.sharedMaterials = effectSlots;
                }
                else
                {
                    var overlay = new GameObject("Mesh Overlay");
                    overlay.layer = target.gameObject.layer;
                    overlay.transform.SetParent(holder.transform, false);
                    Renderer overlayRenderer;
                    if (target is SkinnedMeshRenderer skinned)
                    {
                        var copy = overlay.AddComponent<SkinnedMeshRenderer>();
                        copy.sharedMesh = mesh;
                        copy.bones = skinned.bones;
                        copy.rootBone = skinned.rootBone;
                        copy.localBounds = skinned.localBounds;
                        copy.updateWhenOffscreen = skinned.updateWhenOffscreen;
                        overlayRenderer = copy;
                    }
                    else
                    {
                        overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
                        overlayRenderer = overlay.AddComponent<MeshRenderer>();
                    }
                    overlayRenderer.sharedMaterials = effectSlots;
                    overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    overlayRenderer.receiveShadows = false;
                    _overlays.Add(overlayRenderer);
                }

                foreach (ParticleSystem particles in vfx.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystem.ShapeModule shape = particles.shape;
                    if (shape.enabled)
                    {
                        if (target is SkinnedMeshRenderer skinned)
                        {
                            shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
                            shape.skinnedMeshRenderer = skinned;
                        }
                        else
                        {
                            shape.shapeType = ParticleSystemShapeType.MeshRenderer;
                            shape.meshRenderer = (MeshRenderer)target;
                        }
                    }
                    ParticleSystem.MainModule main = particles.main;
                    main.loop = true;
                    main.stopAction = ParticleSystemStopAction.None;
                }
                foreach (ParticleSystemRenderer renderer in vfx.GetComponentsInChildren<ParticleSystemRenderer>(true))
                {
                    Material[] mats = renderer.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) if (mats[i]) mats[i] = CopyMaterial(mats[i]);
                    renderer.sharedMaterials = mats;
                }
                foreach (Light light in vfx.GetComponentsInChildren<Light>(true))
                {
                    // The owner controls fades instead of the asset's independent intensity animation.
                    if (light.TryGetComponent(out ME_LightCurves curve)) curve.enabled = false;
                    _lights.Add((light, light.intensity));
                }
                holder.SetActive(true);
                foreach (ParticleSystem particles in vfx.GetComponentsInChildren<ParticleSystem>(true)) particles.Play(false);
            }
        }

        private Material CopyMaterial(Material source)
        {
            var copy = new Material(source);
            _materials.Add(copy);
            foreach (string property in s_colorProperties)
                if (copy.HasProperty(property)) _colors.Add((copy, property, copy.GetColor(property)));
            return copy;
        }

        // Multiplies the RGB of every owned material color (alpha untouched). Takes effect on the next SetOpacity call.
        public void ScaleColors(Color scale)
        {
            if (_disposed) return;
            for (int i = 0; i < _colors.Count; i++)
            {
                var entry = _colors[i];
                Color color = entry.Color;
                color.r *= scale.r;
                color.g *= scale.g;
                color.b *= scale.b;
                _colors[i] = (entry.Material, entry.Property, color);
            }
        }

        // Shows or hides the surface overlay copies (particles and lights keep playing). Material-replacing effects are not affected.
        // For cutout meshes (leaf cards) whose overlay would draw the whole card instead of the visible shape.
        public void SetSurfaceVisible(bool visible)
        {
            if (_disposed) return;
            foreach (Renderer overlay in _overlays) if (overlay) overlay.enabled = visible;
        }

        public void SetOpacity(float opacity)
        {
            if (_disposed) return;
            opacity = Mathf.Clamp01(opacity);
            foreach (var entry in _colors)
            {
                Color color = entry.Color;
                color.a *= opacity;
                if (entry.Material) entry.Material.SetColor(entry.Property, color);
            }
            foreach (var entry in _lights) if (entry.Light) entry.Light.intensity = entry.Intensity * opacity;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var entry in _replaced)
            {
                if (!entry.Renderer) continue;
                Material[] current = entry.Renderer.sharedMaterials;
                if (Array.TrueForAll(current, material => material == entry.Effect))
                {
                    entry.Renderer.sharedMaterials = entry.Original;
                    continue;
                }
                // Preserve material changes made by another owner (for example a death effect).
                for (int i = 0; i < current.Length; i++)
                    if (current[i] == entry.Effect) current[i] = i < entry.Original.Length ? entry.Original[i] : null;
                entry.Renderer.sharedMaterials = current;
            }
            foreach (GameObject effect in _objects)
            {
                if (!effect) continue;
                effect.SetActive(false);
                DestroyOwned(effect);
            }
            foreach (Material material in _materials) if (material) DestroyOwned(material);
        }

        private static void DestroyOwned(UnityEngine.Object instance)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
            else UnityEngine.Object.DestroyImmediate(instance);
        }
    }
}
