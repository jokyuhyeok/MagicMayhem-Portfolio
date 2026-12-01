using System;
using UnityEngine;

// PlayerA의 패링 수치: 입력별 패링 모션. 코드에서는 PlayerAStat.Parry로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerAParryStatData.asset 에서 고친다 (Create > PlayerA > Stat > Parry).
// 패링을 받아 주는 시간은 적이 신호에 담아 보내므로 여기에 없다.
[CreateAssetMenu(fileName = "PlayerAParryStatData", menuName = "PlayerA/Stat/Parry")]
public class PlayerAParryStatData : ScriptableObject
{
    // 패링 모션 하나의 설정
    [Serializable]
    public class ParryProfile
    {
        [Label("애니메이션 상태 이름", "Animator 기본 레이어에 있는 패링 모션 상태 이름. 끝나면 코드가 이동 모션으로 돌려보내므로 나가는 전환은 필요 없다")]
        public string StateName = "Parry";

        [Label("전환 시간(초)", "현재 모션에서 패링 모션으로 섞이는 시간. 바로 패링이 보여야 하므로 짧게 둔다")]
        public float CrossFade = 0.05f;

        [Label("종료 시점(애니 %)", "패링 모션의 몇 % 지점에서 끝낼지 (0.05~1)")]
        public float EndNormalizedTime = 1f;

        [Label("행동 취소 시작(0~1)", "패링 모션의 이 비율 이후부터 이동/공격/대시 입력이 패링을 끊는다")]
        public float MoveCancelStart = 0.7f;

        [Label("패링 순간 연출", "패링이 성공해 모션이 시작되는 순간 한 번 내는 연출 (히트스톱, 슬로우, 카메라 흔들림 등). 흔들림 방향은 적에게서 플레이어 쪽이다. 비워 두면 없음")]
        public GameFeelProfile Feel;

        [Label("발사 시점(애니 %)", "패링 순간 연출(슬로우 등)을 내는 모션 진행도. 모션에서 총을 쏘는 순간에 맞춘다. 0이면 패링 시작 즉시 낸다")]
        [Range(0f, 1f)] public float FireNormalizedTime = 0f;

        [Label("발사 전 배속", "발사 시점 전까지 모션을 이 배속으로 재생한다. 빠르게 들어가 공격을 쳐내는 느낌. 1이면 그대로")]
        public float PreFireSpeed = 1f;

        [Label("뒤로 물러나는 거리(m)", "패링 모션 동안 적 반대쪽으로 물러나는 총 거리. 처음에 빠르게 물러나고 점점 느려진다. 0이면 제자리(모션의 루트모션만)")]
        public float RetreatDistance = 0f;

        [Label("반격 피해 배율", "발사 시점에 패링한 적에게 주는 반격 피해 = 기본 공격 피해 x 이 값. 치명타로 표시된다. 0이면 반격 피해 없음")]
        public float CounterDamageMultiplier = 0f;

        [Label("게임필 큐", "패링 모션의 몇 % 지점에서 어떤 연출을 낼지. 비워 두면 연출 없음")]
        public FeelCue[] Cues;

        public void Clamp()
        {
            CrossFade = Mathf.Max(0f, CrossFade);
            EndNormalizedTime = Mathf.Clamp(EndNormalizedTime, 0.05f, 1f);
            MoveCancelStart = Mathf.Clamp01(MoveCancelStart);
            FireNormalizedTime = Mathf.Clamp01(FireNormalizedTime);
            PreFireSpeed = Mathf.Max(0.1f, PreFireSpeed);
            CounterDamageMultiplier = Mathf.Max(0f, CounterDamageMultiplier);
            RetreatDistance = Mathf.Max(0f, RetreatDistance);
        }
    }

    [Header("좌클릭 패링")]
    public ParryProfile AttackParry = new ParryProfile();

    // 교체 지원 패링(다른 캐릭터에서 교체해 들어와 어깨로 밀어 막는 연출)
    [Header("교체 패링 (어깨 밀기)")]
    [Label("부딪치는 순간 연출", "도착해서 막는 첫 순간에 한 번 내는 연출 (짧은 히트스톱, 카메라 쿵, FOV 펀치). 기본 패링 연출과 따로 겹쳐 나간다. 비워 두면 없음")]
    public GameFeelProfile AssistImpactFeel;

    [Label("어깨 밀기 힘", "도착하는 순간 적 쪽으로 몸이 쏠리는 정도. 거리는 약 힘 / 10(m). 0이면 제자리")]
    public float AssistShoulderPush = 6f;

    [Label("버티는 시간(초)", "패링 모션이 끝난 뒤 반격으로 빠지기 전에 막은 자세로 버티는 시간. 0이면 바로 빠진다")]
    public float AssistHold = 0f;

    [Label("막기 끝내는 시점(모션 %)", "교체 패링 모션의 이 비율에서 막기를 끝내고 바로 반격 사격으로 이어진다. 작을수록 막자마자 바로 쏘는 느낌이다")]
    [Range(0.1f, 1f)] public float AssistExitNormalizedTime = 0.45f;

    // 입력에 맞는 패링 모션. 입력(ParryInput)을 늘리면 여기에도 필드와 분기를 더한다
    public ParryProfile GetProfile(ParryInput input)
    {
        switch (input)
        {
            default: return AttackParry;
        }
    }

    private void OnValidate()
    {
        AttackParry?.Clamp();
        AssistShoulderPush = Mathf.Max(0f, AssistShoulderPush);
        AssistHold = Mathf.Max(0f, AssistHold);
        AssistExitNormalizedTime = Mathf.Clamp(AssistExitNormalizedTime, 0.1f, 1f);
    }
}
