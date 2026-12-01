using UnityEngine;
using UnityEngine.UI;

namespace UI.Skill
{
    // 면을 채우지 않는 얇은 이중 육각선. 아이콘 그림과 궤도는 별도 오브젝트로 유지한다.
    public sealed class SkillRewardHexFrame : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            DrawRing(mesh, rect, 5f, new Color(0.70f, 0.42f, 1f, 0.14f) * color);
            DrawRing(mesh, rect, 0.9f, new Color(0.94f, 0.86f, 1f, 0.7f) * color);
            rect.xMin += 4f;
            rect.xMax -= 4f;
            rect.yMin += 4.6f;
            rect.yMax -= 4.6f;
            DrawRing(mesh, rect, 4f, new Color(0.69f, 0.37f, 1f, 0.2f) * color);
            DrawRing(mesh, rect, 1.3f, new Color(0.95f, 0.88f, 1f, 1f) * color);
        }

        private static void DrawRing(VertexHelper mesh, Rect rect, float width, Color tint)
        {
            int start = mesh.currentVertCount;
            for (int i = 0; i < 6; i++)
            {
                float angle = (90f + i * 60f) * Mathf.Deg2Rad;
                Vector2 direction = new Vector2(Mathf.Cos(angle) / Mathf.Sqrt(3), Mathf.Sin(angle) * 0.5f);
                Vector2 outer = rect.center + Vector2.Scale(direction, rect.size);
                Vector2 inner = rect.center + Vector2.Scale(direction, rect.size - new Vector2(width * 2f, width * 2.3f));
                mesh.AddVert(outer, tint, Vector2.zero);
                mesh.AddVert(inner, tint, Vector2.zero);
            }

            for (int i = 0; i < 6; i++)
            {
                int a = start + i * 2;
                int b = start + (i + 1) % 6 * 2;
                mesh.AddTriangle(a, b, a + 1);
                mesh.AddTriangle(a + 1, b, b + 1);
            }
        }
    }
}
