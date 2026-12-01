using System;
using UnityEngine;

// 스킬 강화 노드 (스킬창의 왼쪽 / 오른쪽, 둘 중 하나만 고른다)
// 스킬 데이터에 왼쪽·오른쪽 효과를 하나씩 적어 두고, 스킬 컴포넌트가 고른 쪽만 적용한다 (PlayerBSkill.SetEnhance)
// 효과는 배율·덮어쓰기라 강화가 없을 때는 1 / -1 그대로 둔다
// 강화 스킬 데이터(EnhancedSkill)를 넣으면 시전할 때 그 데이터로 바꿔 재생한다 (강화 이펙트·모션은 그 데이터에서 따로 만든다)
public enum PlayerBSkillEnhanceSide
{
    None,  // 강화 안 함
    Left,  // 왼쪽 노드
    Right  // 오른쪽 노드
}

[Serializable]
public class PlayerBSkillEnhance
{
    [Tooltip("쿨타임(충전형이면 1개 충전 시간) 배율. 0.7 = 30% 감소, 1 = 그대로")]
    [Min(0.05f)] public float CooldownScale = 1f;

    [Tooltip("이 스킬의 모든 피해 배율 (판정 구간, 범위 타격, 폭발). 1.3 = 30% 증가, 1 = 그대로")]
    [Min(0f)] public float DamageScale = 1f;

    [Tooltip("폭발이 쌓는 불을 이 값으로 바꾼다. 100 = 맞는 즉시 폭발 준비 상태. -1 = 그대로")]
    public float ExplosionElementAmount = -1f;

    [Tooltip("강화했을 때 대신 쓸 스킬 데이터 (모션·이펙트·검기·판정을 통째로 바꾼다). 비우면 원래 데이터 그대로\n" +
             "쿨타임·충전·피해 배율·폭발 불은 원래 데이터의 강화 칸 값을 쓴다. 콤보 묶음 구성(Combo Sizes)은 원래 데이터와 같게 맞출 것")]
    public PlayerBSkillData EnhancedSkill;
}
