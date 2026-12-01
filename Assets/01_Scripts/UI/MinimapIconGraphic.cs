using UnityEngine;
using UnityEngine.UI;

namespace UI
{
    // 실제 월드 표식과 미리보기에서 같은 미니맵 아이콘을 사용한다.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MinimapIconGraphic : MaskableGraphic
    {
        [SerializeField] private MinimapMarkerKind _kind;

        public void SetKind(MinimapMarkerKind kind)
        {
            if (_kind == kind)
            {
                return;
            }

            _kind = kind;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            Vector2 center = rect.center;
            float radius = Mathf.Min(rect.width, rect.height) * 0.5f;

            switch (_kind)
            {
                case MinimapMarkerKind.Enemy:
                    DrawEnemy(mesh, center, radius);
                    break;
                case MinimapMarkerKind.Npc:
                    DrawNpc(mesh, center, radius);
                    break;
                case MinimapMarkerKind.Objective:
                    DrawObjective(mesh, center, radius);
                    break;
                case MinimapMarkerKind.FireStone:
                case MinimapMarkerKind.LightningStone:
                    DrawStone(mesh, center, radius, _kind == MinimapMarkerKind.FireStone);
                    break;
            }
        }

        private void DrawEnemy(VertexHelper mesh, Vector2 center, float radius)
        {
            Color shadow = new(0.19f, 0.10f, 0.18f, color.a * 0.6f);
            Ring(mesh, center, radius * 0.85f, radius * 0.45f, shadow);
            Ring(mesh, center, radius * 0.72f, radius * 0.52f, color);
            float reach = radius * 0.76f;
            Stroke(mesh, center + new Vector2(-reach, -reach), center + new Vector2(reach, reach), Mathf.Max(1f, radius * 0.18f), color);
            Stroke(mesh, center + new Vector2(-reach, reach), center + new Vector2(reach, -reach), Mathf.Max(1f, radius * 0.18f), color);
        }

        private void DrawNpc(VertexHelper mesh, Vector2 center, float radius)
        {
            Color shadow = new(0.17f, 0.17f, 0.23f, color.a * 0.65f);
            Vector2 head = center + Vector2.up * radius * 0.52f;
            Disc(mesh, head, radius * 0.35f, shadow);
            Body(mesh, center, radius * 1.12f, shadow);
            Disc(mesh, head, radius * 0.25f, color);
            Body(mesh, center, radius, color);
            Stroke(mesh, center + new Vector2(0f, -radius * 0.75f), center + new Vector2(0f, -radius * 0.25f), Mathf.Max(0.7f, radius * 0.1f), shadow);
        }

        private static void Body(VertexHelper mesh, Vector2 center, float radius, Color tint)
        {
            Quad(mesh,
                center + new Vector2(-radius * 0.29f, radius * 0.12f),
                center + new Vector2(radius * 0.29f, radius * 0.12f),
                center + new Vector2(radius * 0.45f, -radius * 0.82f),
                center + new Vector2(-radius * 0.45f, -radius * 0.82f), tint);
        }

        private void DrawObjective(VertexHelper mesh, Vector2 center, float radius)
        {
            Color border = new(1f, 1f, 1f, color.a);
            Diamond(mesh, center, radius * 0.94f, border);
            Diamond(mesh, center, radius * 0.74f, color);
            Stroke(mesh, center + Vector2.up * radius * 0.39f, center - Vector2.up * radius * 0.1f, Mathf.Max(1f, radius * 0.15f), border);
            Disc(mesh, center - Vector2.up * radius * 0.37f, Mathf.Max(0.65f, radius * 0.1f), border);
        }

        private void DrawStone(VertexHelper mesh, Vector2 center, float radius, bool fire)
        {
            Diamond(mesh, center, radius, new Color(0.12f, 0.1f, 0.2f, color.a));
            Diamond(mesh, center, radius * 0.82f, color);
            var white = new Color(1f, 1f, 1f, color.a);
            float r = radius * 0.55f;
            if (fire)
            {
                Quad(mesh, center + new Vector2(-r * 0.7f, -r * 0.3f),
                    center + new Vector2(-r * 0.35f, r * 0.55f), center + Vector2.up * r,
                    center + new Vector2(r * 0.65f, -r * 0.3f), white);
                Disc(mesh, center - Vector2.up * r * 0.25f, r * 0.6f, white);
            }
            else
            {
                Stroke(mesh, center + new Vector2(r * 0.4f, r), center + new Vector2(-r * 0.3f, 0), 1.6f, white);
                Stroke(mesh, center + new Vector2(-r * 0.3f, 0), center + new Vector2(r * 0.3f, 0), 1.6f, white);
                Stroke(mesh, center + new Vector2(r * 0.3f, 0), center + new Vector2(-r * 0.4f, -r), 1.6f, white);
            }
        }

        private static void Diamond(VertexHelper mesh, Vector2 center, float radius, Color tint)
        {
            Quad(mesh, center + Vector2.up * radius, center + Vector2.right * radius,
                center + Vector2.down * radius, center + Vector2.left * radius, tint);
        }

        private static void Disc(VertexHelper mesh, Vector2 center, float radius, Color tint)
        {
            const int Segments = 24;
            int start = mesh.currentVertCount;
            mesh.AddVert(center, tint, Vector2.zero);

            for (int i = 0; i <= Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint, Vector2.zero);
                if (i > 0)
                {
                    mesh.AddTriangle(start, start + i, start + i + 1);
                }
            }
        }

        private static void Ring(VertexHelper mesh, Vector2 center, float outer, float inner, Color tint)
        {
            const int Segments = 32;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                float next = (i + 1) * Mathf.PI * 2f / Segments;
                Vector2 a = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 b = new(Mathf.Cos(next), Mathf.Sin(next));
                Quad(mesh, center + a * outer, center + b * outer, center + b * inner, center + a * inner, tint);
            }
        }

        private static void Stroke(VertexHelper mesh, Vector2 start, Vector2 end, float width, Color tint)
        {
            Vector2 direction = (end - start).normalized;
            Vector2 normal = new Vector2(-direction.y, direction.x) * (width * 0.5f);
            Quad(mesh, start + normal, end + normal, end - normal, start - normal, tint);
        }

        private static void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, tint, Vector2.zero);
            mesh.AddVert(b, tint, Vector2.zero);
            mesh.AddVert(c, tint, Vector2.zero);
            mesh.AddVert(d, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
