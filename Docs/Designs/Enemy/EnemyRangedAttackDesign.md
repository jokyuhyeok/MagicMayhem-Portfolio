# 적 원거리 공격(EnemyRangedAttack) 설계

**설계 수준: Level 1** (클래스 책임 중심)

관련 설계: [EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md), [EnemyMeleeAttackDesign.md](./EnemyMeleeAttackDesign.md), [EnemyProjectileDesign.md](./EnemyProjectileDesign.md), [EnemyKitingDesign.md](./EnemyKitingDesign.md)

## 1. 기능 개요 및 요구사항

- **목적**: 원거리 적이 예고 후 투사체를 한 발 쏘고, 빈틈을 거쳐 다시 추적으로 돌아간다. `IEnemyAttack`의 두 번째 구현체다.
- **공격 한 번의 흐름**: 예고(Windup) → 타격(Strike) → 빈틈(Recovery) 순서이며 `EnemyMeleeAttack`의 단계 구조를 따른다. 타격 단계에서 투사체를 한 발 발사한다.
- **방향 고정**: 예고를 시작하는 순간 대상 방향을 한 번만 읽어 고정한다. 예고와 타격 중에는 다시 읽지 않는다. 캐릭터를 교체해도 이미 정한 발사 방향은 바뀌지 않으므로 "회피하면 맞지 않는다"가 성립한다.
- **발사**: 타격 단계에서 총구 위치에 투사체를 한 발 만들고 고정한 방향으로 발사한다. 한 번의 공격 주기에 정확히 한 발이다.
- **종료**: 빈틈이 끝나면 종료를 알리고 쿨타임을 적용한다. 대상이 없어 시작 시점에 공격을 하지 못하면 단계 진행 없이 즉시 종료를 알린다(`IEnemyAttack`의 종료 알림 계약).
- **중단**: 꺼지면 진행 중인 공격 흐름을 정리한다. 이미 발사된 투사체는 계속 날아가게 두며, 이 정리 방식은 후속 복원 규칙과 맞물리므로 지금 정하지 않고 TODO로 남긴다.
- **연출 분리**: 예고·타격 연출은 `EnemyMeleeAttackVfx`와 같은 구조의 별도 컴포넌트 `EnemyRangedAttackVfx`가 단계 이벤트를 구독해 재생한다(`_windup`/`_strike`/`_recovery`). 근접 쪽 컴포넌트는 `EnemyMeleeAttack`에 묶여 있어 수정하지 않고 독립 컴포넌트로 둔다(중복 허용 결정과 같은 이유). 예고에는 총구에 오브가 맺히는 `Orb_ChargeVfx`, 타격에는 총구 섬광 `Orb_MuzzleVfx`를 연결하고, 비행·착탄 이펙트는 투사체가 맡는다([EnemyProjectileDesign.md](./EnemyProjectileDesign.md)).
- **패링 없음**: 일반 마물에는 패링 구간이 없다. 패링 신호는 보내지 않는다.
- **제외 범위**: 원거리 적 프리팹과 모델 구성, 예고 연출 컴포넌트, 투사체 풀링, 유도, 접근·후퇴(`EnemyKiting`).

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조** (`Assets/01_Scripts/Enemy` 코드 기준)
- `EnemyMeleeAttack`은 켜지면 시작하는 코루틴으로 시작 지연 → 대상 확인(없으면 즉시 종료) → 방향 고정과 몸 회전 → 예고 → 타격(피해 판정) → 빈틈 → 종료를 진행하고, 꺼지면 코루틴을 멈춘다. 시간 값과 쿨타임, 피해량을 Inspector 값으로 소유한다.
- `IEnemyAttack`은 `enabled`, `CanAttack`, 단계 변경 알림, 종료 알림을 계약한다. 상태 머신과 `EnemyAnimationController`는 이 인터페이스로만 의존하므로 구현체가 늘어도 수정이 필요 없다.
- `EnemyProjectile`은 이미 구현되어 있으며 발사 방향, 발사한 오브젝트, 피해량을 받아 발사된다. 비행 수치와 충돌 규칙은 투사체가 소유한다([EnemyProjectileDesign.md](./EnemyProjectileDesign.md)).
- 공격 거리와 후퇴는 `EnemyKiting`이 소유하고 공격 구현체는 사거리를 모른다([EnemyKitingDesign.md](./EnemyKitingDesign.md)).
- 공격 인터페이스 설계는 "두 번째 구현체에서 중복이 실제로 드러나면 그때 기반 클래스를 도입한다"고 정해 두었다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 신규 | `EnemyRangedAttack` | `Enemy/` |
| 재사용 | `EnemyProjectile`, `IEnemyAttack`, `EnemyAttackPhase`, `EnemyPlayerDetector` | `Enemy/` (변경 없음) |
| 변경 없음 | `EnemyStateMachine`, `EnemyAnimationController`, `EnemyMeleeAttack` | `Enemy/` |
| 이번 범위 밖 | 예고 연출 컴포넌트, 원거리 적 프리팹 | |

