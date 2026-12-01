using System;
using UnityEngine;

// 칼 판정 구간 하나 = 한 번 베기
// 한 조각에서 여러 번 베면 구간을 여러 개 둔다. 구간마다 새로 휘두르는 것이라 같은 적도 구간마다 한 번씩 맞는다
// 비율 값은 클립 전체 길이 기준 0~1이다
[Serializable]
public class PlayerBHitWindow
{
    [Tooltip("판정이 켜지는 지점")]
    [Range(0f, 1f)] public float Start = 0.2f;

    [Tooltip("판정이 꺼지는 지점")]
    [Range(0f, 1f)] public float End = 0.35f;

    [Tooltip("이 구간에 맞았을 때 피해량 (임시값)")]
    [Min(0f)] public float Damage = 10f;

    [Tooltip("이 구간에 맞은 적마다 쌓을 불. 일반 공격은 한 타의 합이 10, 스킬은 스킬 하나의 합이 30이 되게 구간 수로 나눈다 (기획서)")]
    [Min(0f)] public float ElementAmount = 10f;

    [Tooltip("이 구간에서 처음 맞혔을 때 낼 타격 연출 (히트스톱, 흔들림). 적을 여럿 베도 한 번만 난다. 비우면 연출 없음")]
    public GameFeelProfile HitFeel;

    [Tooltip("이 구간에 맞은 적마다 맞은 자리에 낼 이펙트 (불꽃 타격 등). 비우면 없음")]
    public GameObject HitEffect;

    [Tooltip("타격 이펙트 크기 배율")]
    [Min(0.01f)] public float HitEffectScale = 1f;

    [Tooltip("이 구간이 시작될 때(휘두르는 순간) 낼 소리. AudioManager 사용자 정의 탭의 이름. 비우면 소리 없음")]
    public string SwingSound;

    [Tooltip("맞은 적만 이 시간(초) 동안 애니메이션을 멈춘다 (B와 세상은 계속 움직인다). 0이면 안 멈춘다. HitFeel의 시간 멈춤과 같이 쓰지 않는다")]
    [Min(0f)] public float TargetFreeze = 0f;

    // 아래 4칸은 조각의 HitShape가 Sector일 때만 쓴다 (B 몸 중심 기준 부채꼴)
    [Tooltip("Sector: 반경(m, 수평 거리)")]
    [Min(0.1f)] public float SectorRange = 2.4f;

    [Tooltip("Sector: 전체 각도(도). 120 = 정면 좌우 60도씩, 360 = 원")]
    [Range(1f, 360f)] public float SectorAngle = 120f;

    [Tooltip("Sector: 부채꼴 방향을 정면에서 좌우로 돌리기(도). + = 오른쪽, - = 왼쪽 (옆으로 휘두르는 베기)")]
    [Range(-180f, 180f)] public float SectorYawOffset = 0f;

    [Tooltip("Sector: 몸 중심에서 위아래로 맞는 높이(m)")]
    [Min(0.1f)] public float SectorHeight = 1.5f;
}
