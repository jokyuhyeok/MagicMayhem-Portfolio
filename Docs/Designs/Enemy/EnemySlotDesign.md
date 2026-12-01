# 적 접근 슬롯 배정 설계

**설계 수준: Level 1** (클래스 책임 중심)

관련 설계: [EnemyChaseDesign.md](./EnemyChaseDesign.md), [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md)

## 1. 기능 개요 및 요구사항

- **목적**: 여러 근접 적이 플레이어 한 점으로 몰리지 않고 서로 다른 방향에서 접근한다.
- **범위**: 근접 적(`EnemyChase`)의 목적지를 "대상 위치"에서 "자기 슬롯 위치"로 바꾼다. 슬롯은 대상 주위에 배치한 고정 링이며, 적마다 서로 다른 슬롯 하나를 점유한다.
- **슬롯 배치**: 대상 주위에 같은 각도 간격으로 N개를 둔다. 각도는 월드 기준으로 고정하고 대상의 회전을 따라 돌리지 않는다. 슬롯 개수와 반경은 설정값이다. 초기값은 8개, 반경은 공격 정지 거리(2m) 부근이며 확정값이 아니다. 구현 후 계측 도구(`EnemyCrowdProbe`)로 조정한다.
- **제외 범위**
  - 슬롯이 가득 찬 적의 대기 행동 (후속 작업 F2)
  - 공격 가능 판정의 변경 (F3)
  - 공격 중 회피 우선순위 조정 (F4)
  - 원거리 적(`EnemyKiting`)

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `EnemyChase`는 0.2초마다 `SetDestination(target.position)`을 호출하므로 모든 적의 목적지가 같다.
- `EnemyStateMachine`은 `Chase` 상태에서만 위치 잡기 컴포넌트를 켜고, 공격·경직·사망에서는 끈다. `EnemyChase`의 켜짐과 꺼짐이 곧 추적 중 여부이므로 슬롯 획득과 반납 시점으로 쓸 수 있다.
- `EnemyChase`는 `Awake`에서 스스로 꺼 둔다. 따라서 상태 머신이 처음 켜기 전에 외부에서 참조를 넣을 수 있다.
- 추적 대상은 `EnemyPlayerDetector.CurrentTarget`이며 `PartyManager.Current`에서 온다. 파티 교체로 대상이 바뀔 수 있다.
- 적은 `Spawn.Wave.MonsterPool.Get`으로 풀에서 꺼내진다. `Get`이 웨이브 정보 설정(`Setup`)과 위치 배치(`Warp`)를 한다. 풀 인스턴스는 재사용된다.
- 현재 테스트 씬의 일부 적은 풀을 거치지 않고 씬에 직접 배치돼 있다.

**새로 추가하거나 바뀌는 클래스**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 신규 | `EnemySlotAllocator` | `Enemy/Movement/` |
| 수정 | `EnemyChase` | `Enemy/Movement/` |
| 수정 | `MonsterPool` | `Spawn/Wave/` |
| 변경 없음 | `IEnemyPositioner`, `EnemyStateMachine`, `EnemyKiting`, `EnemyPlayerDetector` | |

## 3. 클래스별 책임

### EnemySlotAllocator (신규)
- 대상 주위의 슬롯을 만들고, 적의 요청에 따라 빈 슬롯을 배정하고 반납을 받는다.
- 요청한 적에게 해당 슬롯의 현재 월드 위치(대상의 현재 위치 기준)를 알려 준다.
- 소유 데이터: 대상별 슬롯 목록, 슬롯과 점유자의 대응, 슬롯 개수·반경 설정.
- 씬에 하나 두는 컴포넌트다. 적의 상태, 공격 가능 판정, 소환에는 관여하지 않는다.

### EnemyChase (수정)
- 슬롯 할당기 참조를 외부에서 받는 초기화 진입점(`Initialize`)을 제공한다.
- 켜질 때 할당기에 슬롯을 요청하고, 꺼질 때 반납한다.
- 추적 중에는 대상 위치 대신 배정받은 슬롯의 위치를 목적지로 쓴다.
- 할당기 참조가 없거나 슬롯을 받지 못했다면 지금처럼 대상 위치로 접근한다. 슬롯이 가득 찬 경우의 대기 행동은 F2에서 대체한다.
- 소유 데이터: 자기가 점유한 슬롯.

