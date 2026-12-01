# 적 추적 설계

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「상세 기획서」 9-2, 9-3, 9-7절 (칠성사이다 3D 프로젝트 / 기획 문서)

## 1. 기능 개요 및 요구사항

- **목적**: 발견한 적이 현재 조작 중인 생존 캐릭터에게 접근하고, 공격 거리에서 멈춘다.
- 캐릭터를 교체하면 추적 대상을 새 조작 캐릭터로 갱신한다.
- 퇴장 중, 비활성, 사망한 캐릭터는 추적 대상이 되지 않는다.
- 준비를 시작한 공격의 방향은 교체 때문에 바꾸지 않는다.
- 프로토타입에서는 슬롯 배정을 하지 않는다. 적마다 대상을 향해 직접 접근하고 기본 거리만 확보한다.
- **제외 범위**: 슬롯 배정, 구역 이탈 후 복귀, 공격 예고와 타격 자체, 원거리 마물의 후퇴 거리 확보. (원거리 위치 잡기는 [EnemyKitingDesign.md](./EnemyKitingDesign.md)의 `EnemyKiting`이 맡고, `EnemyChase`는 근접 전용으로 `IEnemyPositioner`를 구현한다.)

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `PartyManager.Current`는 조작 중인 캐릭터이며, 퇴장 중인 캐릭터는 `Current`가 아니다. 교체 시 `_currentIndex`가 즉시 바뀐다. (`PartyManager.cs` `Current`, `SwitchTo`)
- 조작 캐릭터가 죽으면 다음 Update에서 자동 교체된다. 그 사이, 또는 교체할 캐릭터가 퇴장 중이면 그동안 `Current`가 죽은 캐릭터일 수 있다. (`OnMemberDied`, `TryAutoSwitch`)
- 전멸하면 `IsDefeated`가 true가 된다.
- `IPartyMember`는 `Transform`과 `IsDead`를 제공한다.
- `PartyManager`에는 정적 접근점이 없고, 프로젝트에서 `FindObjectOfType`류 조회도 쓰이지 않는다.
- `EnemyPlayerDetector`는 발견 후 `enabled = false`로 자기 Update를 끈다.
- `Player` 레이어는 존재하지만 현재 어떤 플레이어 오브젝트도 사용하지 않는다(`PlayerA`는 `Default`). 그래서 발견 판정도 레이어가 아닌 `PartyManager` 기준으로 한다.
- `com.unity.ai.navigation`이 설치되어 있다. 씬에 NavMesh가 실제로 베이크돼 있는지는 확인하지 못했다.
- Enemy 폴더에는 `EnemyHealth`, `EnemyPlayerDetector`가 있었고 AI 상태 머신은 없다. (이후 구현된 `EnemyChase`와 임시 `EnemyChaseActivator`는 [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md)에서 상태 머신으로 대체한다.)

**새 제안**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 책임 확장 | `EnemyPlayerDetector` | `Enemy/` |
| 신규 | `EnemyChase` | `Enemy/` |
| 별도 설계 (본 설계 범위 밖) | `EnemyStateMachine` | `Enemy/` |
| 이후 구현 (본 설계 범위 밖) | 공격 컴포넌트 | `Enemy/` |

## 3. 클래스별 책임

### EnemyPlayerDetector (확장)
- **소유**: 감지 거리, 발견 여부(기존), `PartyManager` 참조.
- **발견 판정(기준 변경)**: 현재 추적 대상이 감지 거리 안에 처음 들어오면 한 번만 발견 알림을 낸다. 기존의 플레이어 레이어 쿼리는 쓰지 않는다. 발견 후에는 이 판정을 더 하지 않는다.
- **현재 추적 대상 제공(신규)**: 요청이 오면 `PartyManager.Current`를 읽어 살아 있고 활성 상태인 캐릭터만 대상으로 인정하고, 아니면 "대상 없음"을 돌려준다. 전멸 상태에서도 "대상 없음"이다. 이 제공은 발견 판정과 별개이므로 발견 이후에도 동작한다.
- **비책임**: 이동, 연출, 상태 전환, 대상 방향 계산.

