using System;
using UnityEngine;

// 스킬 샷 카메라가 찍는 방식
public enum SkillShotMode
{
    Face,       // 플레이어 얼굴을 앞에서 비추며 플레이어 주위를 천천히 돈다
    Orbit,      // 타겟(과 플레이어)을 시선 지점으로 두고 그 주위를 천천히 돈다
    Shoulder    // 플레이어 어깨 뒤에서 앞을 본다. 총구가 코앞에 보인다
}

// 카메라가 어떻게 찍을지 한 줄. CameraShot 이펙트(스킬 단계의 이펙트 큐)가 들고 있다.
// 값의 뜻은 방식(Mode)마다 조금씩 다르다. 각 항목의 설명을 확인한다.
[Serializable]
public class SkillShot
{
    [Tooltip("이 단계의 촬영 방식")]
    public SkillShotMode Mode = SkillShotMode.Orbit;

    [Tooltip("이전 샷에서 이 샷으로 넘어오는 시간(초). 0이면 컷으로 바로 바뀐다. 같은 Orbit 샷끼리 이어질 때는 끊기지 않고 계속 돈다")]
    [Min(0f)] public float BlendTime = 0.35f;

    [Tooltip("Orbit 샷이 Orbit 샷에 이어질 때(회전 각도는 이어서 계속 돈다) 거리, 높이, FOV 같은 구도 값도 BlendTime에 걸쳐 부드럽게 넘어오게 한다. 꺼 두면 구도 값이 바로 바뀐다 (기존 동작)")]
    public bool BlendWhenContinuing = false;

    [Tooltip("Blend When Continuing과 같이 쓴다. Orbit 샷이 Orbit 샷에 이어질 때 회전 각도를 이어서 쓰지 않고 이 샷의 Angle에서 다시 시작한다 (근접 컷이 매번 같은 옆모습 각도로 들어오게 할 때)")]
    public bool ResetAngleWhenContinuing = false;

    [Header("Lens")]
    [Tooltip("샷이 시작될 때 FOV(도)")]
    public float FovStart = 60f;
    [Tooltip("FovTime이 지난 뒤 FOV(도). 작을수록 다가가는 느낌")]
    public float FovEnd = 48f;
    [Tooltip("FOV가 변하는 데 걸리는 시간(초, 실제 시간 기준)")]
    [Min(0f)] public float FovTime = 3f;

    [Header("Placement")]
    [Tooltip("Face/Orbit: 시선 지점에서 카메라까지의 거리(m). Shoulder: 플레이어 어깨에서 뒤로 물러나는 거리(m)")]
    [Min(0.05f)] public float Distance = 9f;
    [Tooltip("Face/Shoulder: 플레이어 발에서 얼굴/어깨까지의 높이(m)")]
    public float PivotHeight = 1.6f;
    [Tooltip("Face/Orbit: 시선 지점보다 카메라를 얼마나 높이 둘지(m). 음수면 올려다본다")]
    public float CameraHeight = 3.5f;
    [Tooltip("Shoulder: 어깨가 플레이어 중심에서 오른쪽으로 떨어진 거리(m). 음수면 왼쪽 어깨")]
    public float SideOffset = 0.45f;
    [Tooltip("Orbit: 시선 지점을 타겟에서 플레이어 쪽으로 얼마나 당길지 (0 = 타겟, 1 = 플레이어)")]
    [Range(0f, 1f)] public float LookBias = 0.25f;
    [Tooltip("Orbit: 플레이어가 공중에서 위아래로 움직일 때 시선 지점이 따라가는 정도 (0 = 무시, 1 = 같은 만큼)")]
    [Range(0f, 1f)] public float VerticalFollow = 0.5f;

    [Header("Motion")]
    [Tooltip("Face: 플레이어 앞에서 옆으로 벌어진 각도(도). Orbit: 플레이어 뒤쪽에서 벌어진 각도(도), 음수 = 오른쪽 옆, 양수 = 왼쪽 옆")]
    public float Angle = -60f;
    [Tooltip("돌아가는 속도(도/초). 부호가 방향이다. 0이면 고정. 느린 회전은 5~20 정도")]
    public float AngleSpeed = 12f;

