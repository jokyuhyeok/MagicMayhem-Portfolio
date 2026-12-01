# 적 상태 복원 설계 (재등장·체크포인트 복귀)

**설계 수준: Level 1** (클래스 책임 중심)

선행 설계: [EnemyHealthDeathDesign.md](./EnemyHealthDeathDesign.md), [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md), [EnemyElementGaugeDesign.md](./EnemyElementGaugeDesign.md), [EnemyRangedAttackDesign.md](./EnemyRangedAttackDesign.md), [EnemyProjectileDesign.md](./EnemyProjectileDesign.md)
협업: 저장·웨이브·체크포인트 쪽은 안광희 담당

## 1. 기능 개요 및 요구사항

- **목적**: 적 오브젝트를 다시 쓸 때 이전 전투의 상태가 남지 않게 한다. 두 경우가 있다.
  - **새 전투 재등장 (초기화)**: HP, 생존, 발견, 공격·패링, 속성 준비 상태를 초기값으로 되돌린다.
  - **체크포인트 복귀 (복원)**: 안광희 담당이 전달한 생존 여부, HP, 배치(위치·회전), 속성 축적값·준비 상태를 그대로 적용한다.
- **두 경우에 공통으로 지킬 조건**
  - 이전에 걸어 둔 타격(진행 중인 공격 루틴, 지연된 공격 모션), 남아 있는 투사체, 처치 중복을 막는 상태를 정리한다.
  - 복구하는 것만으로 사망 알림, 처치 집계, 보상이 생기지 않는다.
  - 살아 있는 적은 조준 대상으로 다시 등록되고, 죽은 적은 비활성 상태가 된다.
  - 체크포인트 복귀 때 발견·공격 상태는 저장 항목이 아니므로 초기값(대기 상태, 쿨다운 없음)으로 둔다.
- **제외 범위**
  - 적 상태의 저장·직렬화, 저장 데이터에서 적을 식별하고 스폰하는 일 (안광희 담당)
  - 웨이브 진행 상태 복원
  - 평상시(전투 중) 사망한 적의 숨김과 풀 반납, 적 프리팹과 `WaveMonster` 연결
  - 플레이어 쪽 패링 구간 정리 (플레이어 담당)

## 2. 기존 구조와 변경 범위 요약

### 확인된 사실

- **풀 재사용 시 이전 상태가 남는다.** 적 컴포넌트는 초기값을 `Awake`에서만 정한다. `MonsterPool`이 오브젝트를 다시 꺼내면 다음 값이 그대로 남는다.
  - `EnemyHealth`: 현재 HP, `IsDead`
  - `EnemyPlayerDetector`: 발견 여부
  - `IEnemyAttack` 구현체: 다음 공격 가능 시각
  - `EnemyStateMachine`: 공격 차단 시각, 현재 상태
  - `EnemyElementGauge`: 축적값과 준비 상태
  - `EnemyAnimationController`: 직전 HP 비율
- **다시 살아날 경로가 없다.**
  - `EnemyStateMachine`은 `Dead`에서 빠져나가는 전이가 없다.
  - `EnemyPlayerDetector`는 발견 상태를 되돌리지 못한다.
  - `EnemyAnimationController`는 Animator의 `IsDead`를 true로만 바꾸고 되돌리지 않는다.
- **표시 쪽 일부는 다시 켜질 때 현재 상태를 맞추지 않는다.**
  - `EnemyHealthBar`는 켜질 때 체력바를 갱신하지 않는다.
  - `EnemyAnimationController`는 HP 비율이 줄면 무조건 피격으로 판단해 `Hit`을 건다.
  - `EnemyElementVfx`는 켜질 때 준비 상태에 맞춰 이펙트를 맞춘다(재사용 가능).
- **투사체는 아무도 추적하지 않는다.** `EnemyRangedAttack`과 `EliteAttack`은 투사체를 만들어 발사한 뒤 관리하지 않으며, `EnemyRangedAttack.OnDisable`에 복원 규칙과 함께 정리한다는 TODO가 있다.
- **현재 체크포인트 복귀 흐름**: `CheckpointManager`가 파티 전멸 시 `WaveController.AbortAll`을 부르고, 각 웨이브가 `WaveMonster.ForceReturn`으로 `OnDied` 없이 풀에 반납한다. `SaveData`에는 적 데이터가 없다.
- **보상은 웨이브 클리어 기준이다.** `WaveAugmentReward`가 웨이브 클리어 알림을 받아 처리하고 `GameFlow.IsRecorded`로 중복을 막는다. 처치 단위 보상은 없다. 처치 집계로 이어질 신호는 `EnemyHealth`의 사망 알림이다.
- **이미 맞는 부분**
  - `WaveMonster.Setup`이 반납 중복 방지 상태를 초기화한다.
  - `ElementExplosionResolver`의 폭발 ID는 계속 증가하므로 `EnemyElementBurstReceiver`에 남은 마지막 폭발 ID가 다음 폭발과 겹치지 않는다.
  - `TargetableEnemy`는 켜질 때 등록, 꺼질 때 해제되고, 조준 가능 여부가 사망 여부를 확인한다.
