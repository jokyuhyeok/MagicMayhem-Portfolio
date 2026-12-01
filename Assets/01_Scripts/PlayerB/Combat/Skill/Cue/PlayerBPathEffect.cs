using System;
using UnityEngine;

// 돌진이 지나온 자리를 따라 남길 이펙트 한 줄 (선, 바닥 번개 등)
// 조각의 Path.Effects에 둔다. 재생은 PlayerBSkillPathEffects (B가 이미 지나간 자리에만 생긴다 → B 앞으로 튀어나가지 않는다)
//   FollowBody 켬 = 돌진 동안 B에 붙여 끌고 다닌다 (월드 공간 파티클이 지나온 자리에 선을 남긴다)
//   FollowBody 끔 = B가 Spacing만큼 지나갈 때마다 그 칸에 하나씩 놓는다
// 크기는 후속 피해 굵기(Path.Radius)에 맞춰 정한다
[Serializable]
public class PlayerBPathEffect
{
    [Tooltip("이펙트 프리팹 (파티클). 놓는 것은 반복 재생으로 만들어진 것도 한 번만 재생하고 사라진다")]
    public GameObject Prefab;

    [Tooltip("켜면 돌진 동안 B에 붙여 끌고 다닌다 (지나온 자리에 선을 그리는 월드 공간 파티클). 끄면 지나온 칸마다 하나씩 놓는다")]
    public bool FollowBody = false;

    [Tooltip("놓는 이펙트: 칸 길이(m). B가 이만큼 지나갈 때마다 그 칸에 하나 놓는다")]
    [Min(0.1f)] public float Spacing = 2f;

    [Tooltip("놓는 이펙트: 프리팹이 앞(z)으로 뻗은 길이(m, 크기 1일 때). 0보다 크면 칸 시작에 두고 앞뒤 길이를 칸 길이에 맞춰 늘인다 (띠 모양). 0이면 칸 가운데에 그대로 놓는다")]
    [Min(0f)] public float Length = 0f;

    [Tooltip("놓는 띠 이펙트(Length > 0): 출발 자리보다 이만큼(m) 뒤에서 시작한다 (칼 충격이 뒤까지 긁힌 느낌)")]
    [Min(0f)] public float ExtendBack = 0f;

    [Tooltip("놓는 띠 이펙트(Length > 0): 도착 자리보다 이만큼(m) 앞까지 늘인다 (B보다 조금 앞으로 나오게)")]
    [Min(0f)] public float ExtendFront = 0f;

    [Tooltip("크기 배율. 1 = 프리팹 그대로. 폭이 Path.Radius(후속 피해 굵기)의 2배가 되게 맞춘다")]
    [Min(0.01f)] public float Scale = 1f;

    [Tooltip("바닥에서의 높이(m)")]
    public float Height = 0f;

    [Tooltip("놓은 뒤(붙인 것은 떼어 낸 뒤) 이 시간(초)이 지나면 지운다")]
    [Min(0.1f)] public float Lifetime = 1f;
}
