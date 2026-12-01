using UnityEngine;

// 게임필의 단일 진입점. 게임플레이 코드는 이것만 부른다.
//
//   GameFeel.Play(profile);                       // 프로필에 적힌 연출을 모두 낸다
//   GameFeel.Play(profile, hitDirection);         // 흔들림 방향을 넘긴다 (예: 맞은 방향)
//   GameFeel.Play(profile, null, 0.5f);           // 세기를 절반으로
//   GameFeel.Play(source, profile);               // 캐릭터가 낼 때: source.IsControlled가 false면 아무것도 하지 않는다
//
// 실제 처리는 자동 생성되는 GameFeelRunner가 한다. 카메라 쪽 설정은 GameFeelCameraExtension 참고.
public static class GameFeel
{
    // 연출 전체 켜기/끄기 (디버그용)
    public static bool Enabled { get; set; } = true;

    // 흔들림과 FOV 펀치의 전체 배율 (0~1, 접근성 옵션용). 시간 연출에는 적용하지 않는다
    public static float Intensity { get; set; } = 1f;

    // 지금 카메라에 더해야 할 FOV 변화량(도)
    public static float FovOffset => GameFeelRunner.Instance != null ? GameFeelRunner.Instance.FovOffset : 0f;

    // 연출을 내던 캐릭터가 교체돼 빠질 때 진행 중이던 연출을 줄여서 끝내는 시간(초). 스킬 슬로우가 풀리는 시간과 같다
    public const float SourceLostBlendOut = 0.1f;