- **전제 조건**: `MonsterCatalog`에는 아직 WaveTest 큐브만 있고, 실제 적 프리팹에는 `WaveMonster`가 없으며, 적 사망이 `WaveMonster`에 전달되지 않는다. 적-웨이브 연결은 이 설계의 범위 밖이며, 연결되면 이 설계의 입구를 웨이브 쪽이 호출한다.

### 변경 범위 (제안)

| 구분 | 대상 |
|---|---|
| 신규 | `EnemyRestorer`, `EnemyRestoreData` |
| 책임 추가 | `EnemyHealth`, `EnemyStateMachine`, `EnemyPlayerDetector`, `IEnemyAttack` 구현체(`EnemyMeleeAttack`, `EnemyRangedAttack`, `EliteAttack`), `EnemyElementGauge`, `EnemyAnimationController`, `EnemyHealthBar`, `EnemyProjectile` |
| 변경 없음 | `TargetableEnemy`, `EnemyElementBurstReceiver`, `EnemyElementVfx`, `WaveMonster` |

## 3. 클래스별 책임

### EnemyRestorer (신규, 적 루트)

- 초기화와 복원의 유일한 입구다. 웨이브·체크포인트 쪽은 적의 개별 컴포넌트를 모르고 이 클래스만 안다.
- 적의 현재 상태를 복원 값 묶음으로 읽어 주는 기능도 제공한다. 안광희 담당이 저장할 때 쓴다.
- 정리 순서를 조율한다: 진행 중인 활동을 멈추고, 각 컴포넌트를 초기화하거나 값을 적용하고, 배치를 바꾸고, 활성·비활성을 결정한다.
- 배치를 바꿀 때 `NavMeshAgent`가 이전 위치에 남지 않게 한다.
- 죽은 상태로 복원하면 알림 없는 사망 상태로 만든 뒤 오브젝트를 비활성화한다.
- 들어온 복원 값의 유효성(HP 범위, 생존 여부와 HP의 일관성)을 확인한다.
- **담당하지 않음**: 각 컴포넌트의 데이터를 직접 고치지 않는다. 풀 반납과 웨이브 생존 목록 관리는 하지 않는다.

### EnemyRestoreData (신규, 값 묶음)

- 생존 여부, 현재 HP, 위치·회전, 번개·불 축적값과 준비 여부를 담는다.
- 적 쪽이 정의한다. 저장·직렬화·적 식별 키는 안광희 담당이 정한다.

### EnemyHealth

- HP와 사망 여부를 최대값·생존으로 초기화하거나 지정한 값으로 설정한다.
- 설정 중에는 사망 알림과 폭발 요청을 내지 않는다. 처치 중복 방지 상태(사망 여부)도 이때 함께 정해진다.

### EnemyStateMachine

- 진행 중인 경계·경직 루틴과 공격 차단 시각을 정리하고 대기 상태로 돌아간다.
- 죽은 상태로 복원하는 경우에는 사망 상태로 둔다.

### EnemyPlayerDetector

- 발견 여부를 초기화하고 다시 감지할 수 있게 한다.

### IEnemyAttack 구현체 (EnemyMeleeAttack, EnemyRangedAttack, EliteAttack)

- 진행 중인 공격 루틴과 쿨다운을 초기화한다. 엘리트는 현재 패턴도 초기화한다.
- 패링 신호 전송은 공격 루틴의 일부이므로 루틴과 함께 끊긴다.

### EnemyElementGauge

- 기존 전체 초기화에 더해, 속성별 축적값과 준비 상태를 지정한 값으로 설정하는 기능을 가진다.
- 설정 직후 감소가 바로 시작되지 않도록 감소 기준 시각도 함께 맞춘다.
- 설정 결과로 준비가 바뀐 속성은 준비·해제 알림으로 표시 쪽에 전달할 수 있다. 현재 이 알림의 구독자는 `EnemyElementVfx`뿐이다.

### EnemyAnimationController, EnemyHealthBar (표시)

