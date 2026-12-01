# 적 피해 받기·사망 처리 설계

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「상세 기획서」 9-6절, 15-3절

## 1. 기능 개요 및 요구사항

- **목적**: 플레이어의 공격이 실제 적에게 피해로 들어가고, HP가 0이 되면 적이 사망 상태가 되어 모든 행동을 멈추고, 처치 신호를 한 번만 알린다.
- **피해 받기**: `IDamageable` 계약으로 피해를 받는다. 일반 명중은 HP만 줄이고 진행 중인 공격 준비를 중단시키지 않는다(기획 9-6 초기 검증안).
- **사망**: HP가 0이 되면 어느 상태에서든 사망 상태로 전환한다. 진행 중인 공격과 추적은 중단되고, 사망 상태에서 나가는 전이는 없다.
- **조준 등록**: 살아 있는 동안만 플레이어의 조준 후보가 된다. 죽으면 후보에서 빠지고 락온이 풀린다.
- **처치 신호**: 사망할 때 한 번만 알린다. 사망한 뒤 들어오는 피해는 무시하고, 신호를 다시 내지 않는다.
- **제외 범위**: 속성 축적·폭발, 그로기, 피격 반응·사망 연출, 사망 후 오브젝트 정리, 무리 전멸과 보상 집계(구독하는 쪽 담당), 체크포인트 복귀 시 적 상태 복원.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `EnemyHealth`: HP를 갖지만 `TakeDamage(float)`가 private이고 `IDamageable`이 아니다. 지금은 피해를 받을 방법이 없고 사망 처리도 없다. `OnHealthChanged(비율)` 이벤트만 있고, `EnemyHealthBar`(`UI/`)가 이를 구독한다.
- `IDamageable.TakeDamage(DamageInfo)`는 공격 쪽이 아는 계약이다. 플레이어 투사체(`PlayerAProjectile`)는 부모 방향으로 `IDamageable`을 찾아 한 번씩 피해를 준다.
- 조준 후보는 `ITargetable`(`AimPosition`, `IsTargetable`)과 `TargetRegistry`(켜질 때 `Register`, 꺼질 때 `Unregister`)가 맡는다. `TargetDummy` 주석은 "실제 적은 자기 스크립트에서 `ITargetable`을 구현하고 `Register`/`Unregister`만 부르면 된다"고 안내한다. `PlayerATarget`은 `IsTargetable`이 false가 되면 락온을 푼다.
- `EnemyStateMachine`은 `Idle`, `Alert`, `Chase`, `Attack` 상태를 enum으로 관리한다. 기존 상태 머신 설계는 "사망이 들어오면 상태 클래스 방식 전환을 재판단한다"고 적고 있다.
- 비활성화되면 진행 중인 공격을 정리하는 기능은 `EnemyMeleeAttack`에 이미 있다.

**미확인**: `EnemyTestScene`에서 `EnemyHealth` 컴포넌트를 찾지 못했다(씬 파일 검색 기준). 적 프리팹의 콜라이더 구성도 확인하지 못했다.

**새 제안**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 변경 | `EnemyHealth` (`IDamageable` 구현, 사망 판정과 알림) | `Enemy/` |
| 신규 | `TargetableEnemy` (`ITargetable` 구현, 조준 등록) | `Enemy/` |
| 변경 | `EnemyStateMachine` (`Dead` 상태 추가) | `Enemy/` |
| 유지 | `EnemyHealthBar`, `EnemyMeleeAttack`, `EnemyChase`, `EnemyPlayerDetector` | |

## 3. 클래스별 책임

### EnemyHealth (변경)
- **소유**: 최대 HP, 현재 HP, 사망 여부.
- **책임**
  - `IDamageable`로 피해를 받아 HP를 줄인다. 이미 죽었으면 무시한다.
  - HP가 바뀌면 비율을 알린다(기존 이벤트 유지).
  - HP가 0이 되는 순간 사망을 한 번만 알린다. 알림에는 죽은 적 자신이 포함되어, 무리·보상 쪽이 어느 적인지 알 수 있다.
  - 사망 여부를 읽을 수 있게 한다.
- **비책임**: 상태 전환, 조준 등록, 피격 반응·사망 연출, 사망 후 오브젝트 처리, 처치 집계.