### EnemyChase (신규, 적 프리팹마다)
- **소유**: 공격 거리(Inspector 값, 근접·원거리별), `NavMeshAgent` 참조.
- **책임**
  - 대상이 있으면 대상 위치를 목적지로 삼아 접근하고 공격 거리에서 멈춘다.
  - 대상이 바뀌면 다음 판단부터 새 대상을 향한다.
  - 대상이 없으면 제자리에 멈춘다.
- **비책임**: 발견 판정, 활성화 시점, 공격 수행, 대상 유효성 판정(`EnemyPlayerDetector`가 맡음).

### 공격 컴포넌트 (이후 구현, 경계 규칙만 확정)
- 공격 거리 안에 있는지를 다른 클래스가 읽을 수 있게 하는 기능은 공격 구현 때 `EnemyChase`에 추가한다. (현재 구현에는 없다.)
- 준비를 시작하는 순간에 현재 대상 방향을 한 번만 읽어 고정한다.
- 준비 중과 타격 시점에는 대상을 다시 읽지 않는다. 타격은 그 시점에 유효 범위 안에 있는 플레이어에게 한 번 피해를 준다. (기획서 9-2)
- 교체로 새 캐릭터가 이전 캐릭터 자리로 달려 들어오므로, 고정한 방향도 대체로 어긋나지 않는다.

### EnemyStateMachine (별도 설계: [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md))
- 발견 알림을 받으면 감지 상태로 전환하고, **감지 상태가 끝난 뒤** `EnemyChase`를 활성화한다. 기존 감지 설계의 "슬롯 추종"은 `EnemyChase`로 대체된다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class PartyManager
    class EnemyPlayerDetector
    class EnemyChase
    class EnemyStateMachine
    EnemyPlayerDetector --> PartyManager : Current 조회
    EnemyChase --> EnemyPlayerDetector : 현재 대상 조회
    EnemyStateMachine --> EnemyPlayerDetector : 발견 알림 구독
    EnemyStateMachine --> EnemyChase : 감지 상태 종료 후 활성화
```

**승인된 설계 결정**
- 대상 획득은 `EnemyPlayerDetector`가 `PartyManager.Current`를 읽어 제공한다. 대상 획득도 감지의 일부로 보며, 발견 판정도 같은 대상을 기준으로 한다(같은 메커니즘).
- 이동은 `NavMeshAgent`를 쓴다.
- Enemy 쪽에서 `PartyManager`를 아는 클래스는 `EnemyPlayerDetector`뿐이다. 유효 대상 규칙(생존, 활성, 조작 중)은 여기 한곳에 모인다.
- 의존 방향은 `Enemy → PartyManager`(단방향)이다. 플레이어 쪽은 적을 모른다.
- 적마다 직접 추적한다. 슬롯 없이 `NavMeshAgent` 목적지를 대상 위치로 둔다.

**전제 조건**: 추적하는 적은 NavMesh 위에 있어야 하며 씬에 NavMesh 베이크가 필요하다. (베이크 여부 미확인)

**미결정 사항**
- `PartyManager`를 얻는 방법 (Level 2에서 결정): 정적 `Instance` 추가(플레이어 쪽 코드 수정, 담당자 협의 필요) 또는 적 생성 시 한 번 조회해 보관.
- 대상이 잠시 없을 때(자동 교체 공백, 전멸)는 제자리 정지로 가정한다.
- 공격 거리 수치는 임시값이며 근접(`EnemyChase`)과 원거리(`EnemyKiting`)가 각자 Inspector에서 따로 소유한다. (원거리 후퇴는 [EnemyKitingDesign.md](./EnemyKitingDesign.md))
- 목적지 갱신 주기, 공격 방향 보관 방식, 정지 거리 연결 (Level 2에서 결정).
