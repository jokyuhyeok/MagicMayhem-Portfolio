using System;
using UnityEngine;

// 콤보의 한 타. PlayerAComboData(ScriptableObject) 안에 배열로 들어간다
[Serializable]
public class AttackStep
{
    // Animator의 상태 이름 (CrossFade로 직접 재생한다)
    public string StateName = "Attack1";
    // 애니메이션의 몇 % 지점에서 이 타를 끝낼지. 길이(초)는 애니메이션이 알려 주므로 입력하지 않는다
    [Range(0.05f, 1f)] public float EndNormalizedTime = 1f;
    // 끝나기까지의 시간 중 이 비율(0~1) 이후부터 다음 타로 이어진다 (선입력은 그때까지 저장)
    [Range(0f, 1f)] public float NextInputStart = 0.5f;
    // 끝나기까지의 시간 중 이 비율(0~1) 이후부터는 이동 입력(WASD)이 공격을 끊고 바로 이동한다.
    // 다음 타 입력이 저장되어 있으면 이동보다 콤보가 우선한다
    [Range(0f, 1f)] public float MoveCancelStart = 0.8f;
    // 콤보의 마지막 타에서만 쓴다. 끝나기까지의 시간 중 이 비율(0~1) 이후부터 처음 타로 돌아갈 수 있다.
    // 1이면 끝까지 기다린 뒤에 돌아가고, 낮출수록 한 바퀴가 끝나고 다시 시작할 때의 공백이 줄어든다
    [Range(0f, 1f)] public float LoopStart = 1f;
    [Min(0f)] public float CrossFade = 0.05f;
    // 몸이 보는 방향을 총알 방향에서 이만큼(도, +는 오른쪽) 돌려서 맞춘다. 클립이 뒤돌거나 비스듬한 자세로 쏘는 타에 쓴다
    // (예: attack_melee02는 쏘는 프레임에 모델이 180도 반대). 0이면 총알 방향 그대로
    [Range(-180f, 180f)] public float FacingOffset = 0f;
    // 이 타가 시작될 때 한 번 앞으로 밀려나게 할지 (속도감용). 체크하면 아래 방향과 힘이 나타난다
    [Label("추가 이동(AddForce) 사용", "체크하면 이 타가 시작되는 순간 한 번 지정한 방향으로 밀려난다")]
    public bool UseAddForce = false;
    // 공격 방향 기준 (X = 오른쪽, Y = 앞). (0, 1)이면 정면. 위아래는 쓰지 않는다
    [Label("추가 이동 방향", "공격 방향 기준: X = 오른쪽, Y = 앞. (0, 1)이면 정면으로 나간다. 위아래는 쓰지 않는다", ShowIf = nameof(UseAddForce))]
    public Vector2 AddForceDirection = new Vector2(0f, 1f);
    [Label("추가 이동 힘", "시작 속도(m/s). 이동 거리는 대략 힘 / 감속값(스탯의 '공격 추가 이동 감속')", ShowIf = nameof(UseAddForce))]
    public float AddForceStrength = 8f;
    [Label("추가 이동 곡선 각도(도)", "0이면 직선. 멈출 때까지 이 각도만큼 휘어서 간다. +는 오른쪽, -는 왼쪽으로 말린다 (타겟이 정면일 때 오른쪽으로 가며 타겟 쪽으로 말리려면 -, 왼쪽으로 가며 말리려면 +)", ShowIf = nameof(UseAddForce))]
    public float AddForceCurveAngle = 0f;
    [Label("타겟 주위를 돌며 이동", "체크하면 락온 중이고 옆으로 미는 방향(X가 Y보다 큼)일 때 타겟과의 거리를 유지하며 호를 그리고 간다. 이때 곡선 각도는 쓰지 않는다. 락온이 없으면 곡선 각도대로 간다", ShowIf = nameof(UseAddForce))]
    public bool AddForceOrbitTarget = false;
    // 공중 콤보에서만 쓴다. 꺼져 있으면 이 타 동안 공중에 멈춰 있고(호버), 켜져 있으면 중력을 받아 계속 떨어진다
    public bool ApplyGravity = false;
    // 이 타의 진행도(0~1)에 맞춰 내는 게임필(히트스톱, 카메라 흔들림 등). 비워 두면 연출 없음
    [Label("게임필 큐", "이 타의 몇 % 지점에서 어떤 연출을 낼지")]
    public FeelCue[] Cues;
}