    // 에디터에서 Domain Reload를 끈 경우에도 플레이마다 기본값으로 시작하도록 되돌린다
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Enabled = true;
        Intensity = 1f;
    }

    // 캐릭터와 상관없는 연출 (환경, UI 등). 눈에 보이는 연출 중 후처리와 셰이더만 나가고, VFX와 머티리얼은 기준이 없어 건너뛴다
    public static void Play(GameFeelProfile profile, Vector3? shakeDirection = null, float scale = 1f)
    {
        PlayCore(null, profile, shakeDirection, scale, null, default);
    }

    // 줌 펄스의 초점을 월드 지점에 맞춰 낸다. FOV 펀치가 커지고 줄어드는 만큼 카메라가 그 지점을 향해 돌아, 화면 중심이 아니라 그 지점으로 확대된다
    public static void PlayZoomFocus(GameFeelProfile profile, Vector3 focus, float scale = 1f)
    {
        PlayCore(null, profile, null, scale, null, default);

        GameFeelRunner runner = GameFeelRunner.Instance;

        if (Enabled && profile != null && runner != null)
            runner.PlayZoomFocus(focus, profile.FovInTime, profile.FovOutTime);
    }

    // 지점으로 빨려드는 연출: 프로필의 나머지 연출(흔들림·후처리 등)을 내고, 카메라를 point 쪽으로 서서히 당기며 툭툭 끌어당긴다
    public static void PlaySuction(GameFeelProfile profile, Vector3 point, Unity.Cinemachine.CinemachineVirtualCameraBase camera, float scale = 1f)
    {
        PlayCore(null, profile, null, scale, null, default);

        GameFeelRunner runner = GameFeelRunner.Instance;

        if (!Enabled || profile == null || runner == null || (profile.SuctionDistance <= 0f && profile.SuctionTug <= 0f))
            return;

        runner.PlaySuction(camera, point, profile.SuctionDistance * scale, profile.SuctionTug * scale, profile.SuctionTugFrequency, profile.SuctionTiming);
    }

    // 지금 카메라가 빨려드는 지점과 당겨진 거리(m). GameFeelCameraExtension이 읽는다
    public static bool TryGetSuction(out Vector3 point, out float offset, Unity.Cinemachine.CinemachineVirtualCameraBase camera = null)
    {
        point = default;
        offset = 0f;
        return GameFeelRunner.Instance != null && GameFeelRunner.Instance.TryGetSuction(out point, out offset, camera);
    }

    // 이어지는 흔들림. 부르는 동안 카메라가 amplitude(도)만큼 계속 떨리고, 부르지 않으면 곧 멈춘다.
    // 차오르는 연출(점점 심해지는 떨림 등)처럼 세기가 계속 바뀌는 흔들림을 매 프레임 세기를 넣어 낸다
    public static void SustainShake(float amplitude)
    {
        if (Enabled && GameFeelRunner.Instance != null)
            GameFeelRunner.Instance.SustainShake(amplitude * Intensity);
    }

    // 지금 이어지는 흔들림 세기(도). GameFeelCameraExtension이 읽는다
    public static float SustainedShake => GameFeelRunner.Instance != null ? GameFeelRunner.Instance.SustainedShake : 0f;

    // 지금 카메라가 향해야 할 줌 초점과 세기(0~1). GameFeelCameraExtension이 읽는다
    public static bool TryGetZoomFocus(out Vector3 focus, out float weight)
    {
        focus = default;
        weight = 0f;
        return GameFeelRunner.Instance != null && GameFeelRunner.Instance.TryGetZoomFocus(out focus, out weight);
    }

    private static void PlayCore(IFeelSource source, GameFeelProfile profile, Vector3? shakeDirection, float scale, Vector3? point, FeelTarget target)
    {
        GameFeelRunner runner = GameFeelRunner.Instance;

        if (!Enabled || profile == null || runner == null)
            return;

        float shake = Intensity * scale;

        if (profile.CancelTimeOnPlay)
            runner.CancelTimeBelow(profile.TimePriority);

        runner.PlayTime(profile.TimeScale, profile.TimeDuration, profile.TimeBlendOut, profile.TimePriority);

        runner.PlayShake(
            shakeDirection ?? profile.ShakeDirection,
            profile.ShakeForce * shake,
            profile.ShakeDuration,
            profile.ShakeShape);

        if (profile.CancelFovOnPlay)
            runner.FadeFovPunches(profile.CancelBlendOut);

        runner.PlayFov(profile.FovOffset * shake, profile.FovInTime, profile.FovOutTime);

        // 줌 펄스: 확대하는 동안 시간을 늦추고 모션 블러를 남긴다
        if (profile.ZoomPulse && profile.FovOffset * shake < 0f)
            runner.PlayZoomPulse(profile.FovInTime, profile.ZoomPulseTimeScale, profile.ZoomPulseBlur, profile.ZoomPulseBlurLinger, profile.TimePriority);

        runner.PlaySound(profile.Sound, profile.SoundVolume, profile.SoundPitchRandom, profile.SoundPitch);
        runner.PlayRepeats(profile, shakeDirection ?? profile.ShakeDirection, shake);

        // 이전에 켜진 연출(차징 VFX 등)을 먼저 끄고 이번 연출을 낸다 (이번 연출은 끄지 않는다)
        if (profile.CancelVisualsOnPlay && source != null)
            runner.CancelVisuals(source.FeelAnchor, profile.CancelBlendOut, skipSticky: true);

        runner.PlayVisual(profile.Visual, ResolveHold(profile), new FeelAnchors(source?.FeelAnchor, point, source?.FeelMaterials, target), shake);
    }

    // 눈에 보이는 연출의 유지 시간(초). 시간 연출에 맞추는 설정이고 시간 연출이 있으면 그 길이에서 커지는/돌아오는 시간을 뺀 만큼이다
    private static float ResolveHold(GameFeelProfile profile)
    {
        FeelVisualSettings visual = profile.Visual;

        if (visual.FollowTime && profile.TimeDuration > 0f)
            return Mathf.Max(0f, profile.TimeDuration - visual.In - visual.Out);

        return visual.Hold;
    }

    // 캐릭터가 내는 연출. 조작 중인 본체(IsControlled)일 때만 나간다. source가 null이면 막지 않는다
    // point는 맞은 지점 같은 월드 위치 (캐릭터 기준 VFX가 이 지점에 생긴다). 없으면 캐릭터의 연출 기준 위치(FeelAnchor)에 생긴다
    // target은 타겟 기준(FeelVfx의 기준 = Target) VFX가 쓸 기준 (스킬의 타겟, 타겟이 없으면 지점). 비워 두면 타겟 기준 VFX는 만들지 않는다
    public static void Play(IFeelSource source, GameFeelProfile profile, Vector3? shakeDirection = null, float scale = 1f, Vector3? point = null, FeelTarget target = default)
    {
        if (source != null && !source.IsControlled)
            return;

        PlayCore(source, profile, shakeDirection, scale, point, target);
    }

    // 풀어 줄 때까지 유지되는 눈에 보이는 연출 (스킬 슬로우와 함께 켜 두는 후처리 등). 돌려준 번호를 ReleaseVisual에 넘긴다. 0이면 켜지지 않은 것
    // sticky가 true면 다른 프로필의 "이전 연출 끄기"로는 꺼지지 않는다 (스킬 분위기 톤처럼 스킬이 끝날 때까지 유지할 연출)
    public static int HoldVisual(IFeelSource source, GameFeelProfile profile, FeelTarget target = default, bool sticky = false)
    {
        GameFeelRunner runner = GameFeelRunner.Instance;

        if (!Enabled || profile == null || runner == null || (source != null && !source.IsControlled))
            return 0;

        return runner.HoldVisual(profile.Visual, new FeelAnchors(source?.FeelAnchor, null, source?.FeelMaterials, target), Intensity, sticky);
    }

    // HoldVisual로 켠 연출을 푼다. 프로필의 돌아오는 시간 동안 서서히 사라진다
    public static void ReleaseVisual(int id)
    {
        if (GameFeelRunner.Instance != null)
            GameFeelRunner.Instance.ReleaseVisual(id);
    }

    // source가 낸 눈에 보이는 연출(후처리, 셰이더, 머티리얼, 유지형 VFX)을 모두 blendOut초 안에 끝낸다. 캐릭터가 교체돼 빠질 때 쓴다.
    // 이미 끝난 연출이나 다른 캐릭터가 낸 연출은 건드리지 않는다. source가 본체가 아니어도 동작한다 (그래서 호출해야 하는 때가 바로 그때다)
    public static void CancelVisuals(IFeelSource source, float blendOut = SourceLostBlendOut)
    {
        if (source != null && GameFeelRunner.Instance != null)
            GameFeelRunner.Instance.CancelVisuals(source.FeelAnchor, blendOut);
    }

    // 지정한 대상(적 등)의 머티리얼 연출만 낸다 (피격 플래시 등). 프로필 Visual의 머티리얼 펄스만 쓰고 나머지는 쓰지 않는다
    public static void PlayOnTarget(FeelMaterialTarget target, GameFeelProfile profile, float scale = 1f)
    {
        GameFeelRunner runner = GameFeelRunner.Instance;

        if (!Enabled || profile == null || target == null || runner == null)
            return;

        runner.PlayVisualOnTarget(profile.Visual, ResolveHold(profile), target, Intensity * scale);
    }

    // 캐릭터가 거는 시간 배율. 본체가 아니면 걸지 않고 0을 돌려준다
    public static int HoldTime(IFeelSource source, float scale, int priority)
    {
        if (source != null && !source.IsControlled)
            return 0;

        return HoldTime(scale, priority);
    }

    // 풀어 줄 때까지 유지되는 시간 배율 (스킬 슬로우). 돌려준 번호를 ReleaseTime에 넘긴다. 0이면 걸리지 않은 것
    public static int HoldTime(float scale, int priority)
    {
        GameFeelRunner runner = GameFeelRunner.Instance;

        return Enabled && runner != null ? runner.HoldTime(scale, priority) : 0;
    }

    // HoldTime으로 건 배율을 푼다. blendOut초(실제 시간) 동안 서서히 1로 돌아온다
    public static void ReleaseTime(int id, float blendOut)
    {
        if (GameFeelRunner.Instance != null)
            GameFeelRunner.Instance.ReleaseTime(id, blendOut);
    }

    // 캐릭터가 교체될 때 쓴다: 월드 시간 배율(슬로우, 히트스톱, 유지형 포함), FOV 펀치, 반복 흔들림, 진행 중인 카메라 흔들림을 즉시 끝낸다.
    // 눈에 보이는 연출(후처리, VFX)은 건드리지 않는다 (빠지는 캐릭터 것은 CancelVisuals가 따로 끈다)
    public static void CancelWorldEffects()
    {
        if (GameFeelRunner.Instance != null)
            GameFeelRunner.Instance.CancelWorldEffects();
    }

    // 진행 중인 연출을 모두 끝낸다
    public static void StopAll()
    {
        if (GameFeelRunner.Instance != null)
            GameFeelRunner.Instance.StopAll();
    }
}
