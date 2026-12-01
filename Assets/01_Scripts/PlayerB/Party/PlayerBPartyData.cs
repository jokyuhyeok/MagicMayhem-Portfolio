using System;
using UnityEngine;

// 교체 퇴장·등장 동작 하나의 수치 (모션, 시간, 거리)
[Serializable]
public class PlayerBTransitionProfile
{
    [Tooltip("재생할 Animator 상태 이름. 비우면 모션을 바꾸지 않는다")]
    public string StateName = "Skill1_Approach";

    [Tooltip("그 상태가 재생하는 클립. 길이를 읽어 Duration에 맞춰 재생 속도를 정한다")]
    public AnimationClip Clip;

    [Tooltip("앞 모션과 섞는 시간(초)")]
    [Min(0f)] public float BlendTime = 0.05f;

    [Tooltip("동작 한 번의 길이(초). 모션도 이 시간에 맞춰 빨라지거나 느려진다 (임시값)")]
    [Min(0.05f)] public float Duration = 0.45f;

    [Tooltip("퇴장: 뒤로 빠지는 거리(m) / 등장: 도착 지점에서 얼마나 뒤에서 출발하는지(m) (임시값)")]
    [Min(0f)] public float Distance = 4f;

    [Tooltip("퇴장: 솟구치는 높이(m). 0이면 땅을 따라 빠진다 (등장은 쓰지 않는다)")]
    [Min(0f)] public float Height = 0f;

    [Tooltip("등장: 출발 지점을 좌우로 비키는 거리(m). 퇴장하는 캐릭터와 길이 겹치지 않게 한다 (퇴장은 쓰지 않는다)")]
    [Min(0f)] public float SideOffset = 1.2f;

    [Tooltip("처음이 얼마나 빠른지. 1 = 일정한 속도, 3 = 처음에 확 튀어 나가고 갈수록 느려진다")]
    [Min(1f)] public float LaunchEase = 1f;

    [Tooltip("등장: 몇 % 지점부터 이동 입력으로 끊고 바로 움직일 수 있는지 (1이면 끝까지 못 끊는다)")]
    [Range(0f, 1f)] public float MoveCancelStart = 0.7f;

    [Tooltip("패링 등장: 0보다 크면 이전 캐릭터 자리 대신 신호를 보낸 적 앞 이 거리(m)에 도착한다 (적 바로 앞에서 받아치기)")]
    [Min(0f)] public float StopDistance = 0f;

    [Tooltip("시작할 때 B 위치에 낼 이펙트 (빛과 함께 사라지기 등). 비우면 없음")]
    public GameObject StartEffect;

    [Tooltip("시작 이펙트를 지우기까지의 시간(초)")]
    [Min(0.1f)] public float StartEffectLifetime = 1f;

    [Tooltip("퇴장: 켜면 카메라 쪽 대신 B 등 뒤로 빠진다 (몸 방향은 그대로, 뒤로 물러나는 모션용)")]
    public bool BackFromBody = false;

    [Tooltip("퇴장(BackFromBody): 등 뒤에서 좌우로 비스듬히 빠지는 각도(도). 왼쪽·오른쪽은 무작위. 들어오는 캐릭터와 길이 겹치지 않게")]
    [Range(0f, 90f)] public float SideAngle = 0f;

    [Tooltip("동작하는 동안 B 몸에 붙어 따라다니는 이펙트 (퇴장 때 주변에 튀는 불꽃 등). 끝나면 떼어 내고 서서히 꺼진다. 비우면 없음")]
    public GameObject BodyEffect;

    [Tooltip("몸 이펙트를 떼어 낸 뒤 지우기까지의 시간(초) (남은 불꽃이 사라질 시간)")]
    [Min(0.1f)] public float BodyEffectLifetime = 1f;
}

// B의 교체 퇴장·등장 수치 한 세트
// PlayerBPartyTransition이 이 에셋을 끼워 쓴다. 만들기: Create > PlayerB > Party Data
[CreateAssetMenu(fileName = "Party_PlayerB", menuName = "PlayerB/Party Data")]
public class PlayerBPartyData : ScriptableObject
{
    [Tooltip("교체로 빠질 때: 카메라 쪽으로 뒤로 솟구치며 빠진다")]
    [SerializeField] private PlayerBTransitionProfile _exit = new PlayerBTransitionProfile { StateName = "Skill3_Leap", Duration = 0.6f, Distance = 5f, Height = 2.5f, LaunchEase = 3f, MoveCancelStart = 1f };

    [Tooltip("패링 타이밍에 교체로 빠질 때: 솟구치지 않고 그 자리에서 바로 사라진다 (레퍼런스: 빛과 함께 사라짐)")]
    [SerializeField] private PlayerBTransitionProfile _parryExit = new PlayerBTransitionProfile { StateName = "", Duration = 0.1f, Distance = 0f, MoveCancelStart = 1f };

    [Tooltip("일반 교체로 들어올 때: 카메라 뒤에서 이전 캐릭터 자리로 달려 들어온다")]
    [SerializeField] private PlayerBTransitionProfile _entrance = new PlayerBTransitionProfile();

    [Tooltip("타겟이 있을 때(전투 중) 교체로 들어올 때")]
    [SerializeField] private PlayerBTransitionProfile _combatEntrance = new PlayerBTransitionProfile();

    [Tooltip("패링 타이밍에 교체로 들어올 때 (공격을 막아 내고 반격)")]
    [SerializeField] private PlayerBTransitionProfile _parryEntrance = new PlayerBTransitionProfile { Duration = 0.25f, StopDistance = 1.8f, MoveCancelStart = 1f };

    // 퇴장 수치. 패링 타이밍에 빠지면 바로 사라지는 수치
    public PlayerBTransitionProfile GetExit(bool parried)
    {
        return parried ? _parryExit : _exit;
    }

    // 교체 종류에 맞는 등장 수치
    public PlayerBTransitionProfile GetEntrance(PartySwitchKind kind)
    {
        if (kind == PartySwitchKind.Parry) return _parryEntrance;
        if (kind == PartySwitchKind.Combat) return _combatEntrance;
        return _entrance;
    }
}
