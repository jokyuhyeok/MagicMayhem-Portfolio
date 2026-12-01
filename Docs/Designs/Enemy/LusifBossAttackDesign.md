# Lusif 보스 공격 패턴 설계

**설계 수준: Level 1** (클래스 책임 중심)

## 1. 기능 개요 및 요구사항

- **목적**: `Enemy_Lusif`를 보스 몬스터로 쓰기 위해 공격 패턴 4개를 구성한다.
- **패턴**

| 패턴 | 모션 | 선택 조건 | 동작 |
|---|---|---|---|
| 근거리 1 | `Lusif_Attack` | 근거리 사거리 안, 확률 | 왼쪽 타격(약 0.58초)과 오른쪽 타격(약 1.15초) 두 번. 오른쪽 타격 직전에만 패링 신호를 보낸다. |
| 근거리 2 | `Lusif_AttackB` | 근거리 사거리 안, 확률 | 양손 내리치기 한 번(약 0.48초). |
| 원거리 | `Lusif_AttackB` | 근거리 사거리 밖, 확률 | 내리치는 순간 보스에게서 창 투사체가 대상 쪽으로 직선으로 날아간다. |
| 접근 | 접근 전용 클립 | 근거리 사거리 밖이면서 접근 거리 이상, 확률 | 젖히기(0.4초)가 끝나면 젖힌 자세로 대상에게 빠르게 돌진하고, 내리치는 순간 근접 판정을 준다. |

- **패턴 선택**: 공격을 시작할 때 대상과의 수평 거리로 구간을 나누고 구간 안에서 확률로 고른다. 근거리 사거리 안이면 근거리 1과 2 중에서, 밖이면 원거리와 접근 중에서 고른다. 접근은 접근 거리 이상일 때만 후보가 된다. 사거리, 접근 거리, 확률은 Inspector에서 정한다.
- **먼 거리 공격 시작**: 원거리와 접근은 근거리 사거리 밖에서 시작하므로, 추적의 공격 시작 거리를 정지 거리보다 멀리 둔다(기존 `EnemyChase`의 공격 시작 거리 분리 기능).
- **패링**: 근거리 1의 오른쪽 타격만 패링할 수 있다. 다른 타격과 창, 접근 공격은 회피로만 대응한다.
- **주요 제약**: 기존 일반 적과 엘리트의 공격, 애니메이션 동작은 바뀌지 않아야 한다. ThirdParty 에셋은 수정하지 않고 복제해서 쓴다.
- **제외 범위**: 공격 이펙트(예고, 할퀴기, 돌진 잔상 등), 보스 HUD 연결, 웨이브 배치, 페이즈 전환.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- 적 하나에는 공격 컴포넌트(`IEnemyAttack`) 하나만 붙는다. `EnemyStateMachine`은 추적 중 대상이 공격 시작 거리 안에 들어오고 공격이 가능하면 공격 상태로 바꾸고, 공격 상태에서만 공격 컴포넌트를 켜고 위치 잡기(`IEnemyPositioner`)는 끈다. 공격 컴포넌트가 끝났다고 알리면 추적으로 돌아가고, 경직·그로기·사망은 공격 컴포넌트를 꺼서 진행 중인 공격을 끊는다.
- `EliteAttack`은 근거리, 원거리, 콤보 패턴을 한 컴포넌트에 담고 시작할 때 거리와 확률로 고른다. 타격 판정은 `EnemyMeleeHitBox`, 투사체는 `EnemyProjectile`, 패링 신호는 `ParrySignal`/`IParryReceiver`로 처리한다. 하위 코루틴으로 나누지 않아 공격이 꺼지면 남은 동작이 이어지지 않는다([EliteComboAttackDesign.md](./EliteComboAttackDesign.md)).
- `EnemyChase`는 정지 거리와 별도로 공격 시작 거리를 둘 수 있다. 엘리트 원거리 패턴이 이 기능을 쓴다.
- `EnemyAnimationController`는 공격 단계 알림을 받아 `Attack` 트리거를 건다. 같은 오브젝트에 `EliteAttack`이 있으면 진행 패턴이 콤보일 때 `AttackCombo` 트리거를 거는 특별 처리를 한다. 경직·그로기 때 공격 트리거들을 지운다.
- 그로기 게이지(`EnemyGroggyGauge`, 엘리트·보스용 데이터), 패링 반응(`EnemyParryReaction`), 체력, 원소 반응 등 보스에 필요한 기반은 이미 엘리트·보스 공용으로 있다.
- `Enemy_Lusif` 프리팹은 지금 Transform과 Animator만 있고, ThirdParty 확인용 컨트롤러(`Lusif_Animations_Check`, 정수 파라미터 하나로 상태 전환)를 쓴다. 적 코드가 보내는 파라미터(`Speed`, `Attack`, `Hit`, `IsDead`, `IsGroggy`)를 받지 않는다.
- 공격 클립은 프로젝트 쪽에 준비되어 있다. `Lusif_Attack.anim`(1.825초, 준비 동작 포함, 왼쪽 0.583초·오른쪽 1.15초에 가장 빠르게 내리침)과 `Lusif_AttackB.anim`(1.275초, 0.4초 젖히기 뒤 약 0.48초에 내리침). Lusif에는 그로기 클립이 없다.
- `Demon_Spear_Attack`(ThirdParty)은 투사체가 아니라, 놓인 자리 뒤쪽 위에 창이 나타나 몇 초 뒤 그 자리에 내리꽂히는 연출용 이펙트다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 새로 만듦 | `LusifAttack` | `Enemy/Attack` |
| 새로 만듦 | 공격 모션 선택 계약 (인터페이스) | `Enemy/Attack` |
| 변경 | `EliteAttack` (계약 구현만 추가) | `Enemy/Attack` |
| 변경 | `EnemyAnimationController` | `Enemy/Presentation` |
| 새 에셋 | Lusif 애니메이터 컨트롤러 | `04_Animations/Enemy/Lusif` |
| 새 에셋 | 접근 전용 공격 클립 | `04_Animations/Enemy/Lusif` |
| 새 프리팹 | 창 투사체, 창 착탄 이펙트 (`Demon_Spear_Attack` 복제) | `02_Prefabs/Enemy`, `05_VFX/Enemy` |
| 프리팹 구성 | `Enemy_Lusif` | `02_Prefabs/Enemy` |

