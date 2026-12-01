using System;
using UnityEngine;

// "조각의 몇 % 지점에서 주변 적을 멈출지" 한 줄
// 스킬 조각의 HoldEnemies에 둔다 (E: 납도하는 동안 범위 안 적이 B를 때리지 못하게)
// 스킬 중심(타겟) 주변 원 안의 적이 하던 추적·공격을 끊고 Duration초 멈춘 뒤, AttackDelay초 동안 공격을 시작하지 못한다 (적의 경직과 같다)
// 아직 B를 발견하지 않은 적(대기·경계)과 그로기 중인 적은 그대로 둔다
// 시점은 클립 전체 길이 기준 0~1. 조각의 ClipStart 이하면 조각이 시작되자마자 멈춘다
[Serializable]
public class PlayerBHoldEnemiesCue
{
    [Tooltip("멈출 시점 (클립 전체 길이 기준 0~1)")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("스킬 중심(타겟)에서 이 반지름(m) 안의 적을 멈춘다")]
    [Min(0.1f)] public float Radius = 6f;

    [Tooltip("멈춰 있는 시간(초). 납도 동작 길이에 맞춘다")]
    [Min(0f)] public float Duration = 2f;

    [Tooltip("멈춤이 끝난 뒤에도 이 시간(초) 동안은 공격을 시작하지 않는다")]
    [Min(0f)] public float AttackDelay = 0.5f;
}
