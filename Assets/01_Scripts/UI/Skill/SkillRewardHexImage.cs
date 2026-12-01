using UnityEngine;
using UnityEngine.UI;

namespace UI.Skill
{
    // 보상 배지의 그림 영역만 육각형에 채운다. 원본 Sprite와 다른 UI의 사용에는 영향을 주지 않는다.
    public sealed class SkillRewardHexImage : Image
    {
        [SerializeField] private Rect _artRegion = new Rect(0.08f, 0.30f, 0.84f, 0.64f);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (sprite == null)
            {
                return;
            }

            Rect bounds = GetPixelAdjustedRect();
            Vector4 uv = UnityEngine.Sprites.DataUtility.GetOuterUV(sprite);
            AddVertex(mesh, bounds, uv, new Vector2(0.5f, 0.5f));
            for (int i = 0; i < 6; i++)
            {
                float angle = (90 + i * 60) * Mathf.Deg2Rad;
                Vector2 point = new Vector2(0.5f + Mathf.Cos(angle) / Mathf.Sqrt(3), 0.5f + Mathf.Sin(angle) * 0.5f);
                AddVertex(mesh, bounds, uv, point);
            }

            for (int i = 0; i < 6; i++)
            {
                mesh.AddTriangle(0, i + 1, (i + 1) % 6 + 1);
            }
        }

        private void AddVertex(VertexHelper mesh, Rect bounds, Vector4 uv, Vector2 point)
        {
            Vector2 position = new Vector2(bounds.xMin + bounds.width * point.x, bounds.yMin + bounds.height * point.y);
            Vector2 texturePoint = new Vector2(
                Mathf.Lerp(uv.x, uv.z, _artRegion.x + _artRegion.width * point.x),
                Mathf.Lerp(uv.y, uv.w, _artRegion.y + _artRegion.height * point.y));
            mesh.AddVert(position, color, texturePoint);
        }
    }
}
