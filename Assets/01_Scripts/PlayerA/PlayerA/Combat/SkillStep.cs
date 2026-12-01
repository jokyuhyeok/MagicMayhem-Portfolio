using System;
using UnityEngine;

// 스킬 중 이동을 누가 만드는지
public enum SkillMovement
{
    RootMotion, // 애니메이션 루트모션이 움직인다
    Stationary  // 제자리 (이동 없음)
}

// 스킬의 한 단계. PlayerASkillData(ScriptableObject) 안에 배열로 들어가고, 위에서부터 순서대로 자동 재생된다
[Serializable]
public class SkillStep
{
    [Label("단계 ID", "이 단계의 고유 이름 (예: Jab, Air, Finale). 증강과 반복 구간이 단계 번호 대신 이 이름으로 단계를 찾으면, 단계를 넣거나 빼도 어긋나지 않는다. 비워 두면 번호로만 찾는다. 한 스킬 안에서 겹치면 안 된다")]
    public string Id = "";

    // Animator의 상태 이름 (CrossFade로 직접 재생한다)
    public string StateName = "Skill1";
    // 애니메이션의 몇 % 지점에서 이 단계를 끝내고 다음 단계로 넘어갈지. 길이(초)는 애니메이션이 알려 준다
    [Range(0.05f, 1f)] public float EndNormalizedTime = 1f;
    [Min(0f)] public float CrossFade = 0.05f;

    [Label("시작 지점", "애니메이션의 몇 % 지점부터 재생을 시작할지. 0이면 처음부터. 앞부분을 컷신 영상이 대신 보여 줄 때 영상이 끝난 포즈부터 이어 가는 데 쓴다. 끝 지점보다 0.05 이상 앞이어야 한다")]
    [Range(0f, 0.95f)] public float StartNormalizedTime = 0f;

    [Label("재생 속도", "이 단계의 애니메이션 재생 속도 배율. 1이 원래 속도, 1보다 작으면 느려진다 (컷신 연출용). 반복 구간 가속과 곱해진다")]
    [Min(0.1f)] public float Speed = 1f;

    [Label("이동 방식", "RootMotion이면 클립의 루트모션으로 움직이고, Stationary면 제자리에 있는다")]
    public SkillMovement Movement = SkillMovement.RootMotion;

    [Label("최고점에서 멈춤", "체크하면 이 단계에서 솟구쳐 올라가다 최고점(위로 가는 속도가 0이 되는 순간)에서 공중에 멈춘다. 이 단계 안에서만 적용된다. 이어서 멈춰 있으려면 다음 단계의 중력 적용도 꺼야 한다. 중력 적용이 켜져 있어야 한다")]
    public bool HoldAtApex = false;

    [Label("몸 회전", "체크하면 이 단계가 시작될 때 스킬 방향(시전 순간에 정한 방향)으로 몸을 돌린다")]
    public bool RotateBody = true;

    [Label("중력 적용", "끄면 이 단계 동안 공중에 멈춰 있는다 (수직 속도를 묶는다)")]
    public bool ApplyGravity = true;

    [Label("이동 입력으로 끊기 시작(0~1)", "0이면 쓰지 않는다 (끝까지 재생). 0보다 크면 이 단계의 이 비율을 지난 뒤부터 이동 입력이 있을 때 스킬을 바로 끝내고 이동으로 이어 가고, " +
        "공격/대시 입력도 스킬을 끊고 들어올 수 있다. 스킬 마지막 단계의 마무리 모션(미끄러지는 롤 등)에만 쓴다. 중간 단계에 쓰면 남은 단계가 건너뛰어진다")]
    [Range(0f, 1f)] public float MoveCancelStart = 0f;

    [Label("게임필 큐", "이 단계의 몇 % 지점에서 어떤 연출을 낼지 (히트스톱, 카메라 흔들림 등). 비워 두면 연출 없음")]
    public FeelCue[] Cues;

    [Label("스킬 효과", "이 단계의 몇 % 지점에서 어떤 효과를 낼지 (공중으로 띄우기, 순간이동, 타겟 바라보기 등). 비워 두면 없음")]
    public SkillEffectCue[] Effects;

    [Label("OnFire 탄 프리팹", "이 단계에서 클립의 OnFire 이벤트로 쏘는 총알을 이 프리팹으로 바꾼다 (PlayerAProjectile이 붙은 프리팹). 비워 두면 PlayerAFire의 기본 총알을 쓴다")]
    public PlayerAProjectile BulletPrefab;

}
