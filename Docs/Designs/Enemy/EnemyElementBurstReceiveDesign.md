# 적 속성 폭발 결과 수신 설계 (4단계: 폭발 결과 수신)

**설계 수준: Level 1** (클래스 책임 중심)

출처 기획: Notion 「상세 기획서」 7-3절, 7-5절, 9-6절, 14-1절
선행 설계: [EnemyElementGaugeDesign.md](./EnemyElementGaugeDesign.md) (1단계), [EnemyElementBurstHealthDesign.md](./EnemyElementBurstHealthDesign.md) (2단계), [EnemyElementVfxDesign.md](./EnemyElementVfxDesign.md) (3단계)

## 1. 기능 개요 및 요구사항

- **목적**: 속성 폭발이 발동했을 때 직접 대상과 주변 적에게 폭발 결과를 한 번씩 전달하고, 각 적이 HP 피해와 피격 반응을 한 번씩 적용하게 한다.
- **폭발 요청 처리**: 폭발 판정 쪽(`ElementExplosionResolver`)이 폭발 요청을 받아 직접 대상과 주변 적에게 결과를 보낸다. 화면 정지·카메라 흔들림·폭발음은 이 시점에 폭발당 1회만 낸다.
- **결과 수신 순서**: 결과를 받은 적(`EnemyElementBurstReceiver`)은 다음을 순서대로 처리한다.
  1. 사망했거나 이미 처리한 폭발 ID면 무시한다.
  2. 직접/주변 구분에 맞는 HP 피해를 1회 적용한다.
  3. 피격 반응(경직과 `Hit`)을 1회 적용한다.
  4. 주변 적에게는 속성 축적을 추가하지 않고 연쇄 폭발도 일으키지 않는다.
  5. 직접 대상의 준비 상태와 해당 속성 값을 초기화한다.
  6. 엘리트·보스면 그로기 축적을 호출한다(수치는 그로기 담당).
- **`Hit` 통일**: `EnemyAnimationController`는 HP가 줄 때와 경직에 들어갈 때 모두 `Hit`을 건다. 폭발 한 번에 두 번 걸리지 않게 한 경로로 통일한다.
- **Idle/Alert**: 아직 플레이어를 발견하지 못한 적(Idle, Alert)은 경직하지 않는다. 그러나 HP가 줄면 HP 경로로 `Hit`이 걸리므로 피격 모션은 나온다.
- **사망한 적**: 준비 상태와 축적값을 정리한다(2단계에서 `EnemyHealth`가 사망 시 초기화함).
- **완료 기준**
  - 불과 번개 어느 순서로 준비해도 반대 속성 명중으로 폭발한다.
  - 주변 두 마리 이상이 피해를 받고 원래 피해는 중복되지 않는다.
  - 적마다 `Hit`은 1회이고, 화면 정지·흔들림·소리는 폭발 1회당 1번이다.
- **제외 범위**
  - 그로기 계약의 정의와 구현, 그로기 수치와 진입 연출 (그로기 담당)
  - 폭발 이펙트 에셋과 연출 프로필 에셋 제작
  - 넉백(기획 9-6의 "경직·넉백" 중 이번 단계는 경직만 다룬다)

**⑤번에 대한 설명**: 직접 대상의 준비 상태와 해당 속성 값은 폭발이 발동한 순간 1단계 게이지의 명중 처리에서 이미 초기화된다. 수신 단계는 이를 다시 초기화하지 않으며 게이지를 건드리지 않는다. 수신 경로가 게이지를 거치지 않으므로 ④(주변 적의 추가 축적과 연쇄 폭발 없음)도 구조적으로 성립한다.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**

- `EnemyHealth`(`Enemy/Health/`)는 `IDamageable`과 `IElementBurstReceiver`를 구현한다. 폭발 결과를 받으면 죽은 적과 직전에 반영한 폭발 ID를 무시하고 HP에 반영한다(2단계). 게이지가 폭발을 발동하면 원래 피해 대신 폭발 요청 알림을 내고, 사망을 확정할 때 게이지를 초기화한다. 현재 이 알림을 구독하는 곳과 `IElementBurstReceiver`를 호출하는 곳은 없다.
- `ElementBurstInfo`(속성, 피해량, 위치, 직접/주변, 폭발 ID, `Source`)와 `IElementBurstReceiver`는 `PlayerA/Combat/`에 정의만 되어 있다.
- `EnemyAnimationController`(`Enemy/Presentation/`)는 두 곳에서 `Hit`을 건다. HP가 줄고 살아 있을 때(HP 변경 알림), 그리고 경직 상태에 들어갈 때(상태 변경 알림, 진행 중이던 공격 트리거도 함께 지운다).
- `EnemyStateMachine.Stagger(duration, attackDelay)`는 죽음·Idle·Alert 상태면 무시하고, 그 외에는 하던 일을 끊고 경직한다. 패링 반응(`EnemyParryReaction`)이 같은 진입점을 쓴다.
- 화면 정지·카메라 흔들림·소리는 `GameFeel.Play(profile)`가 한 번에 낼 수 있다(`GameFeelProfile`이 시간 배율, 흔들림, 소리를 담음). 폭발용 프로필 에셋은 없다.
- `ElementExplosionResolver`와 그로기 클래스는 코드에 없다. 그로기는 HUD(`CombatHudView`)에 표시 함수만 있다.
- 적 전체를 모아 둔 등록소는 없다. 조준 후보 등록소(`TargetRegistry`)는 `ITargetable`만 담는다.

