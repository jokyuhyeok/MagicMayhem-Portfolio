using System;
using UnityEngine;
using UnityEngine.Serialization;

// "조각의 몇 % 지점에서 카메라 샷을 바꿀지" 한 줄
// 스킬 조각의 CameraShots에 여러 개 둘 수 있다 (예: 대쉬 시작에 Orbit, 끝날 무렵 Face)
// 샷 값은 A와 같은 형식(SkillShot)이다. 첫 샷이 나오는 순간 스킬 카메라가 켜지고, 스킬이 끝나면 평소 카메라로 돌아간다
// 시점은 클립 전체 길이 기준 0~1. 조각의 ClipStart 이하면 조각이 시작되자마자 바뀐다
// (B 전용) FastStart: 넘어가기를 빠르게 출발 / FromCastPosition: 시전한 순간 B 자리 기준
//          UseBlendCurve / BlendCurve: 넘어가는 빠르기를 곡선으로 (첫 샷이어도 지금 화면에서 출발)
[Serializable]
public class PlayerBCameraShotCue
{
    [FormerlySerializedAs("Time")]
    [Tooltip("바꿀 시점 (클립 전체 길이 기준 0~1)")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("이 시점부터 찍을 샷 (A와 같은 형식). 방식(Face/Orbit/Shoulder)별 값의 뜻은 각 칸 설명을 본다")]
    public SkillShot CameraShot = new SkillShot();

    [Tooltip("켜면 넘어가기를 가장 빠르게 출발해서 도착할수록 느려진다 (Ease-Out). 끄면 천천히 출발해 중간이 가장 빠르고 천천히 도착한다 (A와 같음)")]
    public bool FastStart = false;

    [Tooltip("켜면 B의 지금 자리 대신 시전한 순간 B가 서 있던 자리를 기준으로 찍는다 → B가 순간이동해도 카메라는 시전 순간 배치 기준의 정해진 궤도로만 움직인다 (E)")]
    public bool FromCastPosition = false;

    [Tooltip("켜면 넘어가는 빠르기를 아래 Blend Curve로 정한다 (BlendTime 동안). 스킬의 첫 샷이어도 지금 화면 자리에서 출발한다 (끄면 첫 샷은 시네머신이 0.4초로 섞는다)")]
    public bool UseBlendCurve = false;

    [Tooltip("넘어가는 빠르기. 가로 = 시간(0~1), 세로 = 옮겨 간 정도(0~1). 기본: 천천히 출발 → 가속 → 부드럽게 멈춤")]
    public AnimationCurve BlendCurve = CreateSlowStartCurve();

    // 천천히 출발해 가속하다 끝에서 부드럽게 멈추는 곡선 (60% 시간에 45%만 감)
    private static AnimationCurve CreateSlowStartCurve()
    {
        return new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.6f, 0.45f, 1.6f, 1.6f), new Keyframe(1f, 1f, 0f, 0f));
    }
}
