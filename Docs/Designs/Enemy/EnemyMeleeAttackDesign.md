# 일반 근접 적 공격 설계

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「상세 기획서」 9-2, 9-6절

## 1. 기능 개요 및 요구사항

- **목적**: 추적하던 일반 근접 적이 공격 거리에 들어오면 예고 후 한 번 타격하고, 빈틈을 거쳐 다시 추적으로 돌아간다.
- **공격 한 번의 흐름**: 예고(준비 동작) → 타격 → 빈틈 순서이며, 최대 1타 패턴이다.
- **방향 고정**: 예고를 시작하는 순간 현재 대상 방향을 한 번만 읽어 고정한다. 예고와 타격 중에는 다시 읽지 않는다. 캐릭터를 교체해도 진행 중인 공격의 방향은 바뀌지 않는다.
- **타격**: 타격 시점에 고정 방향의 유효 범위 안에 있는 플레이어에게 피해를 한 번 준다.
- **패링 없음**: 일반 마물에는 패링 구간이 없고 회피로만 대응한다. 패링 신호는 보내지 않는다.
- **중단 규칙(초기 검증안)**: 일반 명중은 공격 준비를 중단시키지 않는다.
- **초기값(조정 대상)**: 예고 약 0.7초, 타격 약 0.15초, 빈틈 약 0.6초, 공격 쿨타임 약 1초, 시작 지연 0.3초(고정값, 무작위 아님). 모두 Inspector에서 바꿀 수 있는 데이터로 둔다.
- **제외 범위**: 원거리 공격(투사체, 후퇴 — [EnemyRangedAttackDesign.md](./EnemyRangedAttackDesign.md) 참고), 엘리트의 패링 가능 패턴, 적의 피격·사망 처리, 공격 애니메이션과 VFX 제작.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `EnemyStateMachine`은 `Idle`, `Alert`, `Chase` 세 상태를 enum으로 관리하고 컴포넌트를 켜고 끈다. `Chase`에서 나가는 전이는 없다.
- `EnemyChase`는 `_attackRange`를 `NavMeshAgent` 정지 거리로 쓴다. "공격 거리 안인지" 알려 주는 기능은 아직 없다. 기존 추적 설계에서 공격 구현 때 추가하기로 정해 둔 항목이다.
- `EnemyPlayerDetector.CurrentTarget`이 유효 대상(생존, 활성, 조작 중)을 주고, 없으면 `null`이다.
- 피해 전달 계약은 `IDamageable.TakeDamage(DamageInfo)`이고, `DamageInfo`에는 `Amount`, `Point`, `Direction`, `Source`가 있다.
- 플레이어 A의 입구는 `PlayerAHurtbox`다. 회피 무적, 피격 후 무적, 체력 차감을 스스로 판정하며 적은 이를 알 필요가 없다. 이 클래스 주석에 따르면 적의 피해 대상 레이어에 플레이어 콜라이더 레이어가 들어 있어야 공격이 도달한다.
- 플레이어 B 쪽에서는 `IDamageable`을 구현한 클래스를 찾지 못했다(`Assets/01_Scripts` 검색 기준).
- `EnemyHealth.TakeDamage`는 private이고 `IDamageable`이 아니다. 피격·사망 설계에서 다룬다.

**미확인**: 적 프리팹의 Animator와 공격 모션 구성, 씬 NavMesh 베이크 여부, 플레이어 콜라이더 레이어.

**새 제안**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 신규 | `EnemyMeleeAttack` | `Enemy/` |
| 변경 | `EnemyStateMachine` (`Attack` 상태 추가, 전이 2개) | `Enemy/` |
| 변경 | `EnemyChase` ("공격 거리 안인가" 조회 추가) | `Enemy/` |
| 유지 | `EnemyPlayerDetector` | `Enemy/` |

## 3. 클래스별 책임

### EnemyMeleeAttack (신규, 근접 적 프리팹마다)
- **소유**: 예고·타격·빈틈 시간, 타격 범위(도달 거리와 폭), 피해량, 피해 대상 레이어, 공격 쿨타임, 고정한 공격 방향.
- **책임**
  - 켜지면 공격을 시작한다. 시작 순간에 현재 대상 방향을 한 번 읽어 고정한다. 대상이 없으면 공격하지 않고 바로 끝낸다.
  - 예고 → 타격 → 빈틈 순서로 진행한다.
  - 타격 시점에 고정 방향의 범위 안 플레이어에게 `IDamageable`로 피해를 한 번만 준다.
  - 공격 단계가 바뀔 때와 공격이 끝났을 때 알린다. 애니메이션과 연출이 이를 구독한다.
  - 공격이 끝난 뒤 쿨타임이 끝났는지를 읽을 수 있게 한다.
  - 도중에 꺼지면 진행 중인 공격을 피해 없이 정리한다.
- **비책임**: 접근 이동, 공격을 시작할 시점 결정(상태 머신이 판단), 회피와 무적 판정(플레이어 `PlayerAHurtbox`가 맡음), 피격 모션, 패링 신호.

