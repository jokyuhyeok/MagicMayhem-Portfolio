# 적 공격 컴포넌트 인터페이스 설계

**설계 수준: Level 1** (클래스 책임 중심)

관련 설계: [EnemyMeleeAttackDesign.md](./EnemyMeleeAttackDesign.md), [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md), [EnemyAnimationDesign.md](./EnemyAnimationDesign.md)

## 1. 기능 개요 및 요구사항

- **목적**: 적의 상태 머신과 애니메이션 컨트롤러가 근접 공격 구현체(`EnemyMeleeAttack`)가 아니라 공통 계약에만 의존하게 한다. 이후 원거리 등 다른 공격 구현체를 같은 자리에 붙일 수 있게 하는 것이 목적이다.
- **동작 불변**: 기존 근접 적의 동작(감지 → 추적 → 근접 공격 → 추적 복귀)은 그대로여야 한다. 이번 변경은 계약 추출과 참조 교체에 한정한다.
- **제외 범위**: 원거리 공격 구현([EnemyRangedAttackDesign.md](./EnemyRangedAttackDesign.md)에서 다룸), 공격 사거리 판정의 일반화, 공격 구현체 공통 부모 클래스, 연출(`EnemyMeleeAttackVfx`)의 일반화.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조** (`Assets/01_Scripts/Enemy` 코드 기준)
- `EnemyMeleeAttack`은 이미 공통 계약에 해당하는 공개 멤버를 갖고 있다: 공격 가능 여부(`CanAttack`), 단계 변경 알림(`OnPhaseChanged`), 종료 알림(`OnFinished`). 공격의 시작과 중단은 컴포넌트의 `enabled` 토글로 이루어진다.
- 공격 단계 열거형 `EnemyAttackPhase`(Windup, Strike, Recovery)는 `EnemyMeleeAttack`과 같은 파일에 선언되어 있다.
- 구현체에 직접 의존하는 곳은 세 군데다.
  - `EnemyStateMachine`: `CanAttack`, `OnFinished`, `enabled`를 사용하고 `RequireComponent`로 `EnemyMeleeAttack`을 요구한다.
  - `EnemyAnimationController`: `OnPhaseChanged`만 구독하고 `RequireComponent`로 `EnemyMeleeAttack`을 요구한다.
  - `EnemyMeleeAttackVfx`: `OnPhaseChanged`, `OnFinished`, `enabled`를 사용한다. 근접 전용 연출이다.
- 공격 진입 사거리는 `EnemyChase`가 판단한다(`IsInAttackRange`). 공격 컴포넌트는 관여하지 않는다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 신규 | `IEnemyAttack` | `Enemy/` |
| 이동 (선언 위치만 변경) | `EnemyAttackPhase` | `Enemy/` (별도 파일) |
| 변경 | `EnemyMeleeAttack` (`IEnemyAttack` 구현) | `Enemy/` |
| 변경 | `EnemyStateMachine` (`IEnemyAttack`으로 조회) | `Enemy/` |
| 변경 | `EnemyAnimationController` (`IEnemyAttack`으로 조회) | `Enemy/` |
| 유지 | `EnemyMeleeAttackVfx` (구체 타입 유지) | `Enemy/` |

## 3. 클래스별 책임

### IEnemyAttack (신규 인터페이스)
- 상태 머신, 애니메이션 컨트롤러가 공격 구현체와 주고받는 최소 계약이다. 다음을 보장한다.
  - **공격 가능 여부**: 지금 새 공격을 시작할 수 있는지(쿨타임 등) 읽을 수 있다.
  - **단계 변경 알림**: 공격 단계가 바뀔 때 새 단계와 함께 알린다.
  - **종료 알림**: 모든 단계를 마쳤을 때와, 대상이 없어 단계 진행 없이 즉시 끝난 때 알린다. 외부에서 컴포넌트를 꺼 중단한 경우는 알리지 않는다. 상태 머신이 이 알림으로 추적에 복귀하므로, 구현체는 어떤 자연 종료에서도 이 알림을 빠뜨려서는 안 된다.
  - **활성화 스위치**: 컴포넌트가 켜지면 공격이 시작되고 꺼지면 중단된다. `MonoBehaviour`의 `enabled`가 이를 겸하므로 인터페이스에 선언만 한다.
- **계약에 넣지 않는 것**: 피해량, 판정 범위, 타이밍 값, 대상 획득. 모두 구현체 내부 책임이다.

