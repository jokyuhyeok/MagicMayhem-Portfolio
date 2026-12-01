using System;
using UnityEngine;
using UnityEngine.Rendering;

// 게임필 프로필에 붙는 "눈에 보이는" 연출 설정: 화면 후처리(Volume), 화면 셰이더(전역 프로퍼티), 월드 VFX, 머티리얼 프로퍼티.
// 네 가지가 같은 곡선(커지는 시간 -> 유지 -> 돌아오는 시간)을 공유한다. 곡선의 값(0~1)이 각 연출의 세기다.
//   한 번 내는 연출(GameFeel.Play): 유지 시간은 아래 설정을 따르고, "시간 연출에 맞춤"이면 프로필의 시간 연출 길이에 맞춘다.
//   붙들고 있는 연출(스킬 슬로우 등 HoldVisual): 풀어 줄 때까지 유지하고, 풀면 돌아오는 시간 동안 사라진다.
// 시간은 모두 실제 시간(unscaled)이라 슬로우나 히트스톱 중에도 정상적으로 흐른다.
public enum FeelVfxSpace
{
    World,         // 만들어진 자리에 그대로 둔다 (피격 불꽃 등)
    FollowSource   // 기준(캐릭터 또는 타겟)에 붙어 따라다닌다 (오라 등)
}

// VFX를 어느 쪽을 기준으로 만들지
public enum FeelVfxReference
{
    Source,  // 연출을 낸 캐릭터 (기본값)
    Target,  // 연출에 넘겨 준 타겟 (스킬의 타겟 등). 타겟이 없으면 넘겨 준 지점(스킬은 카메라 중앙 지점), 그것도 없으면 만들지 않는다
    LeftMuzzle,  // 연출을 낸 캐릭터의 왼쪽 총구 (OnFire(0)과 같은 총구). 총구를 찾지 못하면 캐릭터 기준으로 대신한다
    RightMuzzle  // 연출을 낸 캐릭터의 오른쪽 총구 (OnFire(1)과 같은 총구)
}

// VFX가 어느 방향을 보게 만들지
public enum FeelVfxOrientation
{
    Reference,       // 기준(캐릭터/타겟)이 바라보는 방향 (기본값)
    AwayFromSource,  // 연출을 낸 캐릭터에서 기준 쪽으로 뻗는 방향 (타겟 기준이면 적의 맞은편, 즉 플레이어 반대쪽으로 나간다)
    TowardSource     // 기준에서 연출을 낸 캐릭터 쪽으로 향하는 방향
}

[Serializable]
public class FeelShaderPulse
{
    [Label("셰이더 전역 프로퍼티", "Shader Graph에서 Exposed를 끈 Float 프로퍼티의 Reference 이름 (예: _GameFeelIntensity). 풀스크린 패스 머티리얼이 이 값을 읽어 세기를 정한다")]
    public string Property = "_GameFeelIntensity";

    [Label("최대값", "곡선이 1일 때의 값. 여러 연출이 같은 프로퍼티를 쓰면 가장 큰 값을 쓴다")]
    public float Peak = 1f;
}

[Serializable]
public class FeelMaterialPulse
{
    [Label("머티리얼 프로퍼티", "대상 캐릭터/적의 머티리얼이 가진 Float 프로퍼티의 Reference 이름 (예: _FlashAmount). FeelMaterialTarget에 연결된 렌더러에 적용된다")]
    public string Property = "_FlashAmount";

    [Label("최대값", "곡선이 1일 때의 값. 끝나면 머티리얼 원래 값으로 돌아간다")]
    public float Peak = 1f;
}

[Serializable]
public class FeelVfx
{
    [Label("VFX 프리팹", "파티클이나 VFX Graph가 붙은 프리팹. 비워 두면 쓰지 않는다")]
    public GameObject Prefab;

    [Label("기준", "LeftMuzzle / RightMuzzle: 연출을 낸 캐릭터의 왼쪽 / 오른쪽 총구(PlayerAFire에 연결된 총구) 기준이다. 총구 섬광이나 총구에 맺히는 차징 이펙트에 쓴다. Source: 연출을 낸 캐릭터 기준. Target: 연출에 넘겨 준 타겟(스킬의 타겟 등) 기준이다. 스킬은 타겟이 없으면 시전 순간 카메라 중앙이 가리킨 지점에 만든다(지점에는 붙을 수 없어 제자리에 두고, 오프셋은 월드 방향 기준이다). 타겟도 지점도 넘기지 않는 연출(대시, 공격 등)에서는 Target 기준 VFX는 만들지 않는다")]
    public FeelVfxReference Reference = FeelVfxReference.Source;

