using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ElementObstacle
{
    // 마력석이 다 차면 원래 모습을 지우고 수정 조각을 사방으로 튀긴다.
    // 조각은 바닥에 튕겨 구르다 작아지며 사라지고, 흡수 입자는 조각이 떨어진 자리에서 출발한다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ElementStone))]
    public class ElementStoneBreak : MonoBehaviour
    {
        [Tooltip("조각 재질 (URP Lit + Emission). 색은 속성에 맞춰 덮어쓴다")]
        [SerializeField] private Material _shardMaterial;
        [SerializeField] private Color _fireColor = new Color(1f, 0.45f, 0.18f);
        [SerializeField] private Color _lightningColor = new Color(0.4f, 0.45f, 1f);
        [SerializeField, Min(0f)] private float _emission = 6f;
        [SerializeField, Range(4, 40)] private int _shardCount = 18;
        [Tooltip("조각 크기 (마력석 크기에 대한 비율)")]
        [SerializeField] private Vector2 _shardSize = new Vector2(0.12f, 0.26f);
        [SerializeField] private Vector2 _outSpeed = new Vector2(2f, 4.5f);
        [SerializeField] private Vector2 _upSpeed = new Vector2(2f, 5.5f);
        [SerializeField, Min(0f)] private float _gravity = 16f;
        [Tooltip("조각이 남아 있는 시간 (끝 0.5초 동안 작아지며 사라진다)")]
        [SerializeField, Min(0.5f)] private float _lifetime = 1.8f;
        [Tooltip("깨진 뒤 흡수 입자가 출발할 때까지 기다리는 시간")]
        [SerializeField, Min(0f)] private float _absorbDelay = 0.6f;
        [SerializeField] private LayerMask _groundMask = 1;

        private static Mesh[] s_meshes;
        private static readonly int s_baseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int s_emissionColor = Shader.PropertyToID("_EmissionColor");

        public Vector3 AbsorptionOrigin { get; private set; }
        public bool CanPlay => isActiveAndEnabled && _shardMaterial != null;

        public IEnumerator Play(Bounds bounds, DamageElement element)
        {
            AbsorptionOrigin = bounds.center;
            HideOriginal();
            Color color = element == DamageElement.Fire ? _fireColor : _lightningColor;
            var runner = SpawnShards(bounds, color);
            for (float t = 0f; t < _absorbDelay; t += Time.deltaTime) yield return null;
            if (runner != null) AbsorptionOrigin = runner.Center + Vector3.up * 0.3f;
        }

        // 원래 마력석(파티클로 그린 모양)을 바로 지운다. 타격 불꽃처럼 따로 쓰는 입자는 남긴다
        private void HideOriginal()
        {
            var reveal = GetComponent<ElementStoneReveal>();
            if (reveal != null) reveal.CancelReveal();
            foreach (var ps in GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.gameObject.name == "HitSparks") continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private ShardRunner SpawnShards(Bounds bounds, Color color)
        {
            EnsureMeshes();
            float stoneSize = Mathf.Max(0.3f, (bounds.size.x + bounds.size.y + bounds.size.z) / 3f);
            float ground = GroundHeight(bounds);
            var root = new GameObject("ElementStoneShards");
            root.transform.position = bounds.center;
            var runner = root.AddComponent<ShardRunner>();

            var block = new MaterialPropertyBlock();
            block.SetColor(s_baseColor, Color.Lerp(color, Color.white, 0.35f));
            block.SetColor(s_emissionColor, color * _emission);

            var shards = new List<ShardRunner.Shard>(_shardCount);
            for (int i = 0; i < _shardCount; i++)
            {
                var go = new GameObject("Shard");
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = s_meshes[i % s_meshes.Length];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _shardMaterial;
                renderer.SetPropertyBlock(block);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                // 마력석 안쪽 아무 곳에서 출발해 바깥쪽으로 튄다
                Vector3 local = Vector3.Scale(Random.insideUnitSphere * 0.5f, bounds.size * 0.7f);
                Vector3 outward = new Vector3(local.x, 0f, local.z);
                if (outward.sqrMagnitude < 0.0001f) outward = Random.insideUnitCircle.normalized;
                outward = new Vector3(outward.x, 0f, outward.z).normalized;
                float size = stoneSize * Random.Range(_shardSize.x, _shardSize.y);
                go.transform.position = bounds.center + local;
                go.transform.rotation = Random.rotation;
                go.transform.localScale = new Vector3(size, size * Random.Range(1.2f, 2.2f), size);
                shards.Add(new ShardRunner.Shard
                {
                    Transform = go.transform,
                    Velocity = outward * Random.Range(_outSpeed.x, _outSpeed.y) + Vector3.up * Random.Range(_upSpeed.x, _upSpeed.y),
                    Spin = Random.onUnitSphere * Random.Range(360f, 900f),
                    Scale = go.transform.localScale,
                    Radius = size * 0.5f,
                });
            }
            runner.Begin(shards, ground, _gravity, _lifetime);
            return runner;
        }

        private float GroundHeight(Bounds bounds)
        {
            var hits = Physics.RaycastAll(bounds.center + Vector3.up * bounds.extents.y, Vector3.down, bounds.size.y + 10f,
                _groundMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform) || hit.normal.y < 0.5f) continue;
                if (hit.point.y > bounds.center.y) continue;
                best = Mathf.Max(best, hit.point.y);
            }
            return float.IsNegativeInfinity(best) ? bounds.min.y : best;
        }

        // 모서리가 각진 수정 조각 메시 몇 종류를 만들어 돌려 쓴다 (면마다 법선을 따로 둬 반짝이게)
        private static void EnsureMeshes()
        {
            if (s_meshes != null) return;
            var random = new System.Random(7);
            s_meshes = new Mesh[4];
            for (int m = 0; m < s_meshes.Length; m++)
            {
                int sides = 5 + m % 2;
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float angle = (i + (float)random.NextDouble() * 0.35f) / sides * Mathf.PI * 2f;
                    float radius = 0.35f + (float)random.NextDouble() * 0.25f;
                    ring[i] = new Vector3(Mathf.Cos(angle) * radius, ((float)random.NextDouble() - 0.5f) * 0.15f, Mathf.Sin(angle) * radius);
                }
                Vector3 top = new Vector3(((float)random.NextDouble() - 0.5f) * 0.2f, 0.5f, ((float)random.NextDouble() - 0.5f) * 0.2f);
                Vector3 bottom = new Vector3(((float)random.NextDouble() - 0.5f) * 0.2f, -0.3f - (float)random.NextDouble() * 0.2f, ((float)random.NextDouble() - 0.5f) * 0.2f);
                var vertices = new List<Vector3>();
                var triangles = new List<int>();
                void Tri(Vector3 a, Vector3 b, Vector3 c)
                {
                    triangles.Add(vertices.Count); vertices.Add(a);
                    triangles.Add(vertices.Count); vertices.Add(b);
                    triangles.Add(vertices.Count); vertices.Add(c);
                }
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = ring[i], b = ring[(i + 1) % sides];
                    Tri(top, b, a);
                    Tri(bottom, a, b);
                }
                var mesh = new Mesh { name = "ElementStoneShard_" + m };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                s_meshes[m] = mesh;
            }
        }

        private sealed class ShardRunner : MonoBehaviour
        {
            public struct Shard
            {
                public Transform Transform;
                public Vector3 Velocity;
                public Vector3 Spin;
                public Vector3 Scale;
                public float Radius;
            }

            private List<Shard> _shards;
            private float _ground;
            private float _gravity;
            private float _lifetime;
            private float _age;

            public Vector3 Center
            {
                get
                {
                    if (_shards == null || _shards.Count == 0) return transform.position;
                    Vector3 sum = Vector3.zero;
                    foreach (var shard in _shards) sum += shard.Transform.position;
                    return sum / _shards.Count;
                }
            }

            public void Begin(List<Shard> shards, float ground, float gravity, float lifetime)
            {
                _shards = shards;
                _ground = ground;
                _gravity = gravity;
                _lifetime = lifetime;
            }

            private void Update()
            {
                if (_shards == null) return;
                float dt = Time.deltaTime;
                _age += dt;
                float shrink = Mathf.Clamp01((_lifetime - _age) / 0.5f);
                for (int i = 0; i < _shards.Count; i++)
                {
                    Shard s = _shards[i];
                    s.Velocity.y -= _gravity * dt;
                    Vector3 position = s.Transform.position + s.Velocity * dt;
                    float floor = _ground + s.Radius * shrink;
                    if (position.y < floor)
                    {
                        // 바닥에 닿으면 튕기며 미끄러지다 멈춘다
                        position.y = floor;
                        if (s.Velocity.y < 0f) s.Velocity.y = -s.Velocity.y * 0.3f;
                        s.Velocity.x *= 0.7f;
                        s.Velocity.z *= 0.7f;
                        s.Spin *= 0.6f;
                    }
                    s.Transform.position = position;
                    s.Transform.Rotate(s.Spin * dt, Space.World);
                    s.Transform.localScale = s.Scale * shrink;
                    _shards[i] = s;
                }
                if (_age >= _lifetime) Destroy(gameObject);
            }
        }
    }
}