### EnemyAttackPhase (파일 분리)
- 공격 단계(예고, 타격, 빈틈)를 나타낸다. 특정 구현체에 속하지 않으므로 `EnemyMeleeAttack` 파일에서 분리한다. 단계 의미는 원거리(조준, 발사, 후딜)에도 맞아 그대로 공유한다.

### EnemyMeleeAttack (변경)
- `IEnemyAttack`의 첫 구현체가 된다. 판정, 타이밍, 쿨타임, 방향 고정 등 기존 책임은 바뀌지 않는다.

### EnemyStateMachine (변경)
- 공격 구현체를 `IEnemyAttack`으로 조회해 사용한다. 어떤 종류의 공격인지 알지 못한다.
- 구체 타입을 요구하던 `RequireComponent`는 없앤다.

### EnemyAnimationController (변경)
- 같은 방식으로 `IEnemyAttack`을 조회해 단계 변경 알림만 구독한다. `RequireComponent`는 같은 이유로 없앤다.

### EnemyMeleeAttackVfx (유지)
- 근접 공격 전용 연출이므로 `EnemyMeleeAttack` 구체 타입 참조를 유지한다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class IEnemyAttack {
        <<interface>>
    }
    class EnemyMeleeAttack
    class EnemyStateMachine
    class EnemyAnimationController
    class EnemyMeleeAttackVfx
    IEnemyAttack <|.. EnemyMeleeAttack
    EnemyStateMachine ..> IEnemyAttack : 가능 여부 / 종료 / 활성화
    EnemyAnimationController ..> IEnemyAttack : 단계 구독
    EnemyMeleeAttackVfx ..> EnemyMeleeAttack : 단계·종료 구독
```

**승인된 설계 결정**
- **인터페이스 방식을 쓴다.** 공통 구현이 아직 없어 추상 기반 클래스로 얻을 것이 없고, 기존 `enabled` 토글 구조에는 인터페이스와 `MonoBehaviour`의 조합이 가장 단순하다. 두 번째 구현체에서 중복이 실제로 드러나면 그때 기반 클래스를 도입하며, 이때도 인터페이스는 유지한다. 이는 `EnemyMeleeAttackDesign`의 "근거 없는 공통 공격 추상화는 만들지 않는다" 결정을, 원거리 공격이라는 근거가 생겼으므로 계약 수준까지만 갱신한 것이다.
- **조회는 같은 오브젝트의 컴포넌트 조회로 한다.** 적 프리팹에는 `IEnemyAttack` 구현체가 하나 붙어 있다는 점을 올바른 프리팹 구성의 전제 조건(구성 계약)으로 신뢰하고, 런타임 방어 처리는 두지 않는다. 대신 `RequireComponent`로 강제할 수 없는 이 계약의 누락은 `EnemyStateMachine`과 `EnemyAnimationController`의 Inspector 에러 박스(Odin `InfoBox`)로 에디터에서 드러낸다. 상태 머신의 `IEnemyPositioner` 요구([EnemyKitingDesign.md](./EnemyKitingDesign.md))도 같은 방식이다.
- **`EnemyPlayerDetector` 요구는 구현체가 가진다.** 대상 획득은 계약 밖이므로 `EnemyMeleeAttack`의 기존 `RequireComponent(EnemyPlayerDetector)`를 유지한다.
- **의존 방향은 `EnemyStateMachine`, `EnemyAnimationController` → `IEnemyAttack` ← 구현체**이다. 기존 방향(상태 머신 → 하위 컴포넌트, 표현 쪽 → 알림을 내는 쪽)을 유지한다.

**미결정 사항 (후속에서 결정)**
- ~~공격 사거리의 소유~~: 확정됨. 사거리는 위치 잡기 컴포넌트(근접 `EnemyChase`, 원거리 `EnemyKiting`)가 각자 소유하고 공격 구현체는 사거리를 모른다. [EnemyKitingDesign.md](./EnemyKitingDesign.md) 참고.
- **연출 일반화**: `EnemyMeleeAttackVfx`를 `IEnemyAttack` 기반으로 일반화할지는, 연출을 공유할 두 번째 공격이 생길 때 결정한다.

**성공 조건**
- `EnemyStateMachine`, `EnemyAnimationController`에 `EnemyMeleeAttack` 구체 타입 참조가 남지 않는다.
- 기존 `Squif_A`의 감지 → 추적 → 근접 공격 흐름이 `EnemyTestScene`에서 이전과 동일하게 동작한다.
