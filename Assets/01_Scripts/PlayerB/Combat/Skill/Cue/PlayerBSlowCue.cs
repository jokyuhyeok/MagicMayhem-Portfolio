using System;
using UnityEngine;

// "조각의 몇 % 지점에서 시간을 얼마나 느리게 할지" 한 줄
// 스킬 조각의 SlowCues에 둔다 (예: 회전 후퇴 끝에 0.3배로 스윽, 돌진 시작에 1로 풀기)
// 월드와 B가 함께 느려진다 (B만 실제 시간으로 움직이는 첫 스킬의 시간정지와 다르다)
// 시점은 클립 전체 길이 기준 0~1. 조각의 ClipStart 이하면 조각이 시작되자마자 바뀐다
[Serializable]
public class PlayerBSlowCue
{
    [Tooltip("바꿀 시점 (클립 전체 길이 기준 0~1)")]
    [Range(0f, 1f)] public float At = 0f;

    [Tooltip("시간 배율. 0.3 = 30% 속도로 느리게 / 1 = 슬로우 풀기")]
    [Range(0.05f, 1f)] public float Scale = 0.3f;

    [Tooltip("그 배율까지 서서히 바뀌는 시간(초, 실제 시간). 0이면 바로")]
    [Min(0f)] public float BlendTime = 0.25f;
}
