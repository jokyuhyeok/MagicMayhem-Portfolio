using Unity.Cinemachine;
using UnityEngine;

// 한 번의 연출(히트스톱/슬로모, 카메라 흔들림, FOV 펀치)을 담는 ScriptableObject.
// 값이 0인 항목은 그 연출을 쓰지 않는다. 공격 1타, 막타, 대시, 착지처럼 상황마다 따로 만들어 쓴다.
// 만들기: Project 창 우클릭 > Create > GameFeel > Profile
[CreateAssetMenu(fileName = "GameFeelProfile", menuName = "GameFeel/Profile")]
public class GameFeelProfile : ScriptableObject
{
    // ───────── 시간 (히트스톱 / 슬로모) ─────────
    [Header("시간 (히트스톱 / 슬로모)")]
    [Label("지속 시간(초)", "실제 시간 기준. 0이면 시간 연출을 쓰지 않는다")]
    public float TimeDuration = 0f;

    [Label("시간 배율", "0 = 완전 정지(히트스톱), 0.2 = 느리게(슬로모). 1 이상이면 무시")]
    public float TimeScale = 0.1f;

    [Label("복귀 시간(초)", "지속 시간의 마지막 이 시간 동안 배율이 1로 부드럽게 돌아온다")]
    public float TimeBlendOut = 0f;

    [Label("우선순위", "여러 요청이 겹치면 높은 쪽이 이긴다. 같으면 더 느린 쪽이 이긴다")]
    public int TimePriority = 0;

    // ───────── 카메라 흔들림 (Cinemachine Impulse) ─────────
    [Header("카메라 흔들림")]
    [Label("흔들림 세기", "0이면 흔들지 않는다")]
    public float ShakeForce = 0f;

    [Label("흔들림 방향", "월드 기준. 호출할 때 방향을 따로 넘기면 그 방향이 우선한다")]
    public Vector3 ShakeDirection = Vector3.up;

    [Label("흔들림 시간(초)")]
    public float ShakeDuration = 0.2f;

    [Label("흔들림 모양", "Bump = 한 번 튐, Recoil = 밀렸다 돌아옴, Explosion = 폭발, Rumble = 지속 진동")]
    public CinemachineImpulseDefinition.ImpulseShapes ShakeShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;

    // ───────── FOV 펀치 ─────────
    [Header("FOV 펀치")]
    [Label("FOV 변화량(도)", "+는 넓어짐, -는 좁아짐(줌인). 0이면 쓰지 않는다")]
    public float FovOffset = 0f;

    [Label("커지는 시간(초)")]
    public float FovInTime = 0.05f;

    [Label("돌아오는 시간(초)")]
    public float FovOutTime = 0.2f;

    // ───────── 줌 펄스 ─────────
    [Header("줌 펄스")]
    [Label("줌 펄스", "켜면 FOV 펀치로 화면을 확대(FOV 변화량이 -)하는 동안 시간을 느리게 하고 모션 블러를 남긴다. FOV 변화량이 0 이상이면 쓰지 않는다")]
    public bool ZoomPulse = false;

    [Label("확대 중 시간 배율", "확대하는 동안(FOV 커지는 시간)의 시간 배율. 1 이상이면 느려지지 않는다")]
    public float ZoomPulseTimeScale = 0.2f;

    [Label("모션 블러 세기(0~1)", "확대하는 동안 화면에 남는 모션 블러의 세기. 0이면 블러를 쓰지 않는다")]
    public float ZoomPulseBlur = 1f;

    [Label("블러 남는 시간(초)", "확대가 끝난 뒤 블러가 사라지기까지의 실제 시간")]
    public float ZoomPulseBlurLinger = 0.2f;

    // ───────── 빨려듦 (지점으로 당겨지는 카메라) ─────────
    [Header("빨려듦")]
    [Label("당겨지는 거리(m)", "GameFeel.PlaySuction으로 지점을 넘겨 낼 때, 카메라가 그 지점 쪽으로 서서히 당겨지는 거리. 0이면 쓰지 않는다")]
    public float SuctionDistance = 0f;

    [Label("끌어당김 세기(m)", "당겨지는 동안 지점 쪽으로 툭툭 끌려가는 움직임의 크기")]
    public float SuctionTug = 0f;

    [Label("끌어당김 빠르기(회/초)", "1초에 끌려가는 횟수")]
    public float SuctionTugFrequency = 6f;

    [Label("커지는·유지·돌아오는 시간(초)", "x = 당겨지기 시작해 최대가 되는 시간, y = 최대로 유지하는 시간, z = 원래 자리로 돌아오는 시간 (실제 시간)")]
    public Vector3 SuctionTiming = new Vector3(0.3f, 1.3f, 0.4f);

    // ───────── 소리 ─────────
    [Header("소리")]
    [Label("효과음", "연출과 함께 한 번 재생할 소리 (위치 없이 그대로 들린다). 비워 두면 소리 없음")]
    public AudioClip Sound;

    [Label("음량(0~1)")]
    public float SoundVolume = 1f;

