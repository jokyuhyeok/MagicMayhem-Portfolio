using UnityEngine;

namespace Enemy
{
    /// <summary>
    /// 충돌 지점에서 화면을 방사형 빗살 빛줄기로 찢어 늘리는 전체 화면 임팩트 효과의 값.
    /// PC 렌더러의 전체 화면 패스(셰이더 Hidden/MagicMayhem/ImpactBurst)가 이 전역 셰이더 값을 읽는다. 세기·섬광·암전·글리치가 모두 0이면 화면을 바꾸지 않는다.
    /// 씬의 카메라나 렌더러를 참조하지 않으므로 어느 연출에서든 값만 바꿔 쓴다. 게임 로직은 이 효과에 의존하지 않는다.
    /// </summary>
    public static class ImpactBurstEffect
    {
        private static readonly int s_strengthId = Shader.PropertyToID("_ImpactBurstStrength");
        private static readonly int s_flashId = Shader.PropertyToID("_ImpactBurstFlash");
        private static readonly int s_blackoutId = Shader.PropertyToID("_ImpactBurstBlackout");
        private static readonly int s_glitchId = Shader.PropertyToID("_ImpactBurstGlitch");
        private static readonly int s_monoId = Shader.PropertyToID("_ImpactBurstMono");
        private static readonly int s_whiteId = Shader.PropertyToID("_ImpactBurstWhite");
        private static readonly int s_centerId = Shader.PropertyToID("_ImpactBurstCenter");
        private static readonly int s_colorId = Shader.PropertyToID("_ImpactBurstColor");
        private static readonly int s_fringeId = Shader.PropertyToID("_ImpactBurstFringe");
        private static readonly int s_seedId = Shader.PropertyToID("_ImpactBurstSeed");
        private static readonly int s_worldId = Shader.PropertyToID("_ImpactBurstWorld");
        private static readonly int s_silhouetteRadiusId = Shader.PropertyToID("_ImpactBurstSilhouetteRadius");
        private static readonly int s_invViewProjId = Shader.PropertyToID("_ImpactBurstInvViewProj");
        private static readonly int s_cameraPosId = Shader.PropertyToID("_ImpactBurstCameraPos");
        private static readonly int s_shieldsId = Shader.PropertyToID("_ImpactBurstShields");
        private static readonly int s_shieldRimId = Shader.PropertyToID("_ImpactBurstShieldRim");

        // 셰이더가 받는 보호막 수. 전역 배열은 처음 넣은 길이로 고정되므로 늘 이 길이로 넣는다
        public const int MaxShields = 4;
        private static readonly Vector4[] s_shields = new Vector4[MaxShields];

        // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 효과가 꺼진 화면으로 시작한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Clear();
        }

        // 빛줄기 본색과, 빛줄기 가장자리에 갈라져 나오는 색을 정한다.
        // silhouetteRadius: 폭발 중심에서 이 거리(m) 안의 바닥이 아닌 물체는 빛을 가려 빛줄기가 그 자리에서 끊긴다. 0이면 가리지 않음
        public static void Configure(Color color, Color fringe, float silhouetteRadius)
        {
            Shader.SetGlobalColor(s_colorId, color);
            Shader.SetGlobalColor(s_fringeId, fringe);
            Shader.SetGlobalFloat(s_silhouetteRadiusId, Mathf.Max(0f, silhouetteRadius));
        }

        // 방사 중심. viewportPoint는 화면에서의 위치(뷰포트 좌표, 0~1), worldPoint와 groundHeight는 빛을 가리는 물체를 고르는 기준(폭발 중심과 바닥 높이)이다.
        // camera는 깊이를 월드 위치로 되돌리는 데 쓴다 (매 프레임 넘겨 카메라가 움직여도 맞게 한다)
        public static void SetCenter(Vector2 viewportPoint, Vector3 worldPoint, float groundHeight, Camera camera)
        {
            Shader.SetGlobalVector(s_centerId, viewportPoint);
            Shader.SetGlobalVector(s_worldId, new Vector4(worldPoint.x, worldPoint.y, worldPoint.z, groundHeight));

            if (camera != null)
            {
                Matrix4x4 viewProj = GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix;
                Shader.SetGlobalMatrix(s_invViewProjId, viewProj.inverse);
                Shader.SetGlobalVector(s_cameraPosId, camera.transform.position);
            }
        }

        // 빛을 가리는 보호막(구). 테두리 둘레가 노이즈 섞인 띠로 빛을 가려 빛줄기가 끊긴다.
        // shields: 중심(xyz)과 반지름(w), count개만 쓴다. rimWidth: 띠의 기본 폭(m)
        public static void SetShields(Vector4[] shields, int count, float rimWidth)
        {
            for (int i = 0; i < MaxShields; i++)
                s_shields[i] = i < count ? shields[i] : Vector4.zero;

            Shader.SetGlobalVectorArray(s_shieldsId, s_shields);
            Shader.SetGlobalFloat(s_shieldRimId, Mathf.Max(0f, rimWidth));
        }

        // strength: 방사형으로 늘어나는 정도, flash: 밝게 날리는 섬광, blackout: 밝은 빛줄기만 남기는 암전, glitch: 사각 조각 밀림,
        // mono: 장면을 대비 높은 흑백으로 바꾸는 정도 (빛줄기·섬광은 색을 유지한다),
        // white: 장면을 하얗게 덮는 정도. 빛줄기는 흰 바탕 위에도 그린다 (모두 0~1)
        public static void Set(float strength, float flash, float blackout, float glitch, float mono, float white)
        {
            Shader.SetGlobalFloat(s_strengthId, Mathf.Clamp01(strength));
            Shader.SetGlobalFloat(s_flashId, Mathf.Clamp01(flash));
            Shader.SetGlobalFloat(s_blackoutId, Mathf.Clamp01(blackout));
            Shader.SetGlobalFloat(s_glitchId, Mathf.Clamp01(glitch));
            Shader.SetGlobalFloat(s_monoId, Mathf.Clamp01(mono));
            Shader.SetGlobalFloat(s_whiteId, Mathf.Clamp01(white));
            Shader.SetGlobalFloat(s_seedId, Random.value * 100f);
        }

        public static void Clear()
        {
            Set(0f, 0f, 0f, 0f, 0f, 0f);
        }
    }
}