**미확인**: 폭발 반경 판정에 쓸 충돌 레이어 구성은 조사하지 않았다.

**새 제안**

| 구분 | 대상 | 위치 |
|---|---|---|
| 신규 | `ElementExplosionResolver` | 씬에 하나. 위치는 Level 2에서 결정 |
| 신규 | `EnemyElementBurstReceiver` | `Enemy/Health/` |
| 변경 | `EnemyHealth` (폭발 수신 책임 제거, HP 피해 입구 공개) | `Enemy/Health/` |
| 변경 | `EnemyAnimationController` (`Hit` 입구 통일) | `Enemy/Presentation/` |
| 유지 | `EnemyStateMachine`, `EnemyElementGauge`, `EnemyElementVfx`, `IElementBurstReceiver`, `ElementBurstInfo` | |

## 3. 클래스별 책임

### ElementExplosionResolver (신규, 씬에 하나)

- **책임**
  - 폭발 요청을 받아 폭발 ID를 부여한다.
  - 폭발 중심 주변의 적을 겹침 판정으로 찾아, 직접 대상과 주변 적을 구분하고 각각의 피해량을 정해 폭발 결과 수신 계약으로 결과를 보낸다.
  - 화면 정지·카메라 흔들림·폭발음을 폭발당 한 번 낸다.
- **소유**: 폭발 반경과 직접/주변 피해 수치에 대한 참조, 연출 프로필에 대한 참조.
- **비책임**: 게이지 조회·변경, HP 적용, 피격 반응, 그로기 처리. 적 내부는 수신 계약만 안다.

### EnemyElementBurstReceiver (신규, 적마다)

- **소유**: 처리한 폭발 ID의 기억.
- **책임**
  - 자기 `EnemyHealth`의 폭발 요청 알림을 받아 Resolver에 전달한다.
  - 폭발 결과 수신 계약을 구현해 수신 순서 ①~③과 ⑥의 호출 지점을 수행한다.
    - 사망했거나 이미 처리한 폭발 ID면 무시한다.
    - 직접/주변에 맞는 HP 피해를 1회 적용한다.
    - 경직을 요청한다. 경직 요청이 무시되는 상태(Idle, Alert)에서는 경직 없이 HP 경로의 `Hit`만 남는다.
    - 엘리트·보스면 그로기 축적을 호출한다. 이번 단계에서는 호출 지점과 전달 정보(직접/주변 구분)만 정하고 구현은 그로기 담당 설계로 미룬다.
- **비책임**: 게이지 변경(폭발 소비는 이미 끝남), `Hit` 직접 걸기, 폭발 범위 판정, 연출.

### EnemyHealth (변경)

- **제거되는 책임**: 폭발 결과 수신 계약의 구현과 폭발 ID 기억. 2단계에서 맡았던 이 일은 `EnemyElementBurstReceiver`로 넘어간다.
- **새 책임**: 게이지를 거치지 않는 HP 피해 입구를 공개한다. 죽은 적을 무시하는 규칙과 사망 처리(사망 시 게이지 초기화 포함)는 그대로 이 입구 안에서 일어난다.
- **기존 책임 유지**: HP 관리, HP 변경 알림, 사망 판정과 알림, 일반 명중의 게이지 연동, 폭발 요청 알림.

### EnemyAnimationController (변경)

- **새 책임**: `Hit`을 거는 입구를 하나로 모으고, 같은 프레임에 이미 `Hit`을 걸었으면 중복 호출을 건너뛴다. HP가 줄 때와 경직에 들어갈 때 모두 이 입구를 쓴다.
- **기존 동작 유지**: 경직 진입 시 공격 트리거 정리, 사망 시 `IsDead` 설정, 공격 단계에 맞춘 `Attack` 트리거.
- **비책임**: 폭발 여부 판단. 폭발인지 일반 명중인지 구분하지 않는다.

### EnemyStateMachine (유지)

