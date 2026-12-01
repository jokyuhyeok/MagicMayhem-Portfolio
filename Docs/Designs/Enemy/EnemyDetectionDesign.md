# 적 플레이어 감지 설계

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「적 기획서」(칠성사이다 3D 프로젝트 / 기획 문서)

## 1. 기능 개요 및 요구사항

- **목적**: 대기 중인 적이 스스로 플레이어가 감지 거리 안에 들어온 것을 알아채고, 이후 계속 추격하도록 알린다.
- **범위**: 거리 기반 감지, 최초 발견 알림, 발견 연출(머리 위 빨간 !) 트리거.
- **제외 범위**: 시야 차단(벽 너머에서도 거리만 맞으면 감지), 소리 감지, 슬롯 배정과 이동, 공격 예고, 추격 한계.
- **감지 거리(임시값, Inspector 조절 가능)**

| 적 종류 | 감지 거리 |
|---|---|
| 근거리 일반 | 12m |
| 원거리 일반 | 15m |
| 엘리트 | 15m |
| 보스 | 미정 |

- 한 번 발견한 적은 거리와 상관없이 계속 추격한다. 감지 해제나 재탐색은 없다.
- 발견 연출은 처음 발견할 때 한 번만 낸다.
- 스포너나 씬 스크립트가 적에게 대상을 연결해 주지 않는다. 적이 직접 감지한다.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- 이미 구현된 클래스: `EnemyPlayerDetector`(`Enemy/`, 감지 거리 안의 플레이어 발견 판정과 발견 알림), `EnemyAlertPresenter`(`UI/`, 발견 알림 구독), `EnemyHealth`(`Enemy/`), `EnemyHealthBar`(`UI/`).
- 적 AI 상태 머신은 아직 구현 전이다. 설계는 [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md)를 따른다.
- 플레이어 쪽에는 `PartyManager`가 조작 중인 캐릭터(`Current`)를 관리한다.
- 기존 패턴은 `Enemy` 쪽 컴포넌트가 이벤트를 내보내고 `UI` 쪽이 구독해 표시하는 방식이다(`EnemyHealth.OnHealthChanged` → `EnemyHealthBar`).
- `com.unity.ai.navigation` 2.0.14가 설치되어 있다.

**변경 범위**

| 구분 | 클래스 | 위치 |
|---|---|---|
| 기존 (구독 대상이 상태 머신으로 바뀜) | `EnemyAlertPresenter` | `UI/` |
| 기존 (책임 확장: 추적 대상 제공) | `EnemyPlayerDetector` | `Enemy/` |
| 별도 설계 (본 설계 범위 밖) | `EnemyStateMachine` | `Enemy/` |

## 3. 클래스별 책임

### EnemyPlayerDetector
- **소유**: 감지 거리, 발견 여부 상태, `PartyManager` 참조.
- **책임**: 현재 조작 중인 생존 캐릭터를 기준으로, 그 캐릭터가 자기 위치 기준 감지 거리 안에 처음 들어온 순간 한 번만 발견 사실을 알린다. 한 번 발견하면 상태를 유지하며 이후 발견 판정은 하지 않는다. 같은 기준으로 요청이 오면 현재 조작 중인 생존 캐릭터를 추적 대상으로 제공한다(발견 이후에도 동작). 상세는 [EnemyChaseDesign.md](./EnemyChaseDesign.md)를 따른다.
- **비책임**: 상태 전환, 이동, 연출, 슬롯 배정.

### EnemyStateMachine (별도 설계)
- 대기 상태일 때만 `EnemyPlayerDetector`를 활성화한다.
- 발견 알림을 받으면 감지 상태로 전환하고, 감지 상태가 끝나면 `EnemyChase`를 활성화해 추적으로 넘어간다. (프로토타입은 슬롯 배정을 하지 않는다.)
- (향후 범위) 숨김과 등장 상태가 추가되면 그 구간에서는 감지를 꺼 둔다. 현재 상태 머신은 대기·감지·추적만 다룬다.
- 상세는 [EnemyStateMachineDesign.md](./EnemyStateMachineDesign.md)를 따른다.

### EnemyAlertPresenter
- `EnemyStateMachine`의 상태 변경을 구독해, 감지 상태인 동안 머리 위 빨간 !를 표시한다. (기존에는 `EnemyPlayerDetector`의 발견 알림을 구독했다.)
- 감지 판정에는 관여하지 않는다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EnemyPlayerDetector
    class EnemyStateMachine
    class EnemyAlertPresenter
    EnemyStateMachine --> EnemyPlayerDetector : 활성화/발견 알림 구독
    EnemyPlayerDetector --> PartyManager : 추적 대상 조회
    EnemyAlertPresenter --> EnemyStateMachine : 상태 변경 구독
```

**승인된 설계 결정**
- 의존 방향은 `UI → Enemy`로, 기존 `EnemyHealthBar → EnemyHealth`와 같다.
- `EnemyPlayerDetector`는 판정만 맡고 반응은 구독자가 맡는다. 시야 조건이나 다른 감지 방식을 추가해도 구독자는 바뀌지 않는다.
- 발견 판정은 상태 머신이 켠 동안만 수행한다. 발견 이후와 숨김 구간에는 발견 판정 비용이 없다.
- **발견과 추적의 동일 기준**: 발견 판정과 추적 대상 획득 모두 `PartyManager.Current`(조작 중인 생존 캐릭터만 인정)를 기준으로 한다. 퇴장 중이거나 죽은 캐릭터를 가려내려면 레이어·콜라이더 같은 물리 쿼리로는 부족하기 때문이다. 이에 따라 `EnemyPlayerDetector`는 `PartyManager`에 의존하며, 플레이어 레이어와 콜라이더 설정에는 의존하지 않는다.
- **거리 계산**: 적 위치와 대상 캐릭터 위치 사이의 구(3D) 거리를 쓴다. 지면 이동 캐릭터라 높이 차 영향은 작고, 콜라이더 표면이 아닌 캐릭터 기준점 거리라는 점은 감지 거리(12~15m)에 비해 작은 오차로 본다.
- **감지 거리 보관**: 적 프리팹별 Inspector 값으로 둔다.
- **전제 조건**: 씬에 `PartyManager`가 있어야 한다. 플레이어 레이어와 콜라이더 설정은 필요하지 않다.

**미결정 사항**
- 추격 한계(구역 경계 처리), 탐험 구역 적의 감지 방식, 보스 감지 거리와 발견 연출 (기획 미정).
- 빨간 ! 표시 시간 (Level 2에서 결정).
