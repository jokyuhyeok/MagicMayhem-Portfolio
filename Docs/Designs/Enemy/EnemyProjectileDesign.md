# 적 투사체(EnemyProjectile) 설계

**설계 수준: Level 1** (클래스 책임 중심)

관련 설계: [EnemyKitingDesign.md](./EnemyKitingDesign.md), [EnemyAttackInterfaceDesign.md](./EnemyAttackInterfaceDesign.md), [EnemyMeleeAttackDesign.md](./EnemyMeleeAttackDesign.md)

## 1. 기능 개요 및 요구사항

- **목적**: 원거리 적이 쏘는 투사체 한 발. 날아가서 플레이어에게 한 번 피해를 주고 사라진다.
- **이동**: 구간 SphereCast로 이동한다. 사거리와 수명이 다하면 피해 없이 사라진다.
- **착탄**: 플레이어(`IDamageable`)에 닿으면 한 번만 피해를 주고 사라진다. 벽 등 피해를 받지 않는 대상에 닿으면 피해 없이 사라진다.
- **충돌 대상**: 플레이어에게만 맞는다. 자기 자신과 다른 적은 무시(통과)한다.
- **피해 전달**: `DamageInfo`(Amount, Point, Direction, Source)로 전달한다. **패링 신호는 보내지 않는다**(완료 기준: 일반 마물에는 패링 구간이 없다). 코드 주석으로 이 의도를 분명히 적는다.
- **소멸 지점**: 사라지는 처리는 한 메서드에 모은다.
- **제외 범위**: 최종 VFX(트레일, 착탄 이펙트), 투사체를 만들어 발사하는 원거리 공격 구현체(별도 설계), 유도, 범위 피해, 풀링.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조** (`Assets/01_Scripts` 코드 기준)
- `PlayerAProjectile`: `Rigidbody` 없이 `Transform`을 직접 옮기고, 이번 프레임 이동 구간만큼 SphereCast로 막히는 곳을 찾는다. 소멸은 한 메서드(`Despawn`)에서 하고 실제 동작은 `Destroy`다. 다만 착탄 지점의 구 범위 피해와 유도가 있어 적용 투사체보다 복잡하다.
- `CombatHit`: `IsOwn`(공격한 쪽 루트 아래 콜라이더인지)과 `TryGetNearest`(자신을 뺀 가장 가까운 충돌)를 제공한다. 다른 적을 거르는 기능은 없다.
- `EnemyMeleeAttack`: 피해 대상에서 자기 자신과 `EnemyHealth`가 있는 다른 적을 제외한다. 레이어가 아니라 컴포넌트로 적을 구분하고, 대상 레이어 기본값은 전체다.
- `Player` 레이어는 존재하지만 현재 플레이어 오브젝트가 쓰지 않는다(`PlayerA`는 `Default`, [EnemyChaseDesign.md](./EnemyChaseDesign.md) 확인 내용). 그래서 레이어만으로는 플레이어를 가려내기 어렵다.
- `IDamageable.TakeDamage(DamageInfo)`가 피해 전달 계약이다. `IParryReceiver`, `ParrySignal`이 있지만 일반 마물은 쓰지 않는다.
- `Redcode.Pools`는 `MonsterPool`이 공유 풀로, `WaveMonster`가 풀 참조를 받아 반납하는 방식으로 쓴다. 투사체용 풀은 없다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 신규 | `EnemyProjectile` | `Enemy/` |
| 신규 (비주얼) | 투사체 프리팹과 임시 비주얼(색 구체 등) | `Assets/02_Prefabs` |
| 재사용 | `CombatHit`, `IDamageable`, `DamageInfo` | `PlayerA/Combat` (변경 없음) |
| 이번 범위 밖 | 원거리 공격 구현체 | `Enemy/` |

## 3. 클래스별 책임

### EnemyProjectile (신규, 투사체 프리팹마다)
- **소유**: 비행 수치(속도, 반지름, 사거리, 수명), 충돌 대상 레이어, 발사 때 받은 방향·피해량·발사한 오브젝트(자기 판정 기준이 되는 루트 포함), 남은 사거리와 경과 시간.
- **책임**
  - 발사되면 정해진 방향으로 날아간다. 이번 프레임 이동 구간에서 자신과 다른 적을 제외한 가장 가까운 충돌을 찾는다.
  - 충돌 대상이 피해를 받을 수 있으면 한 번만 피해를 주고 사라진다. 피해를 받을 수 없는 대상(벽 등)에 닿으면 피해 없이 사라진다.
  - 사거리나 수명 중 먼저 다한 쪽에서 피해 없이 사라진다.
  - 사라지는 처리를 한 곳에 모은다. 풀링을 붙일 때 이 처리와 발사 쪽만 바꾸면 되도록 한다(코드에 TODO로 남긴다).
- **비책임**: 투사체를 만들고 발사 방향·피해량을 정하는 일(공격 구현체), 피해량의 결정, 패링 신호 전송, 유도, 범위 피해, 최종 VFX.

