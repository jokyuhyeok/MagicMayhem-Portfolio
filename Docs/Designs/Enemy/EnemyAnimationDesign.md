# 적 애니메이션 연결 설계

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「상세 기획서」 9-6절, 14-1절(상황별 피드백), 14-3절(모션을 먼저 선정하고 판정 시점을 맞춤)

## 1. 기능 개요 및 요구사항

- **목적**: 적의 상태와 공격 단계에 맞춰 모델의 애니메이션을 재생한다. 애니메이션은 표현만 맡고, 상태·공격·피해 판정은 애니메이션에 의존하지 않는다(기존 결정 유지).
- **모션 매핑**

  | 상황 | 재생 모션 |
  |---|---|
  | 정지 (대기, 감지, 공격 후 범위 안, 쿨타임 대기, 대상 없음) | Idle |
  | 이동 중 | Move |
  | 공격 모션을 거는 공격 단계 (기본은 예고 시작, 다람쥐는 타격) | Attack (한 번 재생하고 Idle로 돌아간다) |
  | 피격 | Damage (공격 중에도 즉시, 끝나면 Idle) |
  | 사망 | Die (마지막 프레임에 머문다) |
- **피격 모션 규칙**: 피해를 받으면 상태와 관계없이 즉시 Damage 모션을 재생한다. 공격 로직은 피격으로 끊기지 않으므로(기획 9-6 초기 검증안), 공격 중 피격하면 모션은 Damage인데 타격과 피해는 예정대로 일어난다. 현재 일반 적에 한해 이 불일치를 받아들인다.
- **모션 시간은 코드에 두지 않는다**: 모션이 언제 끝나고 어디로 돌아가는지는 컨트롤러(Animator)의 전환 조건과 종료 시간으로 정한다.
- **제외 범위**: 모션 자체 제작, 타격 판정의 애니메이션 이벤트 연동, 공격 로직 시간의 변경(모션은 거는 단계를 고르는 것으로만 맞춘다), 엘리트·보스·원거리 적의 모션, 사망 후 오브젝트 정리. 엘리트·보스는 공격 중 피격해도 공격 모션을 유지해야 하지만, 해당 몬스터를 구현할 때 다루며 이번 설계에서는 고려하지 않는다.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `Enemy/`에는 모델 애니메이션을 제어하는 코드가 없었다. 모델은 `Enemy_FireSquif.prefab`의 `Model`에 `Animator`가 있다.
- 기존 컨트롤러 `Squif_Animations_Check`(ThirdParty)는 `animation`(Int) 하나로 모든 전환을 처리하는 샘플이다. 클립은 Idle 0.79초, Run 0.38초, Attack 0.38초, Damage 0.42초(모두 반복), Die 2.04초(반복 안 함)이고 클립 이벤트는 없다. Attack 클립은 한 번 박치기하는 동작이 반복되도록 되어 있다.
- 구독할 알림이 이미 있다: `EnemyStateMachine.OnStateChanged`, `EnemyMeleeAttack.OnPhaseChanged`, `EnemyHealth.OnHealthChanged`.
- 기존 패턴은 `Enemy` 쪽이 알림을 내보내고 쓰는 쪽이 구독하는 것이다(`EnemyAlertPresenter`가 상태 변경을 구독). 플레이어 컨트롤러는 `Assets/04_Animations/Player/PlayerA/`에 있다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 신규 | `SquifController` (Animator 컨트롤러) | `Assets/04_Animations/Enemy/Squif/` |
| 신규 | `EnemyAnimationController` | `Enemy/` |
| 유지 | `EnemyStateMachine`, `EnemyMeleeAttack`, `EnemyHealth` (변경 없음) | `Enemy/` |

## 3. 클래스별 책임

### SquifController (신규 Animator 컨트롤러)
- **소유**: 모션 전환 규칙 전부. 파라미터 `Speed`(Float), `Attack`(Trigger), `Hit`(Trigger), `IsDead`(Bool).
- **전환**
  - 대기 ↔ 이동: `Speed`가 임계값을 넘으면 이동, 아래면 대기.
  - 어느 상태에서든 `Attack` 트리거로 공격 모션, `Hit` 트리거로 피격 모션(연속 피격이면 처음부터 다시), `IsDead`로 사망 모션. 사망 중에는 공격과 피격으로 가지 않는다.
  - 공격과 피격은 종료 시간에 도달하면 대기로 돌아간다. 이때 이동 중이면 곧바로 이동으로 이어진다.
- 모션 길이와 종료 시점은 이 컨트롤러에서 조정한다. 컨트롤러는 ThirdParty 원본을 복사해 만든 것이고, 원본은 건드리지 않는다.

