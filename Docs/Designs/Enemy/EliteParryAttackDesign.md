# 엘리트 공격과 패링 신호 설계

**설계 수준: Level 1** (클래스 책임 중심)

> **변경됨**: [EliteComboAttackDesign.md](./EliteComboAttackDesign.md)에서 기존 근거리 공격의 패링을 없애고, 새 패턴인 콤보의 3타에서만 패링 신호를 보내기로 했다. 이 문서의 "근거리 공격에서만 패링 신호" 관련 서술(1장 패링 신호·패턴 구성, 3장 `EliteAttack`, 4장 패링 신호 결정)은 그 설계로 대체된다. 패턴 선택, 위치 잡기, 쿨다운, 패링 신호의 시점·시간 제약 설명은 그대로 유효하다.

## 1. 기능 개요 및 요구사항

- **목적**: 엘리트가 근거리 공격과 원거리 공격을 섞어 쓰고, 그중 근거리 공격에서만 플레이어에게 패링 기회를 준다.
- **패턴 구성**: 근거리 1개(패링 가능), 원거리 1개(패링 불가)로 고정한다.
- **패턴 선택**: 공격을 시작할 때 대상이 근거리 사거리 안이면 근거리, 밖이면 원거리를 쓴다.
- **패링 신호**: 근거리 공격의 예고(Windup)가 끝나기 직전 구간에만 신호를 한 번 보낸다. 패링 구간은 타격(Strike) 순간에 닫힌다. 원거리 공격(투사체 포함)과 일반 마물은 신호를 보내지 않는다.
- **위치 잡기**: 엘리트는 원거리 사거리 안에 들어오면 공격을 시작할 수 있지만, 이동은 근거리 사거리까지 계속 다가간다.
- **쿨다운**: 두 패턴이 쿨다운 하나를 같이 쓴다.
- **초기값(조정 대상)**: 근거리 공격의 타이밍·판정 범위는 현재 `Enemy_EliteSquif` 프리팹 값을 그대로 쓴다. 원거리 사거리는 Firetree의 공격 거리(8m)를 엘리트 크기에 맞춘 임시값으로 두고, 패링 구간 길이는 `ParrySignal` 주석의 예시 값(0.4초)을 임시값으로 둔다. 모두 Inspector에서 바꿀 수 있는 데이터로 둔다.
- **제외 범위**: 패링 성공 뒤 피해 무효·반격·경직(플레이어 쪽 처리), 패턴별로 다른 공격 모션(두 패턴 모두 같은 공격 트리거를 쓴다), 피격 중 공격 모션 유지, 엘리트 무리 구성과 소환.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- 패링 계약이 이미 있다. `ParrySignal`은 패링 구간 길이(`Duration`)와 보낸 적(`Source`)을 담고, 플레이어의 `PlayerAParry`가 `IParryReceiver`로 받는다. 신호를 받은 순간부터 그 길이만큼 패링 구간이 열린다. 적은 신호를 보내기만 하고 입력과 모션은 플레이어가 처리한다.
- 캐릭터 교체로 하는 패링도 같은 구간을 쓴다(`PartyManager`가 `PlayerAParry.TryConsumeWindow`로 소비). 적이 신호만 보내면 이 경로도 함께 지원된다.
- `PlayerAHurtbox`에는 패링으로 피해를 막는 처리가 아직 없다. 지금은 패링에 성공해도 타격 피해가 들어간다.
- `EnemyStateMachine`, `EnemyAnimationController`는 `GetComponent<IEnemyAttack>()`로 공격 컴포넌트 하나만 쓴다.
- `EnemyMeleeAttack`과 `EnemyRangedAttack`은 둘 다 `IEnemyAttack`을 구현하고, 시작 지연 → 대상 방향 고정 → 예고 → 타격 → 빈틈 → 쿨다운 순서로 진행한다. 두 컴포넌트를 한 오브젝트에 같이 붙이면 위 소비자들이 어느 쪽을 잡을지 컴포넌트 순서에 따라 달라지므로 그대로 조합할 수 없다.
- `EnemyRangedAttack`은 타격 단계에서 `EnemyProjectile`을 한 발 쏜다. `EnemyProjectile`은 패링 신호를 보내지 않는다.
- `EnemyChase`는 사거리 값 하나를 `NavMeshAgent` 정지 거리와 공격 시작 판정에 같이 쓴다.
- `EnemyPlayerDetector.CurrentTarget`은 `PartyManager.Current`를 따라가므로 그 시점에 조작 중인 캐릭터를 준다.
- `EnemyMeleeAttackVfx`, `EnemyRangedAttackVfx`는 각자 구체 공격 타입의 단계 알림만 받아 패턴 구분 없이 재생한다.
- [EnemyMeleeAttackDesign.md](./EnemyMeleeAttackDesign.md)는 공통 기반 클래스를 만들지 않고, 엘리트 패링 패턴 등 두 번째 구현체에서 중복이 드러날 때 정리하기로 했다.
- `Enemy_EliteSquif` 프리팹은 지금 루트에 `EnemyChase`, `EnemyMeleeAttack`을 쓰고, 자식 이펙트 프리팹(`Claw_DoubleVfx`, `Claw_ChargeVfx`)에 붙은 `EnemyMeleeAttackVfx`를 쓴다.
- `PlayerAParry`는 패링 구간을 `PlayerTime.DeltaTime`으로 줄인다. 이 값은 스킬이 월드를 느리게 하는 동안 실제 시간(unscaled)이 된다. 반면 기존 적 공격은 게임 시간(`WaitForSeconds`)으로 진행한다. 스킬 중에는 패링을 시작할 수 없다.