    [Tooltip("Face/Orbit: 켜면 각도의 기준 방향을 시전 순간에 고정하지 않고 지금 플레이어 -> 타겟 방향으로 매 프레임 잡는다 (플레이어가 타겟 주위를 돌아도 카메라가 항상 플레이어의 정면/뒤 기준으로 돈다). 따라오는 지연은 아래 Turn Smooth Time")]
    public bool FollowTarget = false;

    [Tooltip("Shoulder, Follow Target 켠 Face/Orbit: 플레이어가 타겟 주위를 빠르게 돌 때 카메라가 따라 도는 지연 시간(초). 클수록 부드럽게 돈다. 0이면 매 프레임 바로 따라간다")]
    [Min(0f)] public float TurnSmoothTime = 0f;

    [Header("Placement Motion (샷 도중 구도 변화)")]
    [Tooltip("켜면 샷이 진행되는 동안 거리, 카메라 높이, 시선 높이가 아래 끝 값까지 변한다 (카메라가 뒤로 빠지거나 위로 기울어지는 연출). 꺼 두면 위의 고정 값만 쓴다")]
    public bool UseMotion = false;
    [Tooltip("처음 값에서 끝 값까지 가는 데 걸리는 시간(초, 실제 시간 기준). 끝 값에 닿은 뒤에는 그대로 유지한다")]
    [Min(0.01f)] public float MotionTime = 1f;
    [Tooltip("켜면 움직임이 처음부터 빠르게 시작해서 끝으로 갈수록 느려진다 (수욱 빠지는 느낌). 꺼 두면 천천히 시작해서 중간이 가장 빠르다")]
    public bool FastStart = false;
    [Tooltip("Orbit: 끝 시선 쏠림(0 = 타겟, 1 = 플레이어). 처음 값은 위의 Look Bias. 음수면 쓰지 않고 처음 값을 유지한다")]
    public float LookBiasEnd = -1f;
    [Tooltip("Orbit: 끝 수직 따라감 정도. 처음 값은 위의 Vertical Follow. 음수면 쓰지 않고 처음 값을 유지한다")]
    public float VerticalFollowEnd = -1f;
    [Tooltip("끝 거리(m). 처음 값은 위의 Distance")]
    public float DistanceEnd = 9f;
    [Tooltip("끝 카메라 높이(m). 처음 값은 위의 Camera Height")]
    public float CameraHeightEnd = 3.5f;
    [Tooltip("시선 지점을 위로 올리는 높이(m)의 시작 값. 클수록 카메라가 위를 본다 (총구를 따라 위로 기울어지는 연출)")]
    public float LookHeightStart = 0f;
    [Tooltip("시선 지점을 위로 올리는 높이(m)의 끝 값")]
    public float LookHeightEnd = 0f;

    [Header("Obstacle (장애물)")]
    [Tooltip("켜면 이 샷 동안 카메라가 벽이나 지형에 막혀도 플레이어 쪽으로 당겨 오지 않는다 (궁극기 연출처럼 정해진 구도를 끝까지 유지할 때). 벽을 뚫고 지나갈 수 있으니 구도가 벽 안으로 들어가지 않는 샷에만 쓴다")]
    public bool IgnoreObstacles = false;

    [Header("Shake (잔떨림)")]
    [Tooltip("샷이 유지되는 동안 카메라가 잔잔하게 떨리는 정도(도). 0이면 떨지 않는다. 0.2~0.5 정도가 잔잔하다. 컷신 영상이 멈춰 둔 시간에는 흐르지 않는다")]
    [Min(0f)] public float ShakeStrength = 0f;
    [Tooltip("떨리는 빠르기. 클수록 잔떨림이 빠르다 (20~40 정도)")]
    [Min(0.1f)] public float ShakeSpeed = 28f;

    [Header("Vertical Follow")]
    [Tooltip("Face/Shoulder: 플레이어가 위아래로 빠르게 움직일 때 카메라가 따라가는 지연 시간(초). 클수록 뒤늦게 따라붙는다 (급상승을 아래에서 올려다보며 따라가는 연출). 0이면 바로 따라간다")]
    [Min(0f)] public float VerticalSmoothTime = 0f;
}
