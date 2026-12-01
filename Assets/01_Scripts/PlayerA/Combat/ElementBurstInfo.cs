using UnityEngine;

// 속성 폭발 한 번이 적 하나에게 준 결과
public struct ElementBurstInfo
{
    // 폭발을 일으킨 속성 (준비 상태였던 속성의 반대)
    public DamageElement Element;
    // 이 적이 받는 폭발 피해량 (원래 명중 피해를 대신한다)
    public float Amount;
    // 폭발 중심 위치 (월드)
    public Vector3 Point;
    // true면 폭발을 일으킨 명중을 맞은 적, false면 범위 안의 주변 적
    public bool IsDirect;
    // 같은 폭발에서 나온 결과를 묶는 값. 받는 쪽이 같은 폭발의 중복 적용을 거른다
    public int BurstId;
    // 폭발을 일으킨 공격 주체
    public GameObject Source;
}