**변경 범위**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 신규 | `EliteAttack` | `Enemy/` |
| 신규 | `EliteAttackVfx` | `Enemy/` |
| 신규 (추출) | 근접 박스 판정 공용 로직 (이름은 구현 시 결정) | `Enemy/` |
| 기존 (판정 로직을 공용으로 옮김, 동작 변화 없음) | `EnemyMeleeAttack` | `Enemy/` |
| 기존 (공격 시작 거리를 정지 거리와 분리) | `EnemyChase` | `Enemy/` |
| 프리팹 | `Enemy_EliteSquif`: 공격·VFX 교체, 발사 위치와 투사체 연결 | `02_Prefabs/Enemy/` |

## 3. 클래스별 책임

**`EliteAttack`** (`IEnemyAttack` 구현)
- 공격을 시작할 때 대상과의 거리로 근거리와 원거리 중 하나를 고르고, 고른 패턴의 타이밍으로 예고·타격·빈틈을 진행한다.
- 근거리 패턴은 공용 판정 로직으로 피해를 주고, 원거리 패턴은 투사체를 쏜다.
- 근거리 패턴일 때만 예고 끝 구간에 공격 대상에게 패링 신호를 한 번 보낸다. 공격이 끊긴 뒤에는 보내지 않는다.
- 상태 머신·애니메이션에는 기존과 같은 단계 알림과 종료 알림을 내고, 엘리트 VFX에는 지금 진행 중인 패턴을 알린다.
- **소유 데이터**: 근거리 설정(타이밍, 피해, 판정 범위, 패링 구간 길이), 원거리 설정(타이밍, 피해, 발사 위치, 투사체), 패턴을 가르는 거리, 진행 중인 패턴, 공용 쿨다운.
- **비책임**: 공격 시작 시점 결정(상태 머신), 접근 이동(`EnemyChase`), 투사체 비행·충돌(`EnemyProjectile`), 패링 입력과 구간 관리(`PlayerAParry`), 패링 성공 뒤 처리.

**`EliteAttackVfx`**
- 엘리트 공격의 단계 알림을 받아, 진행 중인 패턴에 맞는 이펙트 묶음(근거리 / 원거리)을 재생한다. 공격이 끊기면 이펙트를 정리한다.
- **비책임**: 판정, 패링 신호.

**근접 박스 판정 공용 로직**
- 공격 방향 기준 박스 범위 안의 피해 대상을 찾아 한 번씩 피해를 준다. 자기 자신과 다른 적은 제외한다.
- 상태를 갖지 않으며 `EnemyMeleeAttack`과 `EliteAttack`이 같이 쓴다.

**`EnemyMeleeAttack`** (기존)
- 동작은 바꾸지 않고 판정 부분만 공용 로직으로 옮긴다. 패링을 모르는 구조를 유지한다.