### EnemyChase (변경)
- 기존 책임(접근, 정지, 대상 변경 반영)에 더해, 공격 거리 안에 있는지를 다른 클래스가 읽을 수 있게 한다.
- 공격 거리 값은 지금처럼 `EnemyChase`가 소유한다. 접근 정지 거리와 같은 값이라 한 곳에서 관리한다.
- 비책임: 공격 시작 결정, 공격 수행.

### EnemyStateMachine (변경)
- **상태 추가**: `Attack`. 켜져 있는 컴포넌트는 `EnemyMeleeAttack`뿐이다.

  | 상태 | 켜져 있는 컴포넌트 |
  |---|---|
  | 대기 | `EnemyPlayerDetector` |
  | 감지 | 없음 |
  | 추적 | `EnemyChase` |
  | 공격 | `EnemyMeleeAttack` |

- **전이 추가**
  - 추적 → 공격: 공격 거리 안이고 공격 쿨타임이 끝났을 때.
  - 공격 → 추적: 공격이 끝났다는 알림을 받았을 때.
- 상태 변경 알림은 기존 방식대로 낸다.
- 비책임: 공격의 단계(예고, 타격, 빈틈) 진행. 이는 `EnemyMeleeAttack` 내부 일이다.

### EnemyPlayerDetector (유지)
- 공격에서 방향을 읽을 대상도 여기서 얻는다. 대상 유효성 규칙은 여전히 이 클래스만 가진다.

### 플레이어 쪽 (이 설계 범위 밖, 연동 전제)
- 플레이어 A는 `PlayerAHurtbox`가 이미 `IDamageable`을 구현한다. 플레이어 B는 구현 클래스가 확인되지 않아 담당자(조규혁)와 확인이 필요하다.
- 교체로 퇴장 중인 캐릭터의 무적은 플레이어 쪽에서 처리한다. 적은 맞았는지만 전달한다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EnemyStateMachine
    class EnemyChase
    class EnemyMeleeAttack
    class EnemyPlayerDetector
    class IDamageable
    EnemyStateMachine --> EnemyChase : 활성화 / 공격 거리 조회
    class IEnemyAttack
    EnemyStateMachine --> IEnemyAttack : 활성화 / 쿨타임·종료 알림
    IEnemyAttack <|.. EnemyMeleeAttack
    EnemyMeleeAttack --> EnemyPlayerDetector : 시작 시 대상 방향 1회 조회
    EnemyMeleeAttack ..> IDamageable : 타격 시 피해 전달
```

**승인된 설계 결정**
- 상태는 기존대로 enum으로 관리하고 `Attack` 하나만 추가한다. 상태가 4개이고 컴포넌트를 켜고 끄는 것으로 충분하다. 사망·숨김 상태까지 들어올 때 상태 클래스 방식 전환을 다시 판단한다.
- 공격 단계(예고, 타격, 빈틈)는 `EnemyMeleeAttack` 안에서 관리한다. 단계는 공격 한 번 안에서만 의미가 있고, 상태 머신이 단계마다 컴포넌트를 켜고 끌 이유가 없다.
- 공격 시작 결정은 상태 머신이 한다. `EnemyChase`는 "거리 안인가"에 답만 하고, `EnemyMeleeAttack`은 "쿨타임이 끝났는가"에 답만 한다. 두 컴포넌트 모두 상태 머신의 존재를 모른다. 기존 의존 방향(상태 머신 → 하위 컴포넌트)을 유지한다.
- 피해는 `IDamageable` 계약만 사용한다. 적은 플레이어 클래스(`PlayerAHurtbox`)를 직접 알지 않는다. 의존 방향은 `Enemy → IDamageable`이다.
- 방향 고정은 `EnemyMeleeAttack`이 공격 시작 시 한 번만 대상을 읽는 것으로 지킨다. 이후 대상이 바뀌어도 읽지 않는다.
- 공격 단계 변경 알림은 애니메이션과 연출이 구독하는 용도다. 공격 로직은 애니메이션 이벤트에 의존하지 않고 시간 데이터로 진행한다. 실제 모션이 확정되면 타격 시점만 모션에 맞춰 조정한다(기획 14-3).
- 상태 머신과 애니메이션이 의존하는 공통 공격 계약은 `IEnemyAttack` 인터페이스로 분리하고 `EnemyMeleeAttack`이 이를 구현한다([EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md)). 공통 기반 클래스는 만들지 않으며, 엘리트의 패링 패턴 등 두 번째 구현체에서 중복이 드러날 때 정리한다.

**미결정 사항 (Level 2에서 결정)**
- 공격 거리 판정 방식(직선거리 기준, 정지 거리와의 여유값)과 타격 범위의 구체적 모양.
- "추적 → 공격" 전이를 상태 머신이 매 프레임 확인할지, `EnemyChase`가 알림을 줄지.
- 시작 지연(0~0.3초)을 적용하는 위치.
- 예고 중 적의 몸 방향 회전 처리와 `NavMeshAgent` 정지 방식.
- 피해 대상 레이어(플레이어 콜라이더 레이어 확인 후 결정).
- `EnemyChase`가 `Awake`에서 스스로 꺼지는 기존 동작의 정리(기존 미결정 항목과 동일).
