using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ElementObstacle
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ElementStone))]
    public class ElementStoneShatter : MonoBehaviour
    {
        [SerializeField] private ParticleSystem _surfaceParticles;
        [SerializeField] private GameObject _fragmentsPrefab;
        [SerializeField] private Material _material;
        [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(0.371f, 0.392f, 1f) * 3f;
        [SerializeField] private bool _fireDissolve;
        [Header("단계별 시간")]
        [SerializeField, Min(0.01f)] private float _crackDuration = 0.75f;
        [SerializeField, Min(0f)] private float _glowDelay = 0.2f;
        [SerializeField, Min(0.01f)] private float _glowDuration = 0.8f;
        [SerializeField, Min(0.01f)] private float _fallDuration = 0.45f;
        [SerializeField, Min(0f)] private float _upperDelay = 0.15f;
        [SerializeField, Min(0.01f)] private float _fadeDuration = 0.5f;
        [Header("착지")]
        [SerializeField] private LayerMask _groundMask = 1;
        [SerializeField, Min(0.1f)] private float _groundDistance = 20f;
        [SerializeField, Min(0f)] private float _spread = 0.25f;

        private sealed class Fragment
        {
            public Transform Transform;
            public Vector3 Start;
            public Quaternion Rotation;
            public Vector3 Scale;
            public Vector3[] Vertices;
            public Vector3 Destination;
            public float Delay;
        }

        private ParticleSystem[] _originalParticles;
        private GameObject _instance;
        private Material _ownedMaterial;
        private Fragment[] _fragments;
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private float _probeTop;
        private bool _playing;
        private readonly List<Mesh> _ownedMeshes = new();

        public Vector3 AbsorptionOrigin { get; private set; }

        private void Awake()
        {
            _originalParticles = GetComponentsInChildren<ParticleSystem>(true);
        }

        public bool Prepare()
        {
            if (!isActiveAndEnabled || _playing || _instance != null || _surfaceParticles == null ||
                _fragmentsPrefab == null || _material == null)
            {
                return false;
            }

            if (!TryGetSurfaceMatrix(out Matrix4x4 surfaceMatrix, out Bounds surfaceBounds))
            {
                return false;
            }
            // 렌더된 파티클의 실제 변환을 사용해 회전·크기·피벗 차이로 균열이 어긋나지 않게 한다.
            _instance = Instantiate(_fragmentsPrefab);
            _instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _instance.transform.localScale = Vector3.one;
            _instance.SetActive(false);
            MeshFilter[] meshes = _instance.GetComponentsInChildren<MeshFilter>(true);
            if (meshes.Length < 10 || meshes.Length > 20)
            {
                Clear();
                return false;
            }

            _ownedMaterial = new Material(_material);
            _ownedMaterial.SetColor("_GlowColor", _glowColor);
            _ownedMaterial.SetFloat("_Fire", _fireDissolve ? 1f : 0f);
            _ownedMaterial.SetFloat("_Opacity", 1f);
            _ownedMaterial.SetFloat("_SurfaceOnly", 1f);
            _ownedMaterial.SetFloat("_ZWrite", 0f);
            _ownedMaterial.renderQueue = 3100;
            _ownedMaterial.SetFloat("_Dissolve", 0f);
            _ownedMaterial.SetFloat("_CrackProgress", 0f);
            _ownedMaterial.SetFloat("_GlowProgress", 0f);
            _fragments = new Fragment[meshes.Length];
            _probeTop = surfaceBounds.max.y + 0.5f;
            AbsorptionOrigin = Vector3.zero;
            for (int i = 0; i < meshes.Length; i++)
            {
                MeshFilter mesh = meshes[i];
                Vector3 center = surfaceMatrix.MultiplyPoint3x4(mesh.transform.localPosition);
                Mesh fitted = Instantiate(mesh.sharedMesh);
                _ownedMeshes.Add(fitted);
                Vector3[] vertices = fitted.vertices;
                var stonePositions = new List<Vector3>();
                fitted.GetUVs(1, stonePositions);
                for (int vertex = 0; vertex < vertices.Length; vertex++)
                {
                    Vector3 world = surfaceMatrix.MultiplyPoint3x4(vertices[vertex] + mesh.transform.localPosition);
                    vertices[vertex] = world - center;
                    Vector3 coordinate = stonePositions[vertex];
                    coordinate.y = Mathf.InverseLerp(surfaceBounds.min.y, surfaceBounds.max.y, world.y);
                    stonePositions[vertex] = coordinate;
                }
                fitted.vertices = vertices;
                fitted.SetUVs(1, stonePositions);
                if (surfaceMatrix.determinant < 0f)
                {
                    int[] indices = fitted.triangles;
                    for (int triangle = 0; triangle < indices.Length; triangle += 3)
                    {
                        (indices[triangle + 1], indices[triangle + 2]) = (indices[triangle + 2], indices[triangle + 1]);
                    }
                    fitted.triangles = indices;
                }
                fitted.RecalculateNormals();
                fitted.RecalculateBounds();
                mesh.sharedMesh = fitted;
                mesh.transform.SetPositionAndRotation(center, Quaternion.identity);
                mesh.GetComponent<MeshRenderer>().sharedMaterial = _ownedMaterial;
                Fragment fragment = new Fragment
                {
                    Transform = mesh.transform,
                    Start = mesh.transform.position,
                    Rotation = mesh.transform.rotation,
                    Scale = mesh.transform.lossyScale,
                    Vertices = new List<Vector3>(new HashSet<Vector3>(mesh.sharedMesh.vertices)).ToArray(),
                    Delay = Mathf.InverseLerp(surfaceBounds.min.y, surfaceBounds.max.y, center.y) * _upperDelay
                };
                Vector3 direction = mesh.transform.position - surfaceBounds.center;
                direction.y = 0f;
                fragment.Destination = fragment.Start + direction.normalized * _spread;
                float height = 0f;
                bool supported = true;
                for (int sample = 0; sample <= 4; sample++)
                {
                    Vector3 position = Vector3.Lerp(fragment.Start, fragment.Destination, sample / 4f);
                    if (!TrySupportHeight(fragment, position, out height) || height > fragment.Start.y + 0.01f)
                    {
                        supported = false;
                        break;
                    }
                }
                if (!supported)
                {
                    Debug.LogWarning("[ElementStone] 파편 착지 바닥을 찾지 못해 기존 소멸 연출을 사용합니다.", this);
                    Clear();
                    return false;
                }
                fragment.Destination.y = height;
                _fragments[i] = fragment;
                AbsorptionOrigin += fragment.Destination;
            }
            AbsorptionOrigin /= _fragments.Length;
            return true;
        }

        public IEnumerator Play()
        {
            if (_instance == null || _playing)
            {
                yield break;
            }
            _playing = true;
            ElementStoneReveal reveal = GetComponent<ElementStoneReveal>();
            if (reveal != null)
            {
                reveal.CancelReveal();
            }
            _instance.SetActive(true);
            foreach (ParticleSystem particles in _originalParticles)
            {
                particles.Pause(false);
            }
            try
            {
                float fillDuration = Mathf.Max(_crackDuration, _glowDelay + _glowDuration);
                for (float elapsed = 0f; elapsed < fillDuration; elapsed += Time.deltaTime)
                {
                    if (_instance == null)
                    {
                        yield break;
                    }
                    _ownedMaterial.SetFloat("_CrackProgress", Mathf.Clamp01(elapsed / _crackDuration));
                    _ownedMaterial.SetFloat("_GlowProgress", Mathf.Clamp01((elapsed - _glowDelay) / _glowDuration));
                    yield return null;
                }
                if (_instance == null)
                {
                    yield break;
                }
                StopOriginalParticles();
                _ownedMaterial.SetFloat("_SurfaceOnly", 0f);
                _ownedMaterial.SetFloat("_ZWrite", 1f);
                _ownedMaterial.renderQueue = 3000;
                _ownedMaterial.SetFloat("_Opacity", 1f);
                _ownedMaterial.SetFloat("_CrackProgress", 1f);
                _ownedMaterial.SetFloat("_GlowProgress", 1f);
                float fallTime = _fallDuration + _upperDelay;
                for (float elapsed = 0f; elapsed < fallTime; elapsed += Time.deltaTime)
                {
                    if (_instance == null)
                    {
                        yield break;
                    }
                    foreach (Fragment fragment in _fragments)
                    {
                        float progress = Mathf.Clamp01((elapsed - fragment.Delay) / _fallDuration);
                        Vector3 position = Vector3.Lerp(fragment.Start, fragment.Destination, progress * progress);
                        if (TrySupportHeight(fragment, position, out float support))
                        {
                            position.y = Mathf.Max(position.y, support);
                            fragment.Transform.position = position;
                        }
                    }
                    yield return null;
                }
                if (_instance == null)
                {
                    yield break;
                }
                foreach (Fragment fragment in _fragments)
                {
                    fragment.Transform.position = fragment.Destination;
                }
                for (float elapsed = 0f; elapsed < _fadeDuration; elapsed += Time.deltaTime)
                {
                    if (_instance == null)
                    {
                        yield break;
                    }
                    _ownedMaterial.SetFloat("_Dissolve", Mathf.Clamp01(elapsed / _fadeDuration));
                    yield return null;
                }
            }
            finally
            {
                Clear();
            }
        }

        private bool TrySupportHeight(Fragment fragment, Vector3 position, out float height)
        {
            height = float.NegativeInfinity;
            // 가장 낮은 꼭짓점뿐 아니라 모든 모서리의 지지 높이를 확인해 경사면 관통을 막는다.
            foreach (Vector3 vertex in fragment.Vertices)
            {
                Vector3 offset = fragment.Rotation * Vector3.Scale(vertex, fragment.Scale);
                Vector3 origin = new Vector3(position.x + offset.x, _probeTop, position.z + offset.z);
                int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, _groundDistance,
                    _groundMask, QueryTriggerInteraction.Ignore);
                if (count == _hits.Length)
                {
                    return false;
                }
                float nearest = float.PositiveInfinity;
                bool found = false;
                Vector3 point = default;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit hit = _hits[i];
                    if (hit.normal.y < 0.55f || hit.collider.GetComponentInParent<ElementChargeSource>() != null ||
                        hit.collider.GetComponentInParent<PartyManager>() != null ||
                        hit.collider.GetComponentInParent<IDamageable>() != null ||
                        hit.collider.gameObject.layer == LayerMask.NameToLayer("Player") ||
                        hit.collider.attachedRigidbody != null || hit.distance >= nearest)
                    {
                        continue;
                    }
                    nearest = hit.distance;
                    point = hit.point;
                    found = true;
                }
                if (!found)
                {
                    return false;
                }
                height = Mathf.Max(height, point.y - offset.y + 0.005f);
            }
            return true;
        }

        private bool TryGetSurfaceMatrix(out Matrix4x4 matrix, out Bounds bounds)
        {
            matrix = Matrix4x4.identity;
            bounds = default;
            var renderer = _surfaceParticles.GetComponent<ParticleSystemRenderer>();
            Camera camera = Camera.main;
            if (renderer == null || renderer.mesh == null || camera == null || _surfaceParticles.particleCount != 1)
            {
                return false;
            }
            var baked = new Mesh();
            try
            {
                renderer.BakeMesh(baked, camera, false);
                Vector3[] source = renderer.mesh.vertices;
                Vector3[] target = baked.vertices;
                if (source.Length != target.Length)
                {
                    return false;
                }
                // ParticleSystem의 회전 해석을 추측하지 않고 원본/렌더 메시의 대응점으로 변환을 구한다.
                for (int a = 1; a < source.Length; a++)
                {
                    for (int b = a + 1; b < source.Length; b++)
                    {
                        for (int c = b + 1; c < source.Length; c++)
                        {
                            Matrix4x4 basis = Basis(source[0], source[a], source[b], source[c]);
                            if (Mathf.Abs(basis.determinant) < 0.0001f)
                            {
                                continue;
                            }
                            Matrix4x4 local = Basis(target[0], target[a], target[b], target[c]) * basis.inverse;
                            for (int i = 0; i < source.Length; i++)
                            {
                                if ((local.MultiplyPoint3x4(source[i]) - target[i]).sqrMagnitude > 0.0001f)
                                {
                                    return false;
                                }
                            }
                            matrix = renderer.transform.localToWorldMatrix * local;
                            bounds = new Bounds(matrix.MultiplyPoint3x4(source[0]), Vector3.zero);
                            foreach (Vector3 vertex in source)
                            {
                                bounds.Encapsulate(matrix.MultiplyPoint3x4(vertex));
                            }
                            return true;
                        }
                    }
                }
                return false;
            }
            finally
            {
                Destroy(baked);
            }
        }

        private static Matrix4x4 Basis(Vector3 origin, Vector3 a, Vector3 b, Vector3 c)
        {
            var matrix = new Matrix4x4();
            matrix.SetColumn(0, new Vector4(a.x - origin.x, a.y - origin.y, a.z - origin.z, 0f));
            matrix.SetColumn(1, new Vector4(b.x - origin.x, b.y - origin.y, b.z - origin.z, 0f));
            matrix.SetColumn(2, new Vector4(c.x - origin.x, c.y - origin.y, c.z - origin.z, 0f));
            matrix.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
            return matrix;
        }

        private void StopOriginalParticles()
        {
            foreach (ParticleSystem particles in _originalParticles)
            {
                if (particles != null && (particles.isPlaying || particles.particleCount > 0))
                {
                    particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        private void OnDisable()
        {
            Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }

        private void Clear()
        {
            _playing = false;
            _fragments = null;
            if (_instance != null)
            {
                _instance.SetActive(false);
                Destroy(_instance);
                _instance = null;
            }
            if (_ownedMaterial != null)
            {
                Destroy(_ownedMaterial);
                _ownedMaterial = null;
            }
            foreach (Mesh mesh in _ownedMeshes)
            {
                Destroy(mesh);
            }
            _ownedMeshes.Clear();
        }
    }
}