## 3. 클래스별 책임

### EnemyRangedAttack (신규, 원거리 적 프리팹마다)
- **소유**: 시간 값(시작 지연, 예고, 타격, 빈틈, 쿨타임), 피해량, 총구 위치 참조, 투사체 프리팹 참조, 고정한 발사 방향.
- **책임**
  - 켜지면 공격을 시작한다. 시작 지연 뒤 대상이 없으면 공격하지 않고 바로 끝낸다.
  - 예고 시작 순간에 현재 대상 방향을 한 번만 읽어 고정하고, 몸도 그 방향으로 돌린다.
  - 예고 → 타격 → 빈틈 순서로 진행하며 단계가 바뀔 때마다 알린다.
  - 타격 단계에서 총구 위치에 투사체를 한 발 만들고 고정한 방향과 피해량을 넘겨 발사한다. 발사한 오브젝트로 자기 자신을 넘겨 투사체가 자신을 맞히지 않게 한다.
  - 빈틈이 끝나면 쿨타임을 적용하고 종료를 알린다. 공격 가능 여부는 쿨타임이 끝났는지로 답한다.
  - 도중에 꺼지면 진행 중인 흐름을 피해·발사 없이 정리한다. 이미 날아간 투사체에는 관여하지 않는다.
- **비책임**: 접근과 후퇴, 공격 시작 시점 결정(상태 머신), 투사체의 비행·충돌·소멸, 사거리 판정, 예고 연출, 패링 신호.

### 재사용 클래스
- `EnemyProjectile`은 발사 이후의 모든 일(이동, 충돌, 피해, 소멸)을 맡는다. `EnemyPlayerDetector`는 대상 획득을 맡는다. 둘 다 변경하지 않는다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class IEnemyAttack {
        <<interface>>
    }
    class EnemyMeleeAttack
    class EnemyRangedAttack
    class EnemyProjectile
    class EnemyPlayerDetector
    IEnemyAttack <|.. EnemyMeleeAttack
    IEnemyAttack <|.. EnemyRangedAttack
    EnemyRangedAttack --> EnemyPlayerDetector : 예고 시작 시 대상 방향 1회 조회
    EnemyRangedAttack ..> EnemyProjectile : 타격 시 생성 / 발사
```

**승인된 설계 결정**
- **`EnemyMeleeAttack`의 구조를 따르는 독립 구현체로 만든다.** 단계 진행, 방향 고정, 쿨타임, 종료 처리가 근접과 거의 같지만, 이번에는 중복을 허용하고 동작 중인 근접 공격은 수정하지 않는다. 근접 프리팹 데이터의 회귀 위험을 피하고, 원거리가 실제로 동작하는 것을 확인한 뒤 정리하는 편이 안전하기 때문이다.
- **후속 정리**: 원거리가 동작 확인된 뒤(또는 세 번째 공격이 생길 때) 중복되는 단계 진행 부분을 공통 기반 클래스로 정리한다. 기반 클래스를 도입해도 `IEnemyAttack`은 유지한다. 이는 공격 인터페이스 설계의 기존 결정을 실행하는 것이다.
- **피해량은 공격이 소유하고 투사체에 넘긴다.** 투사체 프리팹과 총구 위치는 Inspector 참조다.
- **방향은 예고 시작에 한 번만 읽는다.** 이후 대상이 바뀌거나 움직여도 읽지 않는다.
- **발사 후 투사체는 공격이 관리하지 않는다.** 꺼져도 날아간 투사체는 그대로 두고(후속 복원 규칙과 함께 정리, TODO), 발사한 오브젝트 참조는 투사체가 스스로 자기 판정에 쓴다.
- **의존 방향**은 `EnemyRangedAttack → EnemyProjectile, EnemyPlayerDetector`로 단방향이다. 상태 머신과 애니메이션은 `IEnemyAttack`으로만 알며 변경이 없다.
- **연출은 구독하는 쪽에 둔다.** 예고 연출은 단계 변경 알림을 구독하는 별도 컴포넌트가 맡고, 공격 로직은 연출에 의존하지 않는다.

**성공 조건**
- 한 번의 공격 주기에 투사체가 정확히 한 발 발사되고, 끝나면 종료를 알리고 쿨타임이 적용된다.
- 발사 방향은 예고 시작에 한 번만 읽은 값이며, 예고 중 대상이 움직이거나 교체돼도 바뀌지 않는다.
- 상태 머신과 애니메이션 컨트롤러 코드를 수정하지 않고도 `EnemyRangedAttack`이 붙은 적이 감지 → 추적 → 공격 흐름으로 동작한다.

**미결정 사항 (Level 2에서 결정)**
- 조준 높이: 대상의 발 위치가 아니라 몸통 높이를 노릴지. 현재 대상 조회가 위치(Transform)만 제공한다.
- 설정 정합: 투사체 사거리(기본 20)가 `EnemyKiting`의 공격 거리(기본 8)보다 충분히 길어야 한다. 서로 다른 컴포넌트의 값이라 한 곳에서 검증되지 않는다.