- 변경 없음. 경직 요청과 죽음·Idle·Alert 무시 규칙을 그대로 쓴다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EnemyHealth
    class EnemyElementBurstReceiver
    class ElementExplosionResolver
    class EnemyStateMachine
    class EnemyAnimationController
    class GameFeel
    EnemyElementBurstReceiver --> EnemyHealth : 폭발 요청 구독 / HP 피해 적용
    EnemyElementBurstReceiver --> EnemyStateMachine : 경직 요청
    EnemyElementBurstReceiver --> ElementExplosionResolver : 폭발 요청 전달
    ElementExplosionResolver ..> EnemyElementBurstReceiver : IElementBurstReceiver로 결과 전달
    ElementExplosionResolver --> GameFeel : 정지·흔들림·소리 1회
    EnemyAnimationController --> EnemyHealth : HP 변경 구독
    EnemyAnimationController --> EnemyStateMachine : 상태 변경 구독
```

**승인된 설계 결정**

- **수신 책임은 새 클래스로 옮긴다.** 2단계에서 `EnemyHealth`가 맡기로 한 폭발 수신 계약과 폭발 ID 기억을 `EnemyElementBurstReceiver`로 이동한다. 수신 순서(중복 무시, HP, 피격 반응, 그로기 호출)가 한 곳에 모이고, `EnemyHealth`는 HP와 사망에만 책임을 진다. 2단계 문서의 "`EnemyHealth`가 폭발 수신"은 이 결정으로 바뀐다.
- **요청 전달은 수신 컴포넌트가 맡는다.** 적 전체를 모아 둔 등록소가 없으므로, 적마다 붙는 수신 컴포넌트가 자기 `EnemyHealth`의 요청을 Resolver에 넘긴다. Resolver는 주변 적을 등록소 없이 겹침 판정으로 찾아 수신 계약만 호출한다. 수신 컴포넌트가 요청 전달과 결과 수신 두 일을 함께 맡는 것이 이 선택의 대가다.
- **`Hit`은 컨트롤러에서 프레임당 1회로 통일한다.** 폭발은 HP 감소와 경직 진입이 같은 프레임에 겹치지만, 애니메이터 트리거 하나가 덮어쓰이는 정도라 실제로 두 번 재생되지는 않는다. 이를 규칙으로 보장하려고 `Hit`을 거는 입구를 하나로 모은다. 수신 쪽은 HP와 경직만 처리하고 `Hit`을 직접 걸지 않으며, 기존 일반 명중과 패링 경직의 `Hit` 동작은 그대로다.
- **그로기는 호출 지점만 남긴다.** 그로기 계약은 그로기 담당이 정의한다. 이번 단계 코드에는 그로기 호출이 없고, 수신 순서의 마지막 단계로 위치와 전달 정보(직접/주변)만 문서에 둔다.
- **Idle/Alert 경직 무시는 그대로 둔다.** 아직 플레이어를 발견하지 못한 적이 경직하지 않는 것은 패링 경직과 같은 규칙이고, 피격 모션은 HP 경로로 나오므로 이상 동작이 아니라 의도된 동작이다.
- **폭발 소비와 직접 대상 초기화는 게이지에서 끝난다.** 수신 단계는 게이지를 모르며, 이로 인해 주변 적에게는 추가 축적, 연쇄 폭발, 폭발 소비가 적용되지 않는다. 다만 주변 적이 폭발 피해로 사망하면 2단계의 사망 시 초기화에 따라 게이지가 전체 초기화된다.

**핵심 성공 조건**

- 같은 폭발 ID가 두 번 들어와도 HP와 경직이 한 번만 적용된다.
- 폭발 하나로 주변 두 마리 이상이 각각 한 번씩 피해를 받고, 화면 정지·흔들림·소리는 한 번만 난다.
- 폭발로 인한 경직과 HP 피해가 한 프레임에 겹쳐도 `Hit`은 한 번만 재생된다.
- Idle/Alert 상태의 적은 폭발 피해와 `Hit`은 받지만 경직하지 않는다.
- 주변 적의 게이지 값과 준비 상태는 폭발 결과를 받아도 변하지 않는다. 단, 폭발 피해로 사망한 적은 사망 시 초기화로 정리된다.

**미결정 사항 (Level 2에서 결정)**

- 폭발 반경, 직접/주변 피해량(기획 임시값: 반경 약 3m, 일반 명중 2~3회 분량), 폭발용 경직 시간을 어느 수치 에셋에 둘지.
- Resolver가 폭발 중심을 정하는 방법(원래 명중 위치 사용 여부)과 폭발 ID 부여 방식.
- 연출 프로필 에셋의 제작 범위. 이번 단계에 포함할지 정한다.
- 그로기 호출 지점에서 전달할 정보의 형태(그로기 담당과 맞춘다).