### 원거리 공격 구현체 (이번 범위 밖, 경계만 확정)
- ([EnemyRangedAttackDesign.md](./EnemyRangedAttackDesign.md)에서 설계) `IEnemyAttack` 구현체가 투사체를 생성하고 발사 시 방향·피해량·발사한 오브젝트를 넘긴다. 피해량은 공격이 소유하는 데이터다(근접 공격의 피해량 소유와 같은 원칙).

### CombatHit, IDamageable, DamageInfo (재사용)
- 변경하지 않는다. 투사체는 이들을 읽기만 한다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EnemyProjectile
    class RangedAttack["원거리 공격 구현체 (범위 밖)"]
    class CombatHit
    class IDamageable
    RangedAttack ..> EnemyProjectile : 생성 / 발사 (방향·피해량)
    EnemyProjectile ..> CombatHit : 자신 판정
    EnemyProjectile ..> IDamageable : 착탄 시 피해 전달
```

**승인된 설계 결정**
- **수치 소유는 둘로 나눈다.** 비행 수치(속도, 반지름, 사거리, 수명)는 투사체 프리팹의 Inspector 값으로 두고, 피해량은 발사할 때 공격 구현체가 넘긴다. 같은 투사체 프리팹을 공격마다 다른 피해량으로 재사용할 수 있고, `EnemyMeleeAttack`이 피해량을 자기가 소유하는 것과 일관된다.
- **충돌 규칙은 한 번의 SphereCast에서 처리한다.** 자기 자신과 `EnemyHealth`가 있는 다른 적은 통과시키고, `IDamageable`이면 피해를 준 뒤 사라지며, 아니면(벽 등) 피해 없이 사라진다. 적 구분은 `EnemyMeleeAttack`과 같은 컴포넌트 기준이며, "다른 적 무시" 판정은 투사체 안에 둔다. 플레이어 쪽 공용 `CombatHit`은 수정하지 않으며, 두 번째 사용처가 생기면 그때 공용 유틸로 정리한다.
- **충돌 레이어 마스크는 Inspector로 두되, 플레이어 레이어가 아직 쓰이지 않으므로 기본값은 근접 공격과 같은 전체 레이어**다.
- **피해는 단일 대상에 한 번**이다. `PlayerAProjectile`의 구 범위 피해는 따르지 않는다.
- **패링 신호는 보내지 않는다.** 일반 마물에는 패링 구간이 없다는 기획에 따른다.
- **풀링은 이번에 적용하지 않는다.** `Instantiate`/`Destroy`를 쓰고 소멸을 한 곳에 모은다. 근거는 적 투사체의 발사 빈도가 낮고, 최종 VFX가 정해지지 않았으며, 풀 소유자와 반납 흐름을 정할 사용처(원거리 공격 구현체)가 아직 없다는 점이다. `Redcode.Pools` 적용 시 `MonsterPool`·`WaveMonster`의 방식(공유 풀 + 풀 참조 반납)을 참고한다.
- **의존 방향**은 `원거리 공격 구현체 → EnemyProjectile → CombatHit·IDamageable`로 단방향이다. 투사체는 플레이어 클래스를 직접 알지 않는다.
- **이펙트 연결 결정**: 비행 이펙트는 투사체 프리팹의 자식이고(`Body`는 투사체와 함께 사라진다), 꼬리(`Trail`)는 Inspector 참조(`_trail`)로 받아 소멸 시 부모에서 떼어 새 입자만 멈추고 `_trailFadeTime` 뒤에 지운다. 착탄 이펙트는 프리팹 참조(`_hitVfx`)이며 **무언가에 닿았을 때만**(피해 여부와 무관하게 벽 포함) 충돌 지점에 충돌 면 법선 방향으로 만든다. 사거리·수명 만료는 폭발 없이 꼬리만 정리한다. 착탄 이펙트 프리팹은 루트 Stop Action = Destroy로 스스로 사라진다. 이펙트 프리팹 구성은 `Assets/05_VFX/Enemy/Orb_*Vfx`, 단계(예고·타격) 재생은 [EnemyRangedAttackDesign.md](./EnemyRangedAttackDesign.md)의 `EnemyRangedAttackVfx`가 맡는다.

**성공 조건**
- 플레이어에게 닿으면 `IDamageable`에 한 번만 피해를 주고 사라진다.
- 자기 자신과 다른 적은 통과하고, 벽에서는 피해 없이 사라진다.
- 사거리나 수명을 넘기면 피해 없이 사라진다.
- 패링 신호를 보내지 않는다.

**미결정 사항 (Level 2에서 결정)**
- 이동을 처리하는 시점(`Update` 또는 `FixedUpdate`)과 시간 정지(히트스톱) 중 처리.
- ~~소멸 시 착탄 알림이나 임시 이펙트를 남길지.~~ → 결정됨: 아래 "이펙트 연결 결정" 참고.