`EnemyStateMachine`, `EnemyChase`, `EnemyMeleeHitBox`, `EnemyProjectile`, `EnemyParryReaction`, `EnemyGroggyGauge`는 바꾸지 않는다.

## 3. 클래스별 책임

### LusifAttack (새로 만듦)
- **소유**: 패턴별 설정(예고·타격·빈틈 시간, 타격별 피해와 판정 크기, 근거리 1의 패링 구간 길이와 예고 지점, 원거리 창 프리팹과 발사 지점, 접근 패턴의 돌진 속도·시간·멈추는 거리), 패턴 선택 설정(근거리 사거리, 접근 거리, 구간별 확률), 쿨다운, 진행 중인 패턴.
- **책임**
  - `IEnemyAttack`을 구현한다. 켜지면 공격 하나를 진행하고, 끝나면 쿨다운을 걸고 끝났다고 알린다.
  - 공격을 시작할 때 대상과의 수평 거리와 확률로 패턴을 고르고, 대상 방향을 고정한다.
  - 각 패턴의 타격 시점에 판정을 실행한다. 근거리 1은 타격 두 번, 근거리 2와 접근은 한 번, 원거리는 내리치는 순간 창 투사체를 대상의 몸 중심 쪽으로 직선 발사한다.
  - 근거리 1의 오른쪽 타격 직전에 패링 신호를 보낸다. 구간은 그 타격 순간에 닫힌다.
  - 접근 패턴에서 젖히기가 끝나면 고정한 방향으로 NavMesh 위를 빠르게 이동시킨다. 대상과 타격 거리 안에 들어오거나 막히면 이동만 멈추고, 내리치기와 판정은 항상 클립 시점(젖히기 0.4초 + 돌진 시간 뒤)에 실행한다.
  - 공격 모션 선택 계약을 구현해, 진행 중인 패턴에 맞는 애니메이터 트리거를 알려 준다.
- **비책임**: 공격 시작 여부와 상태 전환(`EnemyStateMachine`), 공격 시작 전 추적(`EnemyChase`), 모션 재생(`EnemyAnimationController`), 패링 성공 뒤 경직(`EnemyParryReaction`), 투사체 비행과 충돌(`EnemyProjectile`).

