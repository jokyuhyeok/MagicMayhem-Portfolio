using System;
using UnityEngine;
using UnityEngine.Video;

// 컷씬 스킬 데이터 (R 궁극기): 영상을 화면 가득 틀고, 그동안 게임 시간을 멈춘다
// 영상이 도는 동안 정한 시점에 B 앞쪽 부채꼴 안의 적 모두에게 조건 없이 피해를 준다 (벽도 막지 않는다)
// B는 시전할 때 타겟(중심점) 쪽을 보므로, 부채꼴도 타겟 쪽을 향한다
// 영상이 비어 있으면 PlaceholderTime초 동안 검은 화면으로 대신한다 (영상이 오기 전 시험용)
[Serializable]
public class PlayerBSkillCutsceneData
{
    [Tooltip("켜면 스킬을 쓰자마자 컷씬을 틀고, 끝난 뒤 조각(마무리 모션)을 재생한다")]
    public bool Use = false;

    [Tooltip("틀 영상. 비우면 검은 화면으로 대신한다")]
    public VideoClip Video;

    [Tooltip("영상이 없을 때 검은 화면을 보여 줄 시간(초)")]
    [Min(0.1f)] public float PlaceholderTime = 2f;

    [Tooltip("영상 끝에서 잘라 낼 시간(초). 영상 끝에 멈춘 장면이 있으면 그만큼 일찍 섬광·피해로 넘어간다. 0이면 끝까지 튼다")]
    [Min(0f)] public float EndTrim = 0f;

    [Header("End Camera")]
    [Tooltip("켜면 영상이 화면을 덮는 순간 카메라를 B 기준 고정 자리로 옮겨 둔다 (영상 끝부분과 겹칠 때 인물이 같은 자리에 오게). 영상이 다 사라지면 평소 카메라로 돌아간다")]
    public bool UseEndCamera = true;

    [Tooltip("영상이 화면을 덮는 순간 B를 타겟에서 이 거리(m)에 두고 타겟을 보게 한다 → 끝 구도에서 적이 늘 같은 화면 자리에 온다. 0이면 B를 옮기지 않는다")]
    [Min(0f)] public float EndTargetDistance = 0f;

    [Tooltip("카메라 자리 (B 기준점 = 몸 가운데, 발에서 약 1m 위. m 단위, x = 오른쪽, y = 위, z = 앞. 음수 z = 등 뒤)")]
    public Vector3 EndCameraOffset = new Vector3(0.3f, 0.2f, -3.5f);

    [Tooltip("카메라가 보는 점 (B 기준점에서 m. x = 오른쪽, y = 위, z = 앞)")]
    public Vector3 EndLookOffset = new Vector3(0f, 0.6f, 4f);

    [Tooltip("카메라 FOV(도)")]
    [Range(20f, 80f)] public float EndFov = 50f;

    [Tooltip("피해 순간부터 고정 구도를 유지하는 시간(초, 실제 시간). 피해 연출(히트스톱·흔들림)이 더 길면 그게 끝날 때까지 유지한다. 그 뒤 평소 카메라로 돌아간다")]
    [Min(0f)] public float EndCameraHold = 1f;

    [Tooltip("영상이 끝나 게임 화면으로 넘어가는 순간의 섬광이 사라지는 시간(초, 실제 시간). 영상과 게임 화면의 차이를 섬광으로 끊고, 넘어오자마자 피해가 들어간다. 0이면 섬광 없이 바로 넘어간다")]
    [Min(0f)] public float FlashTime = 0.15f;

    [Tooltip("섬광 색 (흰색 = 번쩍, 검은색 = 암전)")]
    public Color FlashColor = Color.white;

    [Tooltip("B 앞쪽 부채꼴의 길이(m). 이 거리 안의 적이 맞는다")]
    [Min(0.1f)] public float Range = 30f;

    [Tooltip("B 앞쪽 부채꼴의 전체 각도(도). B 정면이 0도, 60 = 좌우 30도씩")]
    [Range(1f, 360f)] public float Angle = 60f;

    [Tooltip("피해량 (임시값)")]
    [Min(0f)] public float Damage = 100f;

    [Tooltip("맞은 적마다 쌓을 불 (스킬 하나의 합 30)")]
    [Min(0f)] public float ElementAmount = 30f;

    [Tooltip("피해 순간 낼 연출 (흔들림 등). 비우면 없음")]
    public GameFeelProfile HitFeel;

    [Tooltip("맞은 적마다 몸 가운데에 낼 이펙트 (맞은 적을 알아보게). 비우면 없음")]
    public GameObject HitEffect;

    [Tooltip("맞은 적 이펙트 크기 배율")]
    [Min(0.01f)] public float HitEffectScale = 1f;

    [Tooltip("맞은 적 이펙트를 지우는 시간(초)")]
    [Min(0.1f)] public float HitEffectLifetime = 1.5f;

    [Tooltip("영상 속 소리 크기 (0~1). A 컷씬은 1")]
    [Range(0f, 1f)] public float Volume = 0.8f;

    [Tooltip("컷씬이 끝나고 피해가 들어가는 순간 낼 소리 (AudioManager 사용자 정의 탭의 이름). 비우면 없음")]
    public string HitSound;
}