    [Label("위치 방식", "World: 만들어진 자리에 둔다. FollowSource: 기준(캐릭터 또는 타겟)에 붙어 따라간다")]
    public FeelVfxSpace Space = FeelVfxSpace.World;

    [Label("오프셋", "기준점에서의 어긋남. 기준점은 캐릭터 기준이면 맞은 지점(있으면) 또는 캐릭터의 연출 기준 위치(몸 중심), 타겟 기준이면 타겟의 위치(보통 발밑)다. 기준(캐릭터/타겟)이 바라보는 방향 기준이다")]
    public Vector3 Offset = Vector3.zero;

    [Label("바닥에 붙이기", "켜면 기준점에서 아래로 쏜 레이가 처음 닿는 바닥 높이에 VFX를 만든다. 타겟의 위치가 몸 중심이어도 발밑 바닥에서 나온다. 오프셋은 바닥에서부터 잰다. 바닥을 찾지 못하면 기준점 그대로 둔다. 위치 방식이 World일 때만 쓴다")]
    public bool SnapToGround = false;

    [Label("수명(초)", "이 시간 뒤에 지운다. 0이면 연출 곡선이 끝날 때 지운다")]
    public float Lifetime = 2f;

    [Label("이미 흐른 시간(초)", "VFX를 만들자마자 파티클을 이만큼 앞으로 돌려서, 이미 한참 나온 뒤(줄어드는 중)인 모습으로 시작한다. 수명도 이만큼 짧아진다. 컷신 영상이 끝난 순간 이미 이펙트가 퍼져 있다가 사라지는 중이게 할 때 쓴다. 0이면 처음부터")]
    [Min(0f)] public float StartAge = 0f;

    [Label("재생 속도", "파티클 재생 속도 배율. 0.5면 1초짜리 이펙트가 2초에 걸쳐 한 번 천천히 재생된다 (반복해서 다시 터지지 않는다). 1이면 프리팹 그대로. 수명은 재생이 끝나 입자가 사라지는 시간보다 길어야 한다")]
    [Min(0.1f)] public float PlaySpeed = 1f;

    [Label("방향", "Reference: 기준이 바라보는 방향. AwayFromSource: 캐릭터에서 기준 쪽으로 뻗는 방향(타격 VFX가 플레이어 반대쪽으로 나가게). TowardSource: 반대로 캐릭터 쪽. 기본은 수평 방향만 쓰고, 위아래 각도는 아래 '높낮이 반영'을 켜야 쓴다. 기준이 캐릭터 자신이면 방향을 정할 수 없어 Reference로 둔다")]
    public FeelVfxOrientation Orientation = FeelVfxOrientation.Reference;

    [Label("높낮이 반영", "켜면 방향(AwayFromSource / TowardSource)에 위아래 각도도 반영한다. 끄면 수평 방향만 쓴다 (평지 전투용, 기본). 공중에서 아래로 쏘거나 높은 적을 올려칠 때 VFX가 그 방향으로 기울게 하려면 켠다. 타겟 기준이면 타겟의 조준 위치(보통 가슴)를 향하는 각도라 평지에서는 기울지 않는다")]
    public bool IncludePitch = false;

    [Label("추가 회전(도)", "방향을 정한 뒤 위쪽 축으로 더 돌리는 각도. 프리팹이 앞(+Z)이 아닌 쪽으로 뻗도록 만들어졌을 때 맞춘다 (예: 90)")]
    public float YawOffset = 0f;

    [Label("시작 배율", "VFX가 처음 만들어질 때 프리팹 크기에 곱하는 배율. 시작 배율과 끝 배율이 다르면 점점 커지거나 작아진다")]
    public float GrowFrom = 1f;

    [Label("끝 배율", "커지는 시간이 끝났을 때의 배율. 시작 배율과 같으면 크기를 바꾸지 않는다")]
    public float GrowTo = 1f;

    [Label("커지는 시간(초)", "시작 배율에서 끝 배율까지 가는 실제 시간. 0이면 연출이 줄어들기 시작할 때(유지 시간이 끝날 때)까지. 풀어 줄 때까지 유지하는 연출에서 0이면 바로 끝 배율이 된다")]
    public float GrowTime = 0f;

    [Label("카메라 정렬", "켜면 VFX의 축을 매 프레임 카메라 축에 맞춘다 (+X = 화면 오른쪽, +Y = 위, +Z = 화면 안쪽). 번개처럼 방향이 있는 이펙트가 기준(총구 등)의 회전과 상관없이 카메라에 옆으로 길게 보이게 한다")]
    public bool FaceCamera = false;