### MonsterPool (수정)
- 씬에 놓인 슬롯 할당기를 참조로 가진다(Inspector 연결).
- 풀에서 적을 꺼낼 때마다 그 적의 `EnemyChase`에 할당기를 넣어 준다. 풀 인스턴스는 재사용되므로 꺼낼 때마다 한다.

### 변경 없는 클래스
- `EnemyPlayerDetector`는 슬롯 기준 대상을 알려 주는 역할 그대로다.
- `EnemyStateMachine`은 `EnemyChase`를 켜고 끄는 지금 방식을 유지한다. 반납용 별도 알림 경로는 만들지 않는다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    MonsterPool --> EnemySlotAllocator : 씬 참조 보유
    MonsterPool ..> EnemyChase : 꺼낼 때 할당기 주입
    EnemyStateMachine --> EnemyChase : 켜고 끔
    EnemyChase --> EnemySlotAllocator : 슬롯 요청·반납·위치 조회
    EnemyChase --> EnemyPlayerDetector : 현재 대상 조회
```

- 의존 방향은 `MonsterPool → EnemySlotAllocator`, `EnemyChase → EnemySlotAllocator`이다. 할당기는 적 클래스를 모른다.
- 슬롯 수명은 `EnemyChase`의 켜짐과 꺼짐에 맞춘다. 사망, 경직, 공격 진입, 풀 반납 모두 `EnemyChase`가 꺼지면서 반납된다. (공격·경직 중에는 반납하지 않도록 [EnemySlotWaitDesign.md](./EnemySlotWaitDesign.md)에서 변경한다.)

### 승인된 설계 결정

| # | 결정 | 근거 |
|---|---|---|
| 1 | 고정 링 슬롯 방식 | 적마다 반드시 다른 지점을 갖고, F2의 바깥 링 대기로 확장하기 쉽다. |
| 2 | 할당기는 씬에 두는 컴포넌트이며, 참조는 적 스포너(`MonsterPool`)가 `EnemyChase`의 `Initialize`로 주입한다. | 적이 씬 조회를 하지 않게 하고, 정적 싱글톤의 Play 모드 재진입 문제를 피한다. 소환 진입점에서 한 번에 연결한다. |
| 3 | 슬롯 개수와 반경은 설정값 (초기 8개, 공격 정지 거리 부근) | 수치는 계측으로 조정한다. |
| 4 | 슬롯 각도는 월드 기준 고정 | 대상이 회전해도 적들이 자리를 바꿔 흔들리지 않는다. |

### 영향과 가정
- 풀을 거치지 않고 씬에 직접 둔 적(테스트 씬 일부, `EnemyCrowdProbe` 스폰 적)은 주입을 받지 못해 기존 방식(대상 위치 접근)으로 동작한다. 이런 적도 슬롯을 쓰게 하려면 별도 주입 경로가 필요하다. 필요성은 구현 때 판단한다.
- 초기화·복원 흐름에서도 슬롯 반납이 일어난다. 확인됨: `EnemyRestorer`의 상태 적용이 `EnemyStateMachine.ResetState`를 부르고, 이것이 대기 또는 사망 상태로 전환하면서 위치 잡기 컴포넌트를 끈다. 따라서 `EnemyChase`가 꺼지며 반납되는 설계와 호환된다. (Codex 독립 리뷰로 확인하고 코드를 직접 읽어 재확인했다.)

### 미결정 사항 (Level 2에서 결정)
- 슬롯이 가득 차거나 슬롯 위치가 NavMesh 밖일 때의 처리 (F2와 함께 정한다).
- 빈 슬롯 중 어느 것을 고를지의 기준, 재배정 시점.
- 대상이 파티 교체로 바뀔 때 슬롯을 옮기는 방식.