### EnemyAnimationController (신규, 적 프리팹마다)
- **소유**: 모델의 `Animator` 참조, 같은 오브젝트의 `NavMeshAgent` 참조(이동 속도 읽기 전용), 파라미터 이름.
- **책임**
  - 에이전트의 이동 속도를 `Speed`에 전달한다.
  - 설정한 공격 단계(기본은 예고 시작) 알림을 받으면 `Attack`을 건다. 모션의 타격 시점과 공격 로직의 타격이 맞도록 적 프리팹마다 단계를 고른다.
  - HP가 줄었다는 알림을 받으면(사망으로 이어지는 마지막 피해는 제외) `Hit`을 건다.
  - 사망 상태가 되면 `IsDead`를 켠다.
- **비책임**: 모션 길이와 전환 조건(컨트롤러 소유), 상태 전환, 공격 진행과 피해 판정.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EnemyAnimationController
    class SquifController
    class EnemyStateMachine
    class IEnemyAttack
    class EnemyHealth
    EnemyAnimationController --> EnemyStateMachine : 상태 변경 구독
    EnemyAnimationController --> IEnemyAttack : 공격 단계 구독
    EnemyAnimationController --> EnemyHealth : HP 변경 구독
    EnemyAnimationController ..> SquifController : 파라미터 전달 (Animator)
```

**승인된 설계 결정**
- 공격 단계 알림은 구체 구현체가 아니라 `IEnemyAttack`으로 구독한다([EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md)).
- 표현은 구독하는 쪽에 둔다. 의존은 `EnemyAnimationController → 알림을 내는 클래스`로 단방향이고, 기존 `Enemy`·`UI` 구독 패턴과 같다. 기존 클래스는 수정하지 않고, 컴포넌트는 `Enemy/EnemyAnimationController`로 둔다.
- 전환 규칙과 모션 시간은 코드가 아니라 Animator 컨트롤러가 소유한다. `EnemyAnimationController`는 의미 있는 값(속도, 공격, 피격, 사망)만 전달하고 모션 번호나 지속 시간을 모른다. 초기에는 코드가 모션 번호를 고르는 방식이었으나, 모션 시간이 코드에 하드코딩되는 문제로 컨트롤러 방식으로 바꿨다.
- 이동과 정지는 `EnemyChase`의 공격 거리 판정이 아니라 에이전트의 실제 이동 속도로 구분한다. 공격 거리 판정에는 여유값이 있어서 접근 마지막 구간까지 정확히 따라가지 못하기 때문이다.
- 컨트롤러는 ThirdParty 원본을 복사해 `04_Animations`에 둔다(커밋 컨벤션의 외부 에셋 가공 규칙). 적 종류가 늘면 공용 컨트롤러와 `AnimatorOverrideController`로 클립만 교체하는 구성을 검토한다.
- 피격 모션은 공격 중에도 즉시 재생한다. 공격 로직과의 불일치는 현재 일반 적에서만 허용한다.
- `Attack`을 거는 공격 단계는 `EnemyAnimationController`의 필드(`_attackTriggerPhase`)로 적 프리팹마다 고른다. 기본값은 예고 시작이라 다른 적은 그대로다. 다람쥐는 Attack 클립의 박치기가 시작 후 약 0.08초에 나오는데 로직의 타격(이펙트와 피해)은 예고 0.7초 뒤라서, 타격 단계에서 걸어 박치기·이펙트·피해가 같은 시점에 일어나게 한다. 공격 로직의 시간은 바꾸지 않는다.
- **공격 모션 지연**: 모션의 타격 시점이 예고보다 짧아 어느 단계에 걸어도 어긋나는 적(Firetree)을 위해 `_attackTriggerDelay`(초, 기본 0)를 둔다. 지정한 단계가 시작된 뒤 이 시간만큼 기다렸다가 `Attack`을 건다. Firetree는 Attack 클립(0.625초)의 앞으로 뻗는 정점이 시작 후 약 0.35초라서 예고 0.7초 시작에서 0.35초 지연해 걸면 모션 정점과 발사가 같은 시점에 일어난다고 계산했다. 실제 모션을 보며 맞춘 결과 프리팹 값은 0.5초다. 예고 시간과 회피 여유는 그대로다. 기다리는 동안 공격이 피격이나 사망으로 꺼지면 모션을 걸지 않는다. 지연은 `예고 시간 - 모션의 타격 시점`을 출발점으로 삼고 실제 모션을 보며 적 프리팹마다 정한다.

**미결정 사항 (Level 2에서 결정)**
- 예고 구간에 보일 모션. 다람쥐는 공격 모션을 타격 단계에 걸기 때문에 예고 0.7초 동안 대기 모션이다.
- 대기와 이동 전환의 임계값, 종료 시간·블렌드 시간의 최종 값.
- `Speed`에 감쇠 시간을 둘지.