    [Label("똑바로 세우기", "켜면 VFX가 총구에 붙어 따라다니되 회전은 따라가지 않고 월드 위쪽으로 똑바로 선다. 총을 기울여 들어도 레이저가 하늘로 곧게 뻗게 할 때 쓴다. 위치 방식이 FollowSource일 때 의미가 있다")]
    public bool KeepUpright = false;

    [Label("카메라 기준 기울기(도)", "카메라 정렬을 켰을 때 화면 안쪽 축으로 더 돌리는 각도. 0이면 번개가 화면 가로로, 양수면 반시계 방향으로 기운다")]
    public float CameraRoll = 0f;
}

[Serializable]
public class FeelVisualSettings
{
    [Header("곡선 (실제 시간)")]
    [Label("커지는 시간(초)", "0에서 최대 세기까지")]
    public float In = 0.05f;

    [Label("시간 연출에 맞춤", "켜면 한 번 내는 연출의 유지 시간을 프로필의 시간(히트스톱/슬로모) 지속 시간에 맞춘다. 시간 연출이 없으면 아래 유지 시간을 쓴다")]
    public bool FollowTime = true;

    [Label("유지 시간(초)", "최대 세기를 유지하는 시간 (붙들고 있는 연출에서는 쓰지 않는다: 풀 때까지 유지)")]
    public float Hold = 0.1f;

    [Label("돌아오는 시간(초)", "최대 세기에서 0까지")]
    public float Out = 0.2f;

    [Header("화면 후처리 (URP Volume)")]
    [Label("후처리 프로필", "Vignette, Chromatic Aberration 등 URP 오버라이드를 켠 Volume Profile. 연출 동안 전역 Volume의 weight가 곡선을 따라 오르내린다. 카메라의 Post Processing이 켜져 있어야 한다")]
    public VolumeProfile PostVolume;

    [Label("후처리 우선순위", "다른 Volume과 겹칠 때 높은 쪽이 이긴다")]
    public float PostPriority = 100f;

    [Label("후처리 최대 weight", "곡선이 1일 때의 Volume weight (0~1)")]
    public float PostWeight = 1f;

    [Header("씬 안개 (RenderSettings Fog)")]
    [Label("안개 밀도", "0이면 쓰지 않는다. 연출 동안 씬 Fog를 켜고(Exponential Squared) 곡선에 맞춰 이 밀도까지 올린다. 끝나면 씬의 원래 Fog 설정으로 돌아간다. 0.01~0.03 정도가 은은하다")]
    public float FogDensity = 0f;

    [Label("안개 색", "연출 동안의 안개 색. 곡선이 올라가는 동안 원래 Fog 색에서 이 색으로 섞인다")]
    public Color FogColor = new Color(0.22f, 0.16f, 0.32f, 1f);

    [Header("화면 셰이더 (전역 프로퍼티)")]
    [Label("셰이더 펄스", "풀스크린 패스 등이 읽는 전역 Float 프로퍼티를 곡선에 맞춰 바꾼다")]
    public FeelShaderPulse[] ShaderPulses;

    [Label("화면 중심 전달", "켜면 전역 Vector 프로퍼티 _GameFeelCenter(xy = 화면 0~1 좌표)에 연출을 낸 캐릭터의 화면 위치를 넣는다. 시작할 때와 줄어들기 시작할 때 두 번만 갱신한다. 캐릭터 중심으로 퍼지는 원형 연출에 쓴다")]
    public bool ScreenCenter;

    [Header("월드 VFX")]
    [Label("VFX", "연출이 시작될 때 만든다")]
    public FeelVfx[] Vfx;

    [Header("머티리얼 (캐릭터/적)")]
    [Label("머티리얼 펄스", "연출을 낸 캐릭터(또는 GameFeel.PlayOnTarget으로 지정한 대상)의 머티리얼 프로퍼티를 곡선에 맞춰 바꾼다")]
    public FeelMaterialPulse[] MaterialPulses;

    public bool HasAny =>
        PostVolume != null
        || FogDensity > 0f
        || (ShaderPulses != null && ShaderPulses.Length > 0)
        || (Vfx != null && Vfx.Length > 0)
        || (MaterialPulses != null && MaterialPulses.Length > 0);

    public bool HasMaterialPulses => MaterialPulses != null && MaterialPulses.Length > 0;

    public void Clamp()
    {
        In = Mathf.Max(0f, In);
        Hold = Mathf.Max(0f, Hold);
        Out = Mathf.Max(0f, Out);
        PostWeight = Mathf.Clamp01(PostWeight);
        FogDensity = Mathf.Max(0f, FogDensity);
    }
}