### 공격 모션 선택 계약 (새로 만듦)
- 공격 컴포넌트가 이번 공격에 걸 애니메이터 트리거와 그 트리거를 거는 시점 정책을 알려 주는 작은 인터페이스다. 시점 정책은 "공격이 시작될 때(예고 시작) 바로 건다"와 "애니메이션 컨트롤러의 기존 단계·지연 설정을 따른다" 두 가지다. 계약이 없는 공격 컴포넌트는 기존 기본값(`Attack` 트리거, 설정한 단계와 지연)을 그대로 쓴다.
- 애니메이션 쪽에서 지워야 하는 트리거 목록도 함께 알려 준다(경직·그로기 때 남은 모션 요청을 지우기 위해).

### EliteAttack (변경)
- 공격 모션 선택 계약을 구현한다. 콤보면 `AttackCombo`를 바로 거는 정책으로, 아니면 `Attack`을 기존 단계·지연 설정을 따르는 정책으로 알려 준다. 지금의 모션 재생 시점과 공격 동작은 바뀌지 않는다.

### EnemyAnimationController (변경)
- `EliteAttack`을 직접 찾는 특별 처리를 없애고, 같은 오브젝트의 공격 모션 선택 계약을 선택적으로 찾는다. 계약이 있으면 그 트리거를 계약이 알려 준 시점 정책에 따라 걸고, 없으면 지금처럼 동작한다.
- 경직·그로기 때 기존 트리거와 함께 계약이 알려 준 트리거도 지운다.
- **비책임**: 패턴 선택, 타격 시점.

### Lusif 애니메이터 컨트롤러 (새 에셋)
- Idle/Move(`Speed`), Damage(`Hit`), Die(`IsDead`), 그로기(`IsGroggy`)와 공격 3종을 둔다. 근거리 1은 `Lusif_Attack`, 근거리 2와 원거리는 `Lusif_AttackB`, 접근은 접근 전용 클립을 각자의 트리거로 재생하고 클립이 끝나면 Idle로 돌아간다.

### 접근 전용 클립 (새 에셋)
- `Lusif_AttackB`를 바탕으로 젖히기(0.4초) 뒤에 젖힌 자세를 유지하며 앞으로 나아가는 구간을 넣고, 그다음 내리치기로 이어 간다. 돌진 구간의 길이는 `LusifAttack`의 돌진 시간과 같게 맞춘다. 원본 FBX와 기존 `Lusif_AttackB.anim`은 바꾸지 않는다.

### 창 투사체·착탄 이펙트 (새 프리팹)
- `Demon_Spear_Attack`을 복제해, 창 본체와 꼬리 부분을 `EnemyProjectile` 프리팹의 시각물로 쓰고, 꽂히는 순간의 폭발·충격파 부분을 착탄 이펙트로 나눈다. 비행 방식은 기존 직선 발사를 그대로 쓴다. ThirdParty 원본은 수정하지 않는다.

### Enemy_Lusif 프리팹 (구성)
- 상태 머신, 체력, 탐지, 추적(공격 시작 거리 분리 사용), `LusifAttack`, 애니메이션 컨트롤러, 그로기 게이지(보스용 데이터), 패링 반응, 원소 반응을 붙이고 Lusif 애니메이터 컨트롤러로 바꾼다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class IEnemyAttack
    class IEnemyAttackMotion
    class LusifAttack
    class EliteAttack
    class EnemyStateMachine
    class EnemyAnimationController
    class EnemyChase
    class EnemyMeleeHitBox
    class EnemyProjectile
    class IParryReceiver
    LusifAttack ..|> IEnemyAttack
    LusifAttack ..|> IEnemyAttackMotion
    EliteAttack ..|> IEnemyAttack
    EliteAttack ..|> IEnemyAttackMotion
    EnemyStateMachine --> IEnemyAttack : 켜기·끄기, 종료 알림 구독
    EnemyStateMachine --> EnemyChase : 공격 시작 거리 확인
    EnemyAnimationController --> IEnemyAttack : 단계 알림 구독
    EnemyAnimationController ..> IEnemyAttackMotion : 선택적으로 트리거 조회
    LusifAttack ..> EnemyMeleeHitBox : 근거리 1·2, 접근 타격
    LusifAttack ..> EnemyProjectile : 원거리 창 발사
    LusifAttack ..> IParryReceiver : 근거리 1 오른쪽 타격 직전 신호
