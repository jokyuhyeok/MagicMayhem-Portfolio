using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 화면을 기울어진 선 하나로 갈라 한쪽은 아래로, 다른 쪽은 위로 밀어 그리는 전체 화면 효과의 값.
    /// PC 렌더러의 전체 화면 패스(셰이더 Hidden/MagicMayhem/ScreenSplit)가 이 전역 셰이더 값을 읽는다. 진행도가 0이면 화면을 바꾸지 않는다.
    /// 씬의 카메라나 렌더러를 참조하지 않으므로 어느 연출에서든 값만 바꿔 쓴다. 게임 로직은 이 효과에 의존하지 않는다.
    /// </summary>
    public static class ScreenSplitEffect
    {
        private static readonly int s_progressId = Shader.PropertyToID("_ScreenSplitProgress");
        private static readonly int s_angleId = Shader.PropertyToID("_ScreenSplitAngle");
        private static readonly int s_offsetId = Shader.PropertyToID("_ScreenSplitOffset");
        private static readonly int s_colorId = Shader.PropertyToID("_ScreenSplitColor");
        private static readonly int s_glowId = Shader.PropertyToID("_ScreenSplitGlow");
        private static readonly int s_flashId = Shader.PropertyToID("_ScreenSplitFlash");

        // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 갈라지지 않은 화면으로 시작한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Shader.SetGlobalFloat(s_progressId, 0f);
            Shader.SetGlobalFloat(s_flashId, 0f);
        }

        // 갈라지는 선과 모양을 정한다.
        // angle: 수직에서 시계 방향으로 기운 각도(도, 양수면 '/' 모양). offset: 진행도 1일 때 각 쪽이 선을 따라 밀리는 거리(화면 높이 비율).
        // color: 틈에서 빛나는 색(알파는 세기). glow: 틈 둘레로 번지는 빛의 폭(화면 높이 비율)
        public static void Configure(float angle, float offset, Color color, float glow)
        {
            Shader.SetGlobalFloat(s_angleId, angle * Mathf.Deg2Rad);
            Shader.SetGlobalFloat(s_offsetId, offset);
            Shader.SetGlobalColor(s_colorId, color);
            Shader.SetGlobalFloat(s_glowId, glow);
        }

        // 0이면 갈라지지 않은 화면, 1이면 최대로 갈라진 화면
        public static void SetProgress(float progress)
        {
            Shader.SetGlobalFloat(s_progressId, Mathf.Max(0f, progress));
        }

        // 참격 순간의 섬광. 1이면 선을 따라 넓고 밝은 빛줄기, 0이면 없음
        public static void SetFlash(float flash)
        {
            Shader.SetGlobalFloat(s_flashId, Mathf.Clamp01(flash));
        }
    }
}
