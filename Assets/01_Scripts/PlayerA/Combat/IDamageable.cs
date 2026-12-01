using UnityEngine;

// 피해의 속성. 속성 스택 같은 반응은 피해를 받는 쪽이 이 값을 보고 처리한다.
// A는 Lightning, B는 Fire를 넣는다. 기본값(None)은 속성 없음
public enum DamageElement
{
    None,
    Lightning,
    Fire
}

// 한 번의 피해에 대한 정보
public struct DamageInfo
{
    public float Amount;
    // 피해의 속성 (기본 None)
    public DamageElement Element;
    // 착탄 지점 (월드)
    public Vector3 Point;
    // 공격이 날아온 방향 (피해를 준 쪽에서 받는 쪽으로, 정규화)
    public Vector3 Direction;
    // 피해를 준 오브젝트
    public GameObject Source;
    // 이 명중이 쌓는 속성 축적량. 스킬은 전체 총량을 타격마다 나눈 값을 넣는다 (기본 0 = 쌓지 않음)
    public float ElementAmount;
    // 이 명중이 속성 폭발을 일으킬 수 있는가 (기본 false). 교체로 퇴장 중인 캐릭터의 명중은 false로 보낸다
    public bool CanTriggerBurst;
    // 패링으로만 막을 수 있는 공격인가 (기본 false). 켜면 받는 쪽이 대시 회피와 피격·교체 무적으로 막지 않는다 (보스 Lusif의 마지막 참격)
    public bool ParryOnly;
    // 치명타 명중인가 (기본 false). 켜면 플로팅 데미지가 치명타 색과 연출로 보여 준다
    public bool IsCritical;
    // 지속 피해(도트) 한 틱인가 (기본 false). 켜면 플로팅 데미지가 같은 대상의 틱을 한 숫자로 합쳐 보여 준다. 끄면 한 발씩 따로 보인다
    public bool IsDot;
    // 도트 채널 (기본 0). 같은 대상이라도 채널이 다르면 플로팅 데미지 숫자를 따로 합쳐 보여 준다 (예: 웜홀 레이저 1, 피니시 장판 0)
    public int DotChannel;
    // 주변 전체 방사 피해인가 (기본 false). 켜면 플로팅 데미지가 일반 피해와 다른 색으로 보여 준다
    public bool IsArea;
    // 거리 감쇠 공격인가. 중심일수록 1, 범위 가장자리일수록 0이다
    public bool HasDamageQuality;
    public float DamageQuality;
}

// 피해를 받을 수 있는 것(적 등)이 구현한다. 공격 쪽은 이 인터페이스만 안다.
public interface IDamageable
{
    void TakeDamage(DamageInfo info);
}
