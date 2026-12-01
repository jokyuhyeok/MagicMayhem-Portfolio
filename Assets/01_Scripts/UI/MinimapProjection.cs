using UnityEngine;

namespace UI
{
    // 지도 방향을 고정하고 월드 XZ 차이를 UI XY로 변환한다. range는 세로 반경이다.
    public static class MinimapProjection
    {
        public static Vector2 WorldToLocal(Vector3 position, Vector3 center, Vector2 viewSize, float range)
        {
            float scale = viewSize.y / (Mathf.Max(1f, range) * 2f);
            return new Vector2((position.x - center.x) * scale, (position.z - center.z) * scale);
        }

        public static bool IsInside(Vector2 position, Vector2 viewSize, float markerSize)
        {
            float margin = Mathf.Max(0f, markerSize) * 0.5f;
            return Mathf.Abs(position.x) + margin <= viewSize.x * 0.5f
                && Mathf.Abs(position.y) + margin <= viewSize.y * 0.5f;
        }
    }
}