**`EnemyChase`** (기존)
- 정지 거리와 공격 시작 거리를 나눠 갖는다. 일반 근거리 마물은 두 값이 같아 지금 동작이 그대로 유지된다.
- 엘리트는 정지 거리를 근거리 사거리로, 공격 시작 거리를 원거리 사거리로 둔다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class IEnemyAttack
    class IEnemyPositioner
    class EnemyMeleeAttack
    class EliteAttack
    class EliteAttackVfx
    class MeleeHitBox["근접 박스 판정 공용 로직"]
    class EnemyProjectile
    class IParryReceiver
    class EnemyChase
    class EnemyStateMachine
    IEnemyAttack <|.. EnemyMeleeAttack
    IEnemyAttack <|.. EliteAttack
    IEnemyPositioner <|.. EnemyChase
    EnemyMeleeAttack ..> MeleeHitBox
    EliteAttack ..> MeleeHitBox : 근거리
    EliteAttack ..> EnemyProjectile : 원거리
    EliteAttack ..> IParryReceiver : 근거리만 신호
    EliteAttackVfx --> EliteAttack : 단계, 진행 패턴
    EnemyStateMachine --> IEnemyAttack
    EnemyStateMachine --> IEnemyPositioner
```

**승인된 설계 결정**
- **패턴은 거리로 고른다.** 근거리 공격은 가까이 있어야만 맞으므로 무작위로 고르면 헛손질이 생긴다. 근거리만 패링 가능하므로 플레이어가 다가가면 패링 기회가 생기는 구조가 된다.
- **엘리트 전용 공격 컴포넌트 하나에 두 패턴을 담는다.** 기존 두 공격을 한 오브젝트에 같이 붙이면 공격 계약을 잡는 쪽이 모호해진다. 상태 머신이 공격 여러 개를 고르게 하는 방안은 상태 머신·애니메이션·VFX가 모두 "공격은 하나"를 전제하고 있어 변경 범위가 크다. 일반 마물에는 신호 코드 경로가 아예 없어서 "일반 마물은 신호를 보내지 않는다"가 구조로 보장된다.
- **근접 판정만 공용으로 뽑고 공통 기반 클래스는 만들지 않는다.** 실제로 겹치는 것은 박스 판정이다. 투사체 발사는 생성과 발사 호출 정도라 추출하지 않는다.
- **위치 잡기는 `EnemyChase`에 공격 시작 거리를 따로 둔다.** 엘리트 전용 위치 잡기를 새로 만들면 추적 로직이 거의 그대로 중복된다.
- **진행 중인 패턴은 `EliteAttack`만 알린다.** 패턴 구분이 필요한 소비자는 엘리트 VFX뿐이므로 공통 계약(`IEnemyAttack`)에는 넣지 않는다.
- **패링 신호의 시점과 수신자**: 타격까지 남은 시간이 패링 구간 길이와 같아지는 순간, 그 시점의 공격 대상(`CurrentTarget`)에게서 `IParryReceiver`를 찾아 보낸다. 구간이 타격 순간에 정확히 닫힌다.
- **알려진 제약 (시간 기준)**: 패링 구간은 플레이어 시간 기준으로 줄어들기 때문에, 월드 슬로우 중에는 타격보다 먼저 닫힐 수 있다. 스킬 중에는 패링을 시작할 수 없어서 영향은 슬로우가 풀리는 구간 정도로 작다. 엘리트 쪽에서는 보정하지 않는다. 맞춰야 하면 플레이어 쪽에서 구간의 시간 기준을 바꾼다.

**실패 처리 책임**
- 공격 대상에 패링 수신자가 없으면 신호 없이 일반 공격처럼 진행한다. 별도 복구는 두지 않는다.
- 설정 값의 유효성(패링 구간 길이 ≤ 근거리 예고 시간, 패턴을 가르는 거리 ≤ 원거리 사거리, 발사 위치·투사체 연결)은 `EliteAttack`이 Inspector 단계에서 드러낸다.
- 패턴을 가르는 거리(`EliteAttack`)는 `EnemyChase`의 정지 거리에 허용 오차를 더한 값 이상이어야 한다. 그렇지 않으면 근거리까지 다가와 멈춘 엘리트가 원거리 패턴만 고른다. 두 값은 서로 다른 컴포넌트에 있으므로 프리팹 구성 계약으로 맞춘다.

**미결정 사항**
- 패턴마다 예고 시간이 다르면 애니메이션 트리거 지연을 패턴별로 둬야 할 수 있다. 현재 `EnemyAnimationController`는 지연 값이 하나다. (Level 2에서 결정)
