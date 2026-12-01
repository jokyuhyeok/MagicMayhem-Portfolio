using UnityEngine;

// B 피해에 넣을 불 속성 정보를 정하는 도우미 (칼·폭발·검기·급강하가 같이 쓴다)
//
// 기획서 규칙
//   ElementAmount   = 이 명중이 적에게 쌓을 불. 일반 공격 10, 스킬은 스킬 하나의 합이 30이 되게 타격마다 나눈다
//                     (값은 판정 구간·범위 타격·검기·폭발 데이터에 적는다)
//   CanTriggerBurst = 지금 B를 조작 중일 때만 true. 교체로 퇴장 중인 B의 공격은 불을 쌓기만 하고 폭발시키지 않는다
//
// 실제 축적·준비·폭발 처리는 적 쪽(EnemyElementGauge)이 맡는다
public static class PlayerBElement
{
    // owner(B 몸) 쪽 입력 처리기. 없으면 null
    public static PlayerBInputHandler FindInput(Transform owner)
    {
        return owner != null ? owner.GetComponentInParent<PlayerBInputHandler>() : null;
    }

    // 이 B가 지금 조작 중인가 (입력 처리기가 없으면 조작 중으로 본다: 테스트 씬 등)
    public static bool IsControlled(PlayerBInputHandler input)
    {
        return input == null || input.IsControlled;
    }
}
