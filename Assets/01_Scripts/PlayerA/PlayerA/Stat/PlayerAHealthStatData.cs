using System;
using UnityEngine;

// PlayerA의 체력과 피격 반응 수치. 코드에서는 PlayerAStat.Health로 읽는다.
// 값은 Assets/Resources/Stat/PlayerA/PlayerAHealthStatData.asset 에서 고친다.
[CreateAssetMenu(fileName = "PlayerAHealthStatData", menuName = "PlayerA/Stat/Health")]
public class PlayerAHealthStatData : ScriptableObject
{
    // 피격 반응 설정. 피격 모션, 넉백, 피격 후 무적, 연출
    [Serializable]
    public class HitProfile
    {
        [Label("피격 후 무적(초)", "맞은 직후 이 시간 동안은 다시 맞지 않는다 (연속 피격 방지). 0이면 없음")]
        public float InvincibleTime = 0.6f;

        [Label("넉백 힘", "공격이 날아온 방향으로 밀려나는 시작 속도(m/s). 이동 거리는 대략 힘 / 감속값(스탯의 '공격 추가 이동 감속'). 0이면 없음")]
        public float KnockbackStrength = 6f;

        [Label("넉백 거리(m)", "공격이 날아온 방향으로 밀려나는 총 거리. 0보다 크면 이 값을 쓰고, 0이면 위의 넉백 힘을 쓴다")]
        public float KnockbackDistance = 1.5f;

        [Label("넉백 시간(초)", "넉백 거리만큼 밀려나는 데 걸리는 시간. 처음에 빠르게 밀리고 점점 느려져 이 시간쯤 멈춘다")]
        public float KnockbackDuration = 0.45f;

        [Label("애니메이션 상태 이름", "Animator 기본 레이어의 강한 피격 모션 상태 이름 (피해가 '강한 피격 최소 피해' 이상일 때). 끝나면 코드가 이동 모션으로 돌려보낸다. 비워 두면 모션 없이 경직만 한다")]
        public string StateName = "Hit";

        [Label("강한 피격 최소 피해", "이 값 이상의 피해를 받으면 위의 강한 피격 모션(넉백, 먼지 포함)을, 미만이면 아래 가벼운 피격 모션 중 하나를 랜덤으로 쓴다. 0이면 항상 강한 피격")]
        public float HeavyDamage = 20f;

        [Label("가벼운 피격 상태 이름들", "피해가 '강한 피격 최소 피해'보다 작을 때 이 중 하나를 랜덤으로 재생한다. 비어 있으면 항상 강한 피격")]
        public string[] LightStateNames = { "HitHeadFront", "HitHeadRight", "HitHeadLeft" };

        [Label("가벼운 피격 넉백 배율", "가벼운 피격에서 넉백 거리/힘에 곱하는 배율. 0이면 밀려나지 않는다 (가벼운 피격은 먼지도 내지 않는다)")]
        public float LightKnockbackScale = 0.3f;

        [Label("가벼운 피격 행동 취소 시작(0~1)", "가벼운 피격 모션의 이 비율 이후부터 이동/공격/대시 입력이 경직을 끊는다")]
        public float LightMoveCancelStart = 0.5f;

        [Label("전환 시간(초)", "현재 모션에서 피격 모션으로 섞이는 시간")]
        public float CrossFade = 0.05f;

        [Label("종료 시점(애니 %)", "피격 모션의 몇 % 지점에서 끝낼지 (0.05~1)")]
        public float EndNormalizedTime = 1f;

        [Label("행동 취소 시작(0~1)", "피격 모션의 이 비율 이후부터 이동/공격/대시 입력이 경직을 끊는다")]
        public float MoveCancelStart = 0.7f;

        [Label("피격 연출", "맞는 순간 내는 연출 (카메라 흔들림, 히트스톱 등). 스킬 중에 맞아도 낸다. 비워 두면 없음")]
        public GameFeelProfile Feel;

        [Label("사망 연출", "치명타로 죽는 순간 피격 연출 대신 내는 연출. 보통 피격보다 크게 만든다. 비워 두면 피격 연출을 그대로 쓴다")]
        public GameFeelProfile DeathFeel;

        [Label("피격 먼지 VFX", "맞아서 밀려나 쓰러지는 자리에 까는 이펙트 (점프 먼지 링 등). 비워 두면 없음")]
        public GameObject HitDust;

        [Label("피격 먼지 지연(초)", "맞은 뒤 몸이 바닥에 닿을 때까지 기다리는 시간")]
        public float HitDustDelay = 0.3f;

        [Label("피격 먼지 크기", "피격 먼지 VFX 프리팹 크기에 곱하는 배율")]
        public float HitDustScale = 1f;

        [Label("사망 먼지 VFX", "죽어서 몸이 바닥에 눕는 자리에 까는 이펙트 (점프 먼지 링 등). 비워 두면 없음")]
        public GameObject DeathDust;

        [Label("사망 먼지 지연(초)", "죽은 뒤 몸이 바닥에 닿을 때까지 기다리는 시간. 이 시간 뒤 몸이 있는 자리에 먼지를 낸다")]
        public float DeathDustDelay = 0.5f;

        [Label("사망 먼지 크기", "먼지 VFX 프리팹 크기에 곱하는 배율")]
        public float DeathDustScale = 1.5f;

        public void Clamp()
        {
            InvincibleTime = Mathf.Max(0f, InvincibleTime);
            KnockbackStrength = Mathf.Max(0f, KnockbackStrength);
            KnockbackDistance = Mathf.Max(0f, KnockbackDistance);
            KnockbackDuration = Mathf.Max(0.05f, KnockbackDuration);
            DeathDustDelay = Mathf.Max(0f, DeathDustDelay);
            HitDustDelay = Mathf.Max(0f, HitDustDelay);
            HitDustScale = Mathf.Max(0.1f, HitDustScale);
            DeathDustScale = Mathf.Max(0.1f, DeathDustScale);
            CrossFade = Mathf.Max(0f, CrossFade);
            EndNormalizedTime = Mathf.Clamp(EndNormalizedTime, 0.05f, 1f);
            MoveCancelStart = Mathf.Clamp01(MoveCancelStart);
            HeavyDamage = Mathf.Max(0f, HeavyDamage);
            LightKnockbackScale = Mathf.Max(0f, LightKnockbackScale);
            LightMoveCancelStart = Mathf.Clamp01(LightMoveCancelStart);
        }
    }

    [Header("체력 / 피격")]
    [Label("최대 체력", "플레이어의 최대 체력. 시작할 때 가득 채워진다")]
    public float MaxHealth = 100f;

    public HitProfile Hit = new HitProfile();

    private void OnValidate()
    {
        MaxHealth = Mathf.Max(1f, MaxHealth);
        Hit?.Clamp();
    }
}
