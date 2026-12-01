using System;
using UnityEngine;

// 일반 공격의 한 타 (1타, 2타, 3타 중 하나)
// 모션 조각들을 위에서부터 순서대로 재생한다
// 아래 두 비율은 "마지막 조각" 클립 기준 0~1이다
[Serializable]
public class PlayerBAttackStep
{
    [Tooltip("이 타를 이루는 모션 조각. 위에서부터 순서대로 재생한다")]
    public PlayerBMotionPiece[] Pieces;

    [Tooltip("마지막 조각의 몇 % 지점부터 다음 타로 넘어갈 수 있는지. 그 전에 누른 공격은 1개만 예약해 둔다")]
    [Range(0f, 1f)] public float NextInputStart = 0.4f;

    [Tooltip("마지막 조각의 몇 % 지점부터 후반 구간인지 (이동·다른 행동으로 끊을 수 있다). 1이면 끝까지 못 끊는다")]
    [Range(0f, 1f)] public float RecoveryStart = 0.5f;

    // 조각이 1개 이상이고, 모든 조각이 재생 가능한가
    public bool IsValid()
    {
        if (Pieces == null || Pieces.Length == 0) return false;

        for (int i = 0; i < Pieces.Length; i++)
        {
            if (!Pieces[i].IsValid()) return false;
        }

        return true;
    }
}
