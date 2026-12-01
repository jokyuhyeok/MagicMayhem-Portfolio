using System.Reflection;
using UnityEngine;

namespace UI
{
    // 락온 아이콘 그림(조준 원, 화살표)을 PlayerA 락온 이펙트(PlayerATargetMarker의 표식 프리팹)에서 가져온다.
    // 화면 UI 락온 표식(LockOnMarkerView)과 락온 가능 힌트(ElementLockHintView)가 같이 쓴다. 이펙트 그림이 바뀌면 둘 다 같이 바뀐다
    public static class LockIconTextures
    {
        private static readonly BindingFlags s_private = BindingFlags.NonPublic | BindingFlags.Instance;

        public static void Find(out Texture ring, out Texture arrows)
        {
            ring = null;
            arrows = null;
            PlayerATargetMarker marker = Object.FindFirstObjectByType<PlayerATargetMarker>(FindObjectsInactive.Include);
            var markerObject = marker != null ? marker.GetType().GetField("_marker", s_private)?.GetValue(marker) as GameObject : null;

            if (markerObject == null)
                return;

            foreach (ParticleSystemRenderer renderer in markerObject.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                Texture texture = renderer.sharedMaterial != null ? renderer.sharedMaterial.mainTexture : null;

                if (texture == null)
                    continue;

                if (texture.name.Contains("Arrow"))
                    arrows ??= texture;
                else
                    ring ??= texture;
            }
        }
    }
}
