# 적 원거리 위치 잡기(EnemyKiting) 설계

**설계 수준: Level 1** (클래스 책임 중심)

관련 설계: [EnemyChaseDesign.md](./EnemyChaseDesign.md), [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md), [EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md)

## 1. 기능 개요 및 요구사항

- **목적**: 원거리 적이 공격 거리 밖에서는 접근하고, 대상이 너무 가까우면 한 번 후퇴한 뒤 공격하도록 위치를 잡는다.
- **주기**: 접근 → (필요하면) 후퇴 1회 → 원거리 공격 1회 → 다시 추적으로 돌아가 반복한다. 후퇴 횟수를 세거나 상한을 두지 않는다. 공격이 끝나 추적 상태가 되면 위치 잡기 컴포넌트가 다시 켜지므로 주기가 자연스럽게 반복된다.
- **후퇴 조건**: 대상이 후퇴 범위 안에 있을 때만 후퇴한다. 후퇴 범위 밖이고 공격 거리 안이면 후퇴 없이 바로 공격 가능하다.
- **후퇴 후 즉시 공격**: 후퇴를 마치면 대상과의 거리와 관계없이 공격 가능 신호를 낸다. 이후 공격 시작은 상태 머신이 공격 쿨타임만 확인하고 바로 진행한다.
- **설정값 제약**: 후퇴 거리는 (공격 범위 − 후퇴 범위)보다 작아야 한다. 후퇴 범위 안(대상까지 거리 d < 후퇴 범위)에서 후퇴 거리 r만큼 물러나면 d + r < 공격 범위이므로, 후퇴 중 대상 위치가 변하지 않는다면 후퇴 후에도 공격 거리 안에 있기 때문이다. 이 제약은 후퇴 중 대상이 이동하거나 교체되는 경우까지 보장하지 않으며, 그래도 후퇴를 마치면 거리와 관계없이 공격 가능 신호를 낸다.
- **근접 불변**: 근접 적(`EnemyChase`)의 동작은 바뀌지 않는다.
- **제외 범위**: 원거리 공격(투사체) 구현, 후퇴 연출·애니메이션, 지형 회피 전략의 고도화.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조** (`Assets/01_Scripts/Enemy` 코드 기준)
- `EnemyChase`는 `_attackRange`를 `NavMeshAgent` 정지 거리로 쓰고, `IsInAttackRange`로 "공격 거리 안인지"를 제공한다. 대상은 `EnemyPlayerDetector.CurrentTarget`에서 얻는다. 켜졌을 때만 동작하며 `Awake`에서 스스로 꺼진다.
- `EnemyStateMachine`은 추적 컴포넌트를 `EnemyChase` 구체 타입으로 들고 있고(`RequireComponent` 포함), 추적 상태에서 `enabled`와 `IsInAttackRange`를 쓴다. 추적 상태에서 `CanAttack`과 `IsInAttackRange`가 모두 참이면 공격 상태로 전이한다. 공격이 끝나면 추적 상태로 돌아가 추적 컴포넌트를 다시 켠다.
- 기존 설계 문서가 "원거리 마물의 후퇴 거리 확보"를 별도 설계로 미뤄 두었고, [EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md)가 "공격 사거리의 소유"를 미결정으로 남겨 두었다. 이번 설계가 두 항목을 확정한다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 신규 | `IEnemyPositioner` | `Enemy/` |
| 신규 | `EnemyKiting` | `Enemy/` |
| 변경 (인터페이스 구현 추가) | `EnemyChase` | `Enemy/` |
| 변경 (`IEnemyPositioner`로 조회) | `EnemyStateMachine` | `Enemy/` |
| 유지 | `EnemyPlayerDetector` | `Enemy/` |

## 3. 클래스별 책임

### IEnemyPositioner (신규 인터페이스)
- 상태 머신이 추적 상태에서 위치 잡기 컴포넌트와 주고받는 최소 계약이다. 다음 두 가지만 보장한다.
  - **활성화 스위치**: 컴포넌트가 켜지면 위치 잡기를 시작하고 꺼지면 멈춘다. `MonoBehaviour`의 `enabled`가 이를 겸하므로 인터페이스에 선언만 한다.
  - **공격 가능 신호**: 지금 공격을 시작해도 되는 위치인지 읽을 수 있다.
- 계약에 넣지 않는 것: 이동 방식, 거리 값, 대상 획득.

