using System;
using UnityEngine;

// "조각의 몇 % 지점에서 스킬 중심 주변 원 안의 적을 한 번 칠지" 한 줄
// 스킬 조각의 AreaHits에 둔다 (예: 내려꽂는 순간, 원을 다 그린 순간)
// 판정은 폭발과 같다: 원 안의 적을 한 번씩, 벽 뒤의 적은 맞지 않는다 (PlayerBSkillAreaDamage)
// 시점은 클립 전체 길이 기준 0~1. 조각의 ClipStart 이하면 조각이 시작되자마자 친다
[Serializable]
public class PlayerBAreaHitCue
{
    [Tooltip("칠 시점 (클립 전체 길이 기준 0~1)")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("스킬 중심에서 이 반지름(m) 안의 적이 맞는다")]
    [Min(0.1f)] public float Radius = 3.5f;

    [Tooltip("피해량 (임시값)")]
    [Min(0f)] public float Damage = 20f;

    [Tooltip("맞은 적마다 쌓을 불. 스킬 하나의 합이 30이 되게 나눈다 (기획서)")]
    [Min(0f)] public float ElementAmount = 15f;

    [Tooltip("맞힐 때 낼 연출 (흔들림 등). 비우면 없음")]
    public GameFeelProfile HitFeel;

    [Tooltip("칠 때 스킬 중심(타겟)에 낼 이펙트 (빛줄기 등). 비우면 없음")]
    public GameObject Effect;

    [Tooltip("이펙트 방향(도). B가 보는 방향 기준으로 위쪽 축으로 돌린다. 0 = 앞뒤로 관통, 90 = 좌우")]
    public float EffectYaw = 0f;

    [Tooltip("이펙트 높이(m, 바닥 기준). AtTargetBody를 켜면 쓰지 않는다")]
    public float EffectHeight = 1f;

    [Tooltip("켜면 이펙트를 타겟 몸 가운데(조준점)에 낸다 (극한 회피 반격 베기). 끄면 바닥에서 EffectHeight 위")]
    public bool AtTargetBody = false;

    [Tooltip("이펙트 크기 배율")]
    [Min(0.01f)] public float EffectScale = 1f;
}