- 복원된 상태를 피격·사망 이벤트로 받아들이지 않고 결과 상태에 맞춰 표시만 동기화한다.
- `EnemyAnimationController`: 사망 플래그 해제, 남은 공격·피격 트리거와 지연된 공격 모션 정리, 직전 HP 비율 기준값 갱신.
- `EnemyHealthBar`: 현재 HP 비율로 체력바 갱신.

### EnemyProjectile

- 날아가는 중인 적 투사체를 전역 목록에 스스로 등록·해제한다.
- 목록의 투사체를 피해와 착탄 이펙트 없이 한 번에 제거하는 기능을 제공한다. 이 기능은 전투 경계에서만 쓰인다: 체크포인트 복귀 시, 그리고 새 전투(웨이브)가 시작될 때 웨이브 쪽이 호출한다.
- 같은 전투 안에서 적을 풀에서 다시 꺼내 초기화할 때는 투사체를 건드리지 않는다. 전투 중에 이미 발사된 투사체는 날아가게 둔다는 기존 결정을 유지한다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    direction LR
    class WaveSide["웨이브·체크포인트 (안광희)"]
    WaveSide --> EnemyRestorer : 초기화 / 복원 / 상태 읽기
    WaveSide --> EnemyProjectile : 전투 경계에서 일괄 제거
    EnemyRestorer --> EnemyRestoreData
    EnemyRestorer --> EnemyStateMachine
    EnemyRestorer --> EnemyHealth
    EnemyRestorer --> EnemyPlayerDetector
    EnemyRestorer --> IEnemyAttack
    EnemyRestorer --> EnemyElementGauge
    EnemyRestorer --> EnemyAnimationController
    EnemyHealthBar ..> EnemyHealth : 상태 동기화
    EnemyElementVfx ..> EnemyElementGauge : 상태 동기화
    TargetableEnemy ..> EnemyHealth : 사망 여부 확인
```

### 승인된 설계 결정

- **초기화 호출 주체**: 새 전투 재등장 시 웨이브 쪽이 풀에서 적을 꺼낼 때 `EnemyRestorer`의 초기화를 직접 부른다. 체크포인트 복원도 같은 입구를 쓴다. 적은 `WaveMonster`나 저장 시스템을 모르며, 의존 방향은 웨이브 → 적 한 방향이다.
- **투사체 정리**: 투사체가 전역 목록에 스스로 등록하고, 전투 경계(체크포인트 복귀, 새 전투 시작)에서 웨이브 쪽이 일괄 제거를 호출한다. 같은 전투 안의 풀 재사용은 전투 경계가 아니므로 제거하지 않는다. 공격 컴포넌트가 투사체를 추적하는 방식은 같은 전투 안에서 적이 빨리 재사용될 때 정상 투사체까지 사라질 수 있어 택하지 않는다.
- **복원 값 소유**: `EnemyRestoreData`와 상태 읽기 기능은 적 쪽이 정의한다. 무엇을 복원할 수 있는지는 적이 가장 잘 알기 때문이다. 저장·직렬화·식별 키는 안광희 담당이다.
- **죽은 적 처리**: `EnemyRestorer`가 알림 없는 사망 상태로 만들고 비활성화한다. 풀 반납이 필요하면 웨이브 쪽이 알림 없는 반납(`ForceReturn`)으로 처리한다.
- **발견·공격 상태**: 체크포인트 복귀 때도 초기값(대기, 쿨다운 없음)으로 둔다.

### 설계 원칙

- **데이터 소유권 유지**: 각 컴포넌트가 자기 데이터를 초기화·설정하고, `EnemyRestorer`는 순서만 정한다. "사망 판정은 `EnemyHealth`만 한다"는 기존 원칙을 유지한다.
- **복구는 조용한 상태 설정**: 사망, 피격, 경직, 폭발 요청처럼 게임 진행에 영향을 주는 알림을 내지 않는다. 표시 쪽은 결과 상태만 따라간다. 이 원칙으로 복구가 새 처치·보상을 만들지 않게 한다.
- **조준 등록은 기존 동작 재사용**: 살아 있는 적은 활성이면서 사망 아님이므로 `TargetableEnemy`가 등록 상태이고 조준 가능하다. 죽은 적은 비활성이므로 등록이 해제된다. `TargetableEnemy`는 바꾸지 않는다.
- **실패 처리 책임**: 외부에서 들어오는 복원 값은 진입점인 `EnemyRestorer`가 검증한다. 내부 컴포넌트는 같은 검사를 반복하지 않는다.

### 범위 밖 확인 사항

- 플레이어의 패링 구간(`PlayerAParry`, `PlayerBParryWindow`)은 플레이어 쪽에 남고 시간이 지나면 스스로 닫힌다. 복귀 직후 남은 구간이 문제가 되는지는 플레이어 담당과 확인한다.
