using System;
using UnityEngine;

// 돌진 조각의 "지나간 길" 연출과 후속 피해 (Q)
// 1. 돌진하는 동안 지나온 자리를 따라 Effects를 남긴다 (PlayerBSkillPathEffects. At 시점에 마저 채우고 끝낸다)
// 2. At 시점(돌진이 끝난 순간)부터 Interval마다 FollowUpCount번, 그 길 위의 적에게 다시 피해 + 끊기는 연출(HitFeel)
// 후속 피해는 조각이 진행되는 동안만 나간다 → 돌진 조각의 HoldTime(끝 자세 유지)을 후속 피해가 끝날 만큼 둔다
[Serializable]
public class PlayerBPathCue
{
    [Tooltip("켜면 이 조각이 지나간 길에 이펙트와 후속 피해를 낸다")]
    public bool Enabled = false;

    [Tooltip("길 이펙트를 끝내고 후속 피해를 세기 시작할 시점 (클립 전체 길이 기준 0~1). 돌진이 끝나는 순간")]
    [Range(0f, 1f)] public float At = 0.3f;

    [Tooltip("돌진하며 지나온 자리를 따라 남길 이펙트들 (선, 바닥 번개 등). 비우면 없음")]
    public PlayerBPathEffect[] Effects;

    [Tooltip("후속 피해 횟수")]
    [Min(0)] public int FollowUpCount = 3;

    [Tooltip("돌진이 끝난 뒤 첫 후속 피해까지 시간(초)")]
    [Min(0f)] public float FirstDelay = 0.1f;

    [Tooltip("후속 피해 사이 간격(초)")]
    [Min(0.02f)] public float Interval = 0.12f;

    [Tooltip("길 위 적을 찾는 굵기(반지름, m)")]
    [Min(0.1f)] public float Radius = 1.5f;

    [Tooltip("후속 피해 한 번의 피해량 (임시값)")]
    [Min(0f)] public float Damage = 5f;

    [Tooltip("후속 피해 한 번에 쌓을 불 (돌진 + 후속의 합이 대시 한 번 10)")]
    [Min(0f)] public float ElementAmount = 2f;

    [Tooltip("후속 피해마다 낼 연출 (짧은 히트스톱으로 탁탁 끊기는 느낌). 비우면 없음")]
    public GameFeelProfile HitFeel;
}
