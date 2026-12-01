using System;
using UnityEngine;

// "조각의 몇 % 지점에서 타겟 주변 어디로 순간이동할지" 한 줄
// 스킬 조각의 Blinks에 둔다 (Movement = Blink 조각만 쓴다. E: 돌진 베기마다 자리 옮기기, 마지막 점프로 납도 자리)
// 자리 = 타겟에서 Distance m, 시전한 순간 B가 서 있던 쪽(카메라 쪽)을 0도로 Angle만큼 돌린 방향
// 0도 기준을 시전할 때 고정하므로, 스킬 중에 카메라가 돌아도 늘 타겟 이쪽 편에 선다 (적 너머로 넘어가지 않게 ±90도 안에서)
// 시점은 클립 전체 길이 기준 0~1. 위에서부터 시점 순서대로 적는다
[Serializable]
public class PlayerBBlinkCue
{
    [Tooltip("순간이동할 시점 (클립 전체 길이 기준 0~1). 위 줄보다 늦게")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("시전한 순간 B가 있던 쪽을 0도로 몇 도 돌린 자리인가. + = 카메라에서 볼 때 오른쪽, - = 왼쪽. ±90도를 넘으면 타겟 너머로 넘어간다")]
    [Range(-90f, 90f)] public float Angle = 0f;

    [Tooltip("타겟에서 떨어질 거리(m). 0이면 조각의 Distance")]
    [Min(0f)] public float Distance = 0f;

    [Tooltip("순간이동하는 순간 낼 게임필 (화면 후처리 글리치 등). 비워 두면 없음 (E 11/25: 베기마다 다른 색 글리치)")]
    public GameFeelProfile Feel;
}
