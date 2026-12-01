using System;
using UnityEngine;

// PlayerA의 캐릭터 교체 수치: 퇴장(카메라 뒤로 빠짐)과 등장(카메라 뒤에서 들어옴). 코드에서는 PlayerAStat.Party로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerAPartyStatData.asset 에서 고친다 (Create > PlayerA > Stat > Party).
[CreateAssetMenu(fileName = "PlayerAPartyStatData", menuName = "PlayerA/Stat/Party")]
public class PlayerAPartyStatData : ScriptableObject
{
    // 퇴장 또는 등장 하나의 설정
    [Serializable]
    public class TransitionProfile
    {
        [Label("애니메이션 상태 이름", "Animator 기본 레이어에 있는 모션 상태 이름. 비워 두면 모션 없이 아래 '모션 없을 때 시간' 동안 이동만 한다")]
        public string StateName = "";

        [Label("전환 시간(초)", "현재 모션에서 이 모션으로 섞이는 시간")]
        public float CrossFade = 0.1f;

        [Label("종료 시점(애니 %)", "모션의 몇 % 지점에서 끝낼지 (0.05~1)")]
        public float EndNormalizedTime = 1f;

        [Label("이동 거리(m)", "퇴장: 카메라 쪽으로 이만큼 날아가며 사라진다. 등장: 도착 지점에서 이만큼 뒤(카메라 쪽)에서 출발한다")]
        public float Distance = 6f;

        [Label("좌우 어긋남(m)", "등장에서만 쓴다. 출발 지점을 왼쪽이나 오른쪽(무작위)으로 이만큼 옮겨 퇴장하는 캐릭터와 동선이 겹치지 않게 한다 (0이면 정면 뒤)")]
        public float LateralOffset = 3f;

        [Label("상승 높이(m)", "퇴장에서만 쓴다. 이만큼 위로 솟구치며 빠진다 (0이면 땅에서 수평으로만 이동)")]
        public float Height = 6f;

        [Label("폭발력", "퇴장에서만 쓴다. 클수록 시작 순간에 훨씬 빠르게 튀어 나가고 갈수록 느려진다 (1이면 일정한 속도, 2~4 권장)")]
        public float LaunchEase = 2.5f;

        [Label("시작 순간 연출", "모션이 시작되는 순간 한 번 내는 연출 (히트스톱, 슬로우, 카메라 흔들림 등). 패링 등장에서는 흔들림 방향이 적에게서 플레이어 쪽이다. 비워 두면 없음")]
        public GameFeelProfile Feel;

        [Label("게임필 큐", "모션의 몇 % 지점에서 어떤 연출을 낼지. 비워 두면 연출 없음")]
        public FeelCue[] Cues;

        [Label("적 앞 도착 거리(m)", "패링 등장에서만 쓴다. 0보다 크면 이전 캐릭터 자리 대신 신호를 보낸 적 앞 이 거리에 도착한다 (적에게서 이전 캐릭터 자리 쪽으로). PlayerB의 패링 등장과 같은 규칙")]
        public float StopDistance = 0f;

        [Label("모션 없을 때 시간(초)", "상태 이름을 비워 뒀을 때 이동에 쓰는 시간")]
        public float NoMotionDuration = 0.6f;

        [Label("이동 취소 시작(0~1)", "등장에서만 쓴다. 모션의 이 비율 이후부터 이동 입력이 등장을 끊는다")]
        public float MoveCancelStart = 0.7f;

        public void Clamp()
        {
            CrossFade = Mathf.Max(0f, CrossFade);
            EndNormalizedTime = Mathf.Clamp(EndNormalizedTime, 0.05f, 1f);
            Distance = Mathf.Max(0f, Distance);
            LateralOffset = Mathf.Max(0f, LateralOffset);
            StopDistance = Mathf.Max(0f, StopDistance);
            Height = Mathf.Max(0f, Height);
            LaunchEase = Mathf.Clamp(LaunchEase, 1f, 8f);
            NoMotionDuration = Mathf.Max(0.05f, NoMotionDuration);
            MoveCancelStart = Mathf.Clamp01(MoveCancelStart);
        }
    }

    [Header("퇴장 (카메라 뒤로 빠진다)")]
    public TransitionProfile Exit = new TransitionProfile { StateName = "Exit", Distance = 12f, Height = 6f, LaunchEase = 2.5f };

    [Header("등장 (카메라 뒤에서 들어온다)")]
    public TransitionProfile Entrance = new TransitionProfile { StateName = "Entrance", Distance = 8f };

    // 타겟을 잡고 전투 중일 때 교체했을 때의 등장. 일반 등장과 다른 모션으로 들어온다 (패링 교체가 아닐 때만)
    [Header("전투 등장 (타겟을 잡고 전투 중에 교체했을 때)")]
    public TransitionProfile CombatEntrance = new TransitionProfile { StateName = "CombatEntrance", Distance = 8f };

    // 패링 타이밍에 교체 키를 눌렀을 때의 등장. 새 캐릭터가 공격을 막아 내며 들어오고, 도착하면 반격 공격을 한다.
    // 반격이 도착 순간에 나가도록 이동 취소 시작은 1로 둔다 (등장 도중 이동 입력으로 끊기지 않는다)
    [Header("패링 등장 (패링 타이밍에 교체했을 때)")]
    public TransitionProfile ParryEntrance = new TransitionProfile
    {
        StateName = "ParryEntrance",
        Distance = 8f,
        MoveCancelStart = 1f
    };

    private void OnValidate()
    {
        Exit?.Clamp();
        Entrance?.Clamp();
        CombatEntrance?.Clamp();
        ParryEntrance?.Clamp();
    }
}