### TargetableEnemy (신규, 적 프리팹마다)
- **소유**: 조준 위치(가슴 높이 오프셋).
- **책임**
  - 켜질 때 조준 후보로 등록하고 꺼질 때 해제한다.
  - 살아 있고 켜져 있는 동안만 조준 가능으로 답한다. 죽으면 후보에서 빠지고 플레이어의 락온이 풀린다.
- **비책임**: HP 관리, 사망 판정.

### EnemyStateMachine (변경)
- **상태 추가**: `Dead`. 켜져 있는 컴포넌트가 없다.
- **전이 추가**: 어느 상태에서든 `EnemyHealth`의 사망 알림을 받으면 `Dead`로 전환한다. `Dead`에서 나가는 전이는 없다.
- 사망 상태로 들어가면 진행 중인 감지 대기, 공격 준비 등이 모두 중단된다.
- **비책임**: 피해 계산, 사망 판정(`EnemyHealth`가 알려 줌).

### EnemyHealthBar (UI, 유지)
- 기존대로 HP 비율 변경을 구독해 표시한다. 사망 시 바를 숨기는 처리는 사망 연출 설계에서 정한다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class IDamageable
    class ITargetable
    class EnemyHealth
    class TargetableEnemy
    class EnemyStateMachine
    class EnemyHealthBar
    class TargetRegistry
    EnemyHealth ..|> IDamageable
    TargetableEnemy ..|> ITargetable
    TargetableEnemy --> EnemyHealth : 생존 여부 조회
    TargetableEnemy --> TargetRegistry : 등록 / 해제
    EnemyStateMachine --> EnemyHealth : 사망 알림 구독
    EnemyHealthBar --> EnemyHealth : HP 변경 구독
```

**승인된 설계 결정**
- 상태는 기존대로 enum으로 관리하고 `Dead`만 추가한다. `Dead`는 동작이 없고 어디서든 들어가는 종단 상태라서 상태 클래스 방식의 이득이 적다. 원거리·엘리트·숨김 상태가 더해져 분기가 복잡해질 때 다시 판단한다.
- 사망 판정은 `EnemyHealth`만 한다. 사망을 알리는 쪽과 받는 쪽(상태 머신, 조준, 무리·보상)은 서로를 모르고 `EnemyHealth`의 알림만 구독한다. 의존 방향은 모두 `→ EnemyHealth`다.
- 처치 신호의 중복 방지는 `EnemyHealth`가 사망 여부를 가진 것으로 보장한다. 사망 뒤 피해는 무시하므로 같은 명중이 여러 번 들어와도 알림은 한 번이다.
- 일반 명중은 상태를 바꾸지 않는다. 중단이 필요한 경우(속성 폭발, 패링, 그로기)는 해당 설계에서 상태 머신에 새 전이로 추가한다.
- 조준 등록은 `EnemyHealth`와 분리해 `TargetableEnemy`가 맡는다. 피해를 받는 일과 조준 후보가 되는 일은 다른 책임이고, 나중에 엘리트·보스가 다른 조준 위치를 쓸 수 있다.
- 사망한 적의 오브젝트는 파괴하지 않고 `Dead` 상태로 남긴다. 재등장·체크포인트 복귀 시 적 상태 복원 작업이 죽은 적을 되살릴 수 있어야 하기 때문이다. 사망 후 숨김이나 풀링은 연출 설계에서 정한다.
- 피해 정보는 지금 `DamageInfo`의 피해량만 쓴다. 공격 주체는 기존 `Source`로 이미 전달된다. 속성 정보와, 교체 잔류 공격 구분(기획 7-4절)에 `Source` 외의 정보가 필요한지는 플레이어 담당과 별도로 합의하며, 이번 설계의 범위가 아니다.

**미결정 사항 (Level 2에서 결정)**
- 사망 시 콜라이더·`NavMeshAgent`를 끌지 여부와 담당 클래스. 콜라이더가 남아 있으면 죽은 적이 플레이어 투사체를 막을 수 있다.
- 사망 알림의 구체적 형태(이벤트 시그니처)와 무리·보상 쪽 구독 방식. 안광희 담당과 맞춘다.
- 시작 HP 설정 위치, 사망 알림과 `EnemyHealthBar` 처리 순서.
