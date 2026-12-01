using UnityEngine;

// 스킬 카메라 계산 모음 (PlayerBSkillCameraFocus가 쓴다). 값만 넣으면 결과가 나오는 계산이라 상태를 갖지 않는다
// 1. 샷 위치: 샷 방식(Face / Shoulder / Orbit)대로 카메라 자리·회전·보는 지점 (A의 SkillCameraFocus와 같은 식)
// 2. 넘어가기 곡선: 진행도 → 섞는 비율
public static class PlayerBShotMath
{
    // 샷 방식에 따라 이번 프레임 카메라의 목표 위치와 회전, 보는 지점을 구한다
    // feet = B 발 위치, anchor = 스킬 중심, axis = 시전 순간 B → 중심 수평 방향, angle = 지금 각도, startFeetY = 시전 순간 발 높이
    // shotTime = 샷이 시작된 뒤 흐른 시간 (UseMotion 구도 변화·잔떨림에 쓴다. A와 같은 식)
    public static void ComputePose(SkillShot shot, Vector3 feet, Vector3 anchor, Vector3 axis, float angle, float startFeetY, Quaternion fallback,
        float shotTime, out Vector3 position, out Quaternion rotation, out Vector3 look)
    {
        // 샷 도중 구도 변화: 거리·카메라 높이·시선 높이·시선 쏠림이 MotionTime 동안 끝 값으로 간다 (A와 같음)
        float distance = shot.Distance;
        float cameraHeight = shot.CameraHeight;
        float lookHeight = 0f;
        float lookBias = shot.LookBias;
        float verticalFollow = shot.VerticalFollow;

        if (shot.UseMotion)
        {
            float motionT = Mathf.Clamp01(shotTime / shot.MotionTime);
            float motion = shot.FastStart ? 1f - (1f - motionT) * (1f - motionT) : Mathf.SmoothStep(0f, 1f, motionT);

            if (shot.LookBiasEnd >= 0f) lookBias = Mathf.Lerp(shot.LookBias, shot.LookBiasEnd, motion);
            if (shot.VerticalFollowEnd >= 0f) verticalFollow = Mathf.Lerp(shot.VerticalFollow, shot.VerticalFollowEnd, motion);

            distance = Mathf.Lerp(shot.Distance, shot.DistanceEnd, motion);
            cameraHeight = Mathf.Lerp(shot.CameraHeight, shot.CameraHeightEnd, motion);
            lookHeight = Mathf.Lerp(shot.LookHeightStart, shot.LookHeightEnd, motion);
        }

        if (shot.Mode == SkillShotMode.Face)
        {
            // B 얼굴 앞(스킬 중심 쪽)에서 angle만큼 옆으로 벌어진 자리에서 얼굴을 본다
            look = feet + Vector3.up * shot.PivotHeight;
            Vector3 faceDirection = Quaternion.AngleAxis(angle, Vector3.up) * axis;
            position = look + faceDirection * distance + Vector3.up * cameraHeight;
            look += Vector3.up * lookHeight;
        }
        else if (shot.Mode == SkillShotMode.Shoulder)
        {
            // B 어깨 뒤에서 스킬 중심을 본다 (SideOffset + = 오른쪽 어깨, A와 같은 식)
            // Shoulder의 axis = 지금 B → 중심 방향 (부르는 쪽이 TurnSmoothTime으로 부드럽게 돌려서 넘긴다)
            Vector3 forward = axis;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            position = feet + Vector3.up * shot.PivotHeight + right * shot.SideOffset - forward * distance + Vector3.up * (cameraHeight - shot.CameraHeight);
            look = anchor + Vector3.up * lookHeight;
        }
        else
        {
            // Orbit: 스킬 중심과 B 사이를 보며 그 주위를 돈다 (B가 뜨면 VerticalFollow만큼 따라 오른다)
            look = Vector3.Lerp(anchor, feet, lookBias);
            look.y += (feet.y - startFeetY) * verticalFollow;

            Vector3 orbitDirection = Quaternion.AngleAxis(angle, Vector3.up) * -axis;
            position = look + orbitDirection * distance + Vector3.up * cameraHeight;
            look += Vector3.up * lookHeight;
        }

        rotation = LookAt(position, look, fallback);

        if (shot.ShakeStrength > 0f) rotation *= Shake(shot, shotTime);
    }

    // 샷 시간에 따라 부드럽게 변하는 노이즈로 만든 아주 작은 회전 (잔떨림, A와 같은 식)
    public static Quaternion Shake(SkillShot shot, float shotTime)
    {
        float t = shotTime * shot.ShakeSpeed;
        float pitch = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f;
        float yaw = (Mathf.PerlinNoise(t, 5.71f) - 0.5f) * 2f;
        float roll = (Mathf.PerlinNoise(t, 9.13f) - 0.5f) * 2f;

        return Quaternion.Euler(pitch * shot.ShakeStrength, yaw * shot.ShakeStrength, roll * shot.ShakeStrength * 0.5f);
    }

    // from에서 to를 보는 회전. 두 점이 거의 같으면 fallback
    public static Quaternion LookAt(Vector3 from, Vector3 to, Quaternion fallback)
    {
        Vector3 toLook = to - from;

        if (toLook.sqrMagnitude < 0.0001f) return fallback;

        return Quaternion.LookRotation(toLook, Vector3.up);
    }

    // 넘어가기 진행도(0~1) → 섞는 비율
    // 첫 기울기가 없으면 천천히 출발해 천천히 멈춘다 (A와 같은 SmoothStep)
    // 있으면 그 기울기로 바로 출발해 천천히 멈춘다 (Hermite 곡선: 시작 기울기 = startSlope, 끝 기울기 = 0)
    public static float BlendWeight(float t, float startSlope)
    {
        if (startSlope <= 0f) return Mathf.SmoothStep(0f, 1f, t);

        float t2 = t * t;
        float t3 = t2 * t;
        return (t3 - 2f * t2 + t) * startSlope + (-2f * t3 + 3f * t2);
    }
}
