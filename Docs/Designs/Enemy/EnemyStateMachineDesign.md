# 적 상태 머신 설계

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「상세 기획서」 9-1절 기본 흐름(대기 → 발견 → 접근/거리 확보 → …) 중 앞부분

## 1. 기능 개요 및 요구사항

- **목적**: 적의 행동 단계를 하나의 상태 머신이 관리하고, 상태에 따라 감지와 추적 컴포넌트를 켜고 끈다.
- **상태**: **대기 → 감지 → 추적** 세 가지.
  - **대기**: 플레이어를 찾는다.
  - **감지**: 발견 연출(머리 위 빨간 !) 구간이다. 이동하지 않는다.
  - **추적**: 현재 조작 중인 생존 캐릭터에게 접근한다.
- **전이**
  - 대기 → 감지: 플레이어를 발견하면 전환한다.
  - 감지 → 추적: 감지 지속 시간이 끝나면 전환한다.
  - 추적에서 나가는 전이는 없다. 구역 이탈 후 복귀는 기획 미정이다.
- **제외 범위**: 공격, 공격 준비, 빈틈, 사망, 숨김·등장 상태. (공격 상태 추가와 공격 구현체에 대한 의존은 [EnemyMeleeAttackDesign.md](./EnemyMeleeAttackDesign.md), [EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md)를 따른다. 상태 머신은 공격을 `IEnemyAttack`으로만 안다. 추적 상태의 컴포넌트도 `IEnemyPositioner`로만 알며, 근접의 `EnemyChase`와 원거리의 `EnemyKiting`이 이를 구현한다. [EnemyKitingDesign.md](./EnemyKitingDesign.md) 참고.)

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `EnemyPlayerDetector`(`Enemy/`): 발견을 한 번 알리고, 발견 후에는 판정을 멈춘다. 추적 대상 제공은 발견 이후에도 계속한다.
- `EnemyChase`(`Enemy/`): 켜져 있는 동안 현재 대상에게 `NavMeshAgent`로 접근한다. 현재는 `Awake`에서 스스로 꺼진다.
- `EnemyChaseActivator`(`Enemy/`): 상태 머신이 생기기 전까지 쓰는 임시 연결이다. 발견 알림 뒤 지정 시간을 기다렸다가 `EnemyChase`를 켠다.
- `EnemyAlertPresenter`(`UI/`): `EnemyPlayerDetector`의 발견 알림을 구독해 !를 일정 시간 표시한다. 표시 시간 값을 따로 가진다.
- 기존 패턴: `Enemy` 쪽이 이벤트를 내보내고 `UI` 쪽이 구독해 표시한다.

**새 제안**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 신규 | `EnemyStateMachine` | `Enemy/` |
| 변경 (구독 대상 교체) | `EnemyAlertPresenter` | `UI/` |
| 삭제 (상태 머신이 대체) | `EnemyChaseActivator` | `Enemy/` |
| 유지 | `EnemyPlayerDetector`, `EnemyChase` | `Enemy/` |

## 3. 클래스별 책임

### EnemyStateMachine (신규, 적 프리팹마다)
- **소유**: 현재 상태(대기·감지·추적), 감지 상태 지속 시간.
- **책임**
  - 시작할 때 대기 상태에 들어간다.
  - 상태가 바뀔 때마다 그 상태에 필요한 컴포넌트만 켜고 나머지는 끈다.

    | 상태 | 켜져 있는 컴포넌트 |
    |---|---|
    | 대기 | `EnemyPlayerDetector` |
    | 감지 | 없음 |
    | 추적 | `EnemyChase` |

  - `EnemyPlayerDetector`의 발견 알림을 받으면 대기에서 감지로 전환한다.
  - 감지 지속 시간이 지나면 감지에서 추적으로 전환한다.
  - 상태가 바뀌었음을 알린다(바뀐 뒤의 상태 포함).
- **비책임**: 발견 판정, 추적 동작, 연출 표시, 대상 유효성 판정.

### EnemyPlayerDetector (유지)
- 발견 판정과 추적 대상 제공을 맡는다. 상태 머신의 존재를 모르고, 발견 알림만 내보낸다.

### EnemyChase (유지)
- 켜져 있는 동안 추적한다. 상태 머신의 존재를 모르며, 대상은 `EnemyPlayerDetector`에서 얻는다.

### EnemyAlertPresenter (변경)
- `EnemyPlayerDetector`의 발견 알림 대신 `EnemyStateMachine`의 상태 변경을 구독한다.
- 감지 상태에 들어가면 !를 표시하고, 감지 상태에서 나가면 숨긴다. 표시 시간 값은 더 이상 갖지 않는다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EnemyStateMachine
    class EnemyPlayerDetector
    class EnemyChase
    class EnemyAlertPresenter
    EnemyStateMachine --> EnemyPlayerDetector : 활성화 / 발견 알림 구독
    EnemyStateMachine --> EnemyChase : 활성화
    EnemyChase --> EnemyPlayerDetector : 현재 대상 조회
    EnemyAlertPresenter --> EnemyStateMachine : 상태 변경 구독
```

**승인된 설계 결정**
- 상태는 `EnemyStateMachine` 하나가 enum으로 관리한다. 상태 클래스 방식은 쓰지 않는다. 3상태에서는 클래스가 하나라 단순하고, 기존 컴포넌트를 켜고 끄는 역할이면 충분하기 때문이다. 상태가 늘어 복잡해지면(공격, 사망, 숨김) 상태 클래스 방식으로 바꾼다.
- 상태 전환과 컴포넌트 활성화는 `EnemyStateMachine`만 한다. `EnemyPlayerDetector`와 `EnemyChase`는 상태 머신을 알지 못한다. 다만 `EnemyChase`는 추적 대상을 얻기 위해 기존대로 `EnemyPlayerDetector`에 의존한다.
- 감지 상태 지속 시간은 `EnemyStateMachine`이 소유한다. `EnemyAlertPresenter`는 상태 변경을 구독해 표시하므로 시간 값이 한 곳으로 모인다. 의존 방향은 `UI → Enemy`로 기존 구독 패턴과 같다.
- `EnemyChaseActivator`는 상태 머신이 같은 일을 하므로 삭제한다.
- 추적 상태에는 종료 전이를 두지 않는다. 한 번 발견한 적은 계속 추격한다는 기존 감지 설계를 따른다.
- 추적 중 대상이 없을 때(자동 교체 공백, 전멸) 제자리 정지는 `EnemyChase`가 처리한다. 상태 머신은 관여하지 않는다.

**미결정 사항 (Level 2에서 결정)**
- `EnemyChase`가 `Awake`에서 스스로 꺼지는 동작, `EnemyPlayerDetector`가 발견 후 스스로 꺼지는 동작을 상태 머신의 활성화 제어와 어떻게 정리할지.
- 감지 지속 시간의 기본값(현재 임시 연결 기준 0.5초).