### EnemyKiting (신규, 원거리 적 프리팹마다)
- **소유**: 공격 거리, 후퇴 범위, 후퇴 거리. `NavMeshAgent` 참조. 현재 주기에서 후퇴를 이미 마쳤는지 여부(켜질 때마다 초기화되는 일시 상태).
- **책임**
  - 켜져 있는 동안 대상이 공격 거리 밖이면 접근한다.
  - 대상이 후퇴 범위 안이면 NavMesh 위의 후퇴 지점으로 한 번 후퇴한다.
  - 후퇴를 마쳤거나, 후퇴가 필요 없는 거리에서 공격 거리 안이면 공격 가능 신호를 참으로 낸다.
  - 후퇴 지점을 구하지 못하면 후퇴를 마친 것으로 보고 공격 가능 신호를 낸다.
  - 대상이 없으면 제자리에 멈춘다.
  - 설정값 제약(후퇴 거리 < 공격 범위 − 후퇴 범위)을 어기면 에디터에서 드러낸다.
- **비책임**: 발견 판정, 활성화 시점(상태 머신이 결정), 공격 수행과 쿨타임, 대상 유효성 판정(`EnemyPlayerDetector`), 후퇴 연출.

### EnemyChase (변경)
- 동작은 그대로 두고 `IEnemyPositioner`를 구현한다. 공격 거리를 계속 소유한다.

### EnemyStateMachine (변경)
- 추적 상태의 컴포넌트를 `IEnemyPositioner`로 조회해 켜고 끄며, 공격 가능 신호를 읽는다. 어느 구현체인지 알지 못한다.
- `EnemyChase` 구체 타입에 대한 `RequireComponent`는 제거한다.
- 상태와 전이 규칙은 바뀌지 않는다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class IEnemyPositioner {
        <<interface>>
    }
    class EnemyChase
    class EnemyKiting
    class EnemyStateMachine
    class EnemyPlayerDetector
    IEnemyPositioner <|.. EnemyChase
    IEnemyPositioner <|.. EnemyKiting
    EnemyStateMachine ..> IEnemyPositioner : 활성화 / 공격 가능 신호
    EnemyChase --> EnemyPlayerDetector : 대상 조회
    EnemyKiting --> EnemyPlayerDetector : 대상 조회
```

**승인된 설계 결정**
- **별도 컴포넌트로 둔다.** `EnemyChase`에 모드를 넣지 않고 원거리용 `EnemyKiting`을 새로 둔다. 근접 회귀 위험이 적고, 근접과 원거리가 각자의 거리 값을 소유한다.
- **상태 머신은 `IEnemyPositioner` 인터페이스로 연결한다.** `IEnemyAttack`과 같은 방식이라 상태 머신이 구체 타입을 모르게 되고, 프리팹에는 둘 중 하나만 붙으므로 분기 코드가 필요 없다. 멤버가 둘뿐이고 구현체가 이미 둘이라는 근거가 있다.
- **공격 거리는 위치 잡기 컴포넌트가 소유한다.** 공격 구현체는 사거리를 모른다. [EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md)의 "공격 사거리의 소유" 미결정 항목을 이렇게 확정한다.
- **공격 가능 신호의 의미.** 공격 거리 안이면서 후퇴가 필요 없는 거리일 때, 또는 후퇴를 마쳤을 때 참이다. 단순히 "공격 거리 안"으로 정의하면 후퇴가 필요한 거리에서도 신호가 참이 되어 후퇴 도중 공격에 들어가므로 쓰지 않는다.
- **후퇴 횟수 상한은 두지 않는다.** 후퇴를 마쳤다는 사실이 곧 공격 가능 신호이고, 공격이 끝나 컴포넌트가 다시 켜질 때 후퇴 완료 여부가 초기화된다.
- **후퇴가 막힌 경우의 책임**은 `EnemyKiting`이 진다. 후퇴 지점을 못 구하면 후퇴를 마친 것으로 처리하여 제자리에서 멈춰 서지 않게 한다.
- **의존 방향**은 `EnemyStateMachine → IEnemyPositioner ← 구현체`, `구현체 → EnemyPlayerDetector`로 기존(상태 머신 → 하위 컴포넌트)과 같다.

**성공 조건**
- `EnemyStateMachine`에 `EnemyChase` 구체 타입 참조가 남지 않고, 근접 적의 동작이 이전과 같다.
- `EnemyKiting`을 붙인 적이 공격 거리 밖에서 접근하고, 후퇴 범위 안에서 한 번 후퇴한 뒤 공격하며, 공격 후 같은 순서를 반복한다.

**미결정 사항 (Level 2에서 결정)**
- 후퇴 지점 계산 방식, 목적지 갱신 주기, 정지 거리 연결.
- 후퇴 중 대상을 바라볼지, 이동 방향으로 돌아설지. `NavMeshAgent` 회전 설정과 이동 애니메이션 연결에 영향을 준다.