```

(`IEnemyAttackMotion`은 공격 모션 선택 계약을 가리키는 가칭이다.)

**승인된 설계 결정**
- **보스 공격은 `LusifAttack`을 새로 만든다.** 상태 머신, 애니메이션, 이펙트가 모두 적 하나에 공격 컴포넌트 하나를 전제하므로 패턴 4개를 한 컴포넌트에 담는다. `EliteAttack`과 같은 방식이다. 패턴을 데이터로 일반화해 엘리트와 합치는 방식은 이미 동작하는 엘리트 코드를 크게 바꿔야 하므로 쓰지 않는다. 판정, 투사체, 패링 신호는 이미 공용 클래스로 나뉘어 있어 중복이 크지 않다.
- **애니메이션 트리거 선택을 작은 계약으로 일반화한다.** 보스를 `EnemyAnimationController` 안에 또 하나의 특별 처리로 넣으면 적 종류가 늘 때마다 이 클래스를 고쳐야 한다. 계약은 선택적으로 찾으므로 일반 적은 바뀌지 않는다. 엘리트 콤보도 같은 계약으로 옮긴다. 계약은 트리거와 함께 거는 시점 정책을 알려 주므로, 엘리트는 콤보의 즉시 재생과 일반 공격의 단계·지연 설정을 지금처럼 유지하고, Lusif는 클립에 준비 동작이 들어 있어 공격이 시작될 때 바로 건다.
- **패턴 선택은 거리 구간과 확률이다.** 근거리 사거리 안은 근거리 1·2, 밖은 원거리와 접근 중에서 고르고, 접근은 접근 거리 이상일 때만 후보가 된다.
- **원거리 창은 보스에게서 대상 쪽으로 직선으로 날아가는 투사체다.** `Demon_Spear_Attack`을 복제해 투사체 시각물과 착탄 이펙트로 나누고, 비행·충돌·피해는 기존 `EnemyProjectile` 직선 발사를 쓴다.
- **접근 공격은 젖히기 뒤 돌진하며 내리친다.** `Lusif_AttackB`는 젖히기가 끝나고 0.08초 만에 내리치므로 돌진할 시간이 없다. 그래서 돌진 구간을 넣은 접근 전용 클립을 만든다. 돌진 이동은 위치 잡기가 꺼진 공격 상태에서 `LusifAttack`이 직접 맡는다. 대상에 일찍 닿거나 막히면 이동만 멈추고, 내리치기와 판정은 클립 시점을 따른다. 애니메이터에 돌진 종료를 따로 알리지 않아도 로직과 모션이 어긋나지 않는다.
- **패링은 근거리 1의 오른쪽 타격만이다.** 근접 판정이 실제로 들어오므로 기존 방식(막는 순간 알림)을 쓴다. 입력 순간 판정은 쓰지 않는다.
- **타격 시점은 클립에 맞춘다.** 근거리 1은 약 0.58초와 1.15초, 근거리 2와 원거리는 약 0.48초를 기준으로 예고·타격·빈틈 시간을 나눠, 합이 클립 길이와 같게 둔다.

**실패 처리 책임**
- 패턴 설정값의 유효성(확률 범위, 패링 구간 ≤ 오른쪽 타격 예고 시간, 근거리 사거리 ≤ 공격 시작 거리)은 `LusifAttack`이 Inspector 단계에서 드러낸다.
- 창 프리팹, 발사 지점, 패링 예고 지점 참조는 프리팹 구성 계약으로 본다.
- 접근 돌진 중 벽이나 NavMesh 끝에 막히면 그 자리에서 이동을 멈추고, 클립 시점에 내리친다. 별도 복구는 두지 않는다.
- 공격 대상에 패링 수신자가 없으면 신호 없이 진행한다(기존 방식).

**미결정 사항**
- 그로기 모션: Lusif에는 그로기 클립이 없다. Damage나 Idle 클립으로 대신할지, 새로 만들지 컨트롤러를 만들 때 정한다.
- 타격별 피해, 판정 크기, 거리 구간, 확률, 돌진 속도·시간은 Inspector 설정값으로 두고 구현하면서 맞춘다.