    [Label("기본 피치", "효과음의 기본 피치 (1 = 원래 높이). 콤보가 이어질수록 올라가는 타격음처럼 같은 소리를 높낮이만 달리 쓸 때 쓴다")]
    [Range(0.5f, 2f)] public float SoundPitch = 1f;

    [Label("피치 랜덤 폭", "재생할 때마다 피치를 1 ± 이 값만큼 무작위로 흔든다. 0이면 항상 원래 피치로 재생한다")]
    [Range(0f, 0.3f)] public float SoundPitchRandom = 0.05f;

    // ───────── 화면 후처리 / 셰이더 / 월드 VFX / 머티리얼 ─────────
    [Header("눈에 보이는 연출 (후처리, 셰이더, VFX, 머티리얼)")]
    public FeelVisualSettings Visual = new FeelVisualSettings();

    // ───────── 이전 연출 끄기 ─────────
    [Header("이전 연출 끄기")]
    [Label("나올 때 이전 VFX 끄기", "켜면 이 연출이 나오는 순간, 같은 캐릭터가 낸 연출 중 아직 남아 있는 것(차징 VFX 등)을 끈다. 차징이 맞는 순간 꺼지게 할 때 쓴다")]
    public bool CancelVisualsOnPlay = false;

    [Label("끄는 시간(초)", "이전 연출이 줄어들며 사라지는 시간")]
    public float CancelBlendOut = 0.05f;

    [Label("나올 때 낮은 우선순위 슬로우 끄기", "켜면 이 연출이 나오는 순간, 이 연출보다 우선순위가 낮은 슬로우(차징 슬로우 등)를 끈다. 차징 슬로우가 남은 채 히트스톱이 끝나면 다시 느려지는 걸 막는다")]
    public bool CancelTimeOnPlay = false;

    [Label("나올 때 이전 FOV 끄기", "켜면 이 연출이 나오는 순간, 진행 중인 FOV 펀치(차징으로 당겨진 FOV 등)를 위의 끄는 시간 동안 부드럽게 비운다. 당겨진 FOV와 새 FOV 펀치가 겹쳐 서로 상쇄되는 것을 막는다")]
    public bool CancelFovOnPlay = false;

    // ───────── 반복 (팡팡팡 터지는 여운) ─────────
    [Header("반복 (팡팡팡 여운)")]
    [Label("반복 횟수", "처음 한 번 터진 뒤 더 터뜨릴 횟수. 0이면 반복하지 않는다. 반복은 카메라 흔들림과 FOV(와 소리)만 낸다")]
    public int RepeatCount = 0;

    [Label("반복 간격(초)", "실제 시간 기준. 히트스톱 중에도 정상적으로 흐른다")]
    public float RepeatInterval = 0.25f;

    [Label("반복 흔들림 세기", "한 번 터질 때의 카메라 흔들림 세기. 0이면 흔들지 않는다")]
    public float RepeatShakeForce = 0.4f;

    [Label("반복 흔들림 길이(초)", "한 번 터질 때 흔들림이 이어지는 시간. 짧을수록 팡 하고 끊긴다")]
    public float RepeatShakeDuration = 0.12f;

    [Label("반복 FOV 펀치", "한 번 터질 때 FOV가 순간 벌어지는 정도(도). 0이면 쓰지 않는다")]
    public float RepeatFov = 0f;

    [Label("반복 FOV 복귀(초)", "펀치 뒤 FOV가 돌아오는 시간")]
    public float RepeatFovOutTime = 0.12f;

    [Label("반복 세기 감소", "마지막 반복에서 세기가 얼마나 줄어드는지 (0 = 그대로, 1 = 마지막엔 0). 갈수록 잦아드는 느낌. 음수면 갈수록 세진다 (-4 = 마지막엔 첫 번째의 5배)")]
    [Range(-10f, 1f)] public float RepeatDecay = 0.5f;

    [Label("반복 때 소리", "켜면 반복할 때마다 위의 소리 칸을 다시 재생한다")]
    public bool RepeatPlaySound = false;

    private void OnValidate()
    {
        Visual?.Clamp();
        TimeDuration = Mathf.Max(0f, TimeDuration);
        TimeScale = Mathf.Max(0f, TimeScale);
        TimeBlendOut = Mathf.Clamp(TimeBlendOut, 0f, TimeDuration);
        ShakeForce = Mathf.Max(0f, ShakeForce);
        ShakeDuration = Mathf.Max(0.01f, ShakeDuration);
        FovInTime = Mathf.Max(0f, FovInTime);
        FovOutTime = Mathf.Max(0f, FovOutTime);
        SoundVolume = Mathf.Clamp01(SoundVolume);
        SoundPitch = Mathf.Clamp(SoundPitch, 0.5f, 2f);
        CancelBlendOut = Mathf.Max(0f, CancelBlendOut);
        RepeatCount = Mathf.Max(0, RepeatCount);
        RepeatInterval = Mathf.Max(0.02f, RepeatInterval);
        RepeatShakeForce = Mathf.Max(0f, RepeatShakeForce);
        RepeatShakeDuration = Mathf.Max(0.01f, RepeatShakeDuration);
        RepeatFovOutTime = Mathf.Max(0.01f, RepeatFovOutTime);
    }
}
