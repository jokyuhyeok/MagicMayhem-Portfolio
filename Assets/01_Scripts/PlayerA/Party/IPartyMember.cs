using System;
using UnityEngine;

// 파티 매니저가 캐릭터에게 요구하는 접점의 전부. 캐릭터마다 이 인터페이스를 구현한 컴포넌트를 하나 둔다.
// 매니저는 캐릭터의 내부 스크립트(입력 핸들러, 행동, 상태)를 직접 알지 못하고 여기에 적힌 것만 부른다.
// 순서는 매니저가 정한다: 이전 캐릭터 SetControlled(false) -> 새 캐릭터 SetControlled(true)
// 퇴장한 캐릭터와 시작 때 조작하지 않는 캐릭터는 매니저가 오브젝트를 꺼 둔다 (이 오브젝트가 꺼져도 문제없게 만든다).
// 교체 때 주고받는 정보는 PartySwitchTypes의 구조체로 묶여 있다: 새 정보는 인터페이스가 아니라 구조체에 더한다.
public interface IPartyMember
{
    // 이 캐릭터가 조작 중일 때 교체 키를 눌렀다. 조작 중이 아니면(입력이 꺼져 있으면) 오지 않는다
    event Action SwitchRequested;

    // 체력이 0이 된 순간 한 번. 매니저가 자동 교체나 전멸 처리를 한다
    event Action Died;

    // 퇴장이 끝났다 (끝까지 갔거나, 끊겼거나, 시작하지 못했을 때도 불린다). 매니저가 이 캐릭터를 끈다
    event Action Exited;

    // 퇴장/등장 때 위치를 읽고 옮길 대상
    Transform Transform { get; }

    // 죽은 상태. 죽은 캐릭터로는 교체할 수 없다
    bool IsDead { get; }

    // 행동(공격, 스킬 등)이 진행 중인지. 퇴장은 이게 false가 된 뒤에 시작한다
    bool IsBusy { get; }

    // true: 이 캐릭터가 입력과 카메라를 받는다. false: 입력과 카메라를 놓는다 (진행 중인 행동은 끊지 않는다)
    void SetControlled(bool controlled);

    // 카메라가 바라보는 방향(도). 교체 때 새 캐릭터가 이어받는다
    void GetView(out float yaw, out float pitch);
    void SetView(float yaw, float pitch);

    // 교체 키를 누른 순간, 떠나는 캐릭터에게 한 번 부른다 (살아 있을 때만).
    // 열려 있는 패링 구간이 있으면 닫으면서 신호를 돌려주고, 지금 공격하면 잡을 타겟이 있으면 함께 돌려준다
    PartySwitchSnapshot TakeSwitchSnapshot();

    // 퇴장 모션을 시작하고 direction(수평 방향)으로 빠진다. 끝나면 Exited
    void BeginExit(Vector3 direction);

    // 등장 모션을 시작한다: 도착 지점에서 방향 반대쪽으로 떨어진 곳에 나타나 도착 지점을 향해 들어온다.
    // request.Kind에 따라 일반/전투/패링 등장 연출로 들어오고, 패링 등장은 공격을 막아 내고 도착하면 반격 공격을 한다.
    // request.Target이 있으면 그 타겟을 이어받아 락온한다
    void BeginEntrance(PartyEntranceRequest request);

    // 죽은 캐릭터를 되살린다 (체력 가득, 스킬 쿨타임 초기화). 죽어 있지 않으면 아무것도 하지 않는다.
    // 되살린 뒤 조작을 켤지 끌지는 매니저가 SetControlled로 다시 정한다 (되살리면서 입력이 켜질 수 있다)
    void Revive();

    // 켜 두는 동안 공격을 받지 않게 한다. 매니저가 교체로 빠지는 캐릭터에게 교체 순간부터 퇴장이 끝날 때까지 켠다
    void SetInvincible(bool invincible);

    // position으로 순간이동하고 몸과 시점을 yaw 방향으로 돌린다 (체크포인트 부활)
    void PlaceAt(Vector3 position, float yaw);
}
