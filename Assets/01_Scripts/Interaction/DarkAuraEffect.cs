using UnityEngine;

// 보스전 광장을 뒤덮는 어두운 기운의 화면 효과 값.
// PC 렌더러의 전체 화면 패스(셰이더 Hidden/MagicMayhem/DarkAura)가 이 전역 셰이더 값을 읽는다. 세기나 반지름이 0이면 화면을 바꾸지 않는다.
public static class DarkAuraEffect
{
    private static readonly int s_centerId = Shader.PropertyToID("_DarkAuraCenter");
    private static readonly int s_strengthId = Shader.PropertyToID("_DarkAuraStrength");
    private static readonly int s_darknessId = Shader.PropertyToID("_DarkAuraDarkness");
    private static readonly int s_safeAId = Shader.PropertyToID("_DarkAuraSafeA");
    private static readonly int s_safeBId = Shader.PropertyToID("_DarkAuraSafeB");

    // 기운에서 뺄 캐릭터 몸체 부피의 개수 (플레이어, 보스)
    public const int SafeCount = 2;

    private static readonly Vector4[] s_safeA = new Vector4[SafeCount];
    private static readonly Vector4[] s_safeB = new Vector4[SafeCount];

    // center: 기운의 중심(월드), radius: 수평 반지름(m),
    // strength: 기운이 남은 정도(0~1, 줄이면 얼룩지며 사라진다), darkness: 얼마나 어두운지(0~1, 전투 중에는 낮게, 공중 시점에서는 높게)
    public static void Set(Vector3 center, float radius, float strength, float darkness)
    {
        Shader.SetGlobalVector(s_centerId, new Vector4(center.x, center.y, center.z, Mathf.Max(0f, radius)));
        Shader.SetGlobalFloat(s_strengthId, Mathf.Clamp01(strength));
        Shader.SetGlobalFloat(s_darknessId, Mathf.Clamp01(darkness));
    }

    // 캐릭터 몸체 부피를 기운에서 뺀다 (index 0 = 플레이어, 1 = 보스). 안 쓰는 칸은 radius 0으로 둔다.
    // feet: 발 위치, radius: 수평 반지름(m), height: 높이(m), softness: 가장자리 부드러움(m)
    public static void SetSafe(int index, Vector3 feet, float radius, float height, float softness)
    {
        if (index < 0 || index >= SafeCount)
            return;

        s_safeA[index] = new Vector4(feet.x, feet.y, feet.z, Mathf.Max(0f, radius));
        s_safeB[index] = new Vector4(Mathf.Max(0f, height), Mathf.Max(0.01f, softness), 0f, 0f);
        Shader.SetGlobalVectorArray(s_safeAId, s_safeA);
        Shader.SetGlobalVectorArray(s_safeBId, s_safeB);
    }

    public static void Clear()
    {
        for (int i = 0; i < SafeCount; i++)
        {
            s_safeA[i] = Vector4.zero;
            s_safeB[i] = Vector4.zero;
        }

        Shader.SetGlobalVectorArray(s_safeAId, s_safeA);
        Shader.SetGlobalVectorArray(s_safeBId, s_safeB);
        Shader.SetGlobalVector(s_centerId, Vector4.zero);
        Shader.SetGlobalFloat(s_strengthId, 0f);
        Shader.SetGlobalFloat(s_darknessId, 0f);
    }
}
