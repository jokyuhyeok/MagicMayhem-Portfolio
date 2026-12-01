# 전투 HUD 연결 가이드

작성일: 2026-11-13 · 대상: 플레이어 담당(최재원, 조규혁), 성장·진행 담당(안광희), 적 담당(유승훈)

HUD는 **표시만** 한다. 체력 계산, 교체 판정, 쿨타임 계산 같은 게임 규칙은 HUD에 없다.
기능 쪽에서 값이 바뀔 때 `CombatHudView`의 메서드를 호출하면 화면이 바뀐다.

> 주의: 이 문서의 스크립트와 프리팹 연결은 Unity에서 컴파일·실행 확인을 거치지 않은 상태로 전달됐다.
> 처음 열 때 콘솔 오류와 Inspector의 빈 연결부터 확인한다.

## 1. 파일

| 파일 | 역할 |
| --- | --- |
| `Assets/07_UI/CombatHUD/CombatHUD.prefab` | HUD 프리팹. 씬에 하나 올린다. |
| `Assets/01_Scripts/UI/CombatHudView.cs` | **연결 창구.** 프리팹 맨 위 오브젝트에 붙어 있다. |
| `Assets/01_Scripts/UI/HudCardOrder.cs` | 교체 연출 중 올라오는 카드를 앞에 그린다. 애니메이션이 호출하므로 직접 부르지 않는다. |
| `Assets/01_Scripts/UI/MinimapView.cs` | 구워 둔 미니맵 이미지에서 플레이어 주변을 보여준다. |
| `Assets/07_UI/CombatHUD/Animations/` | 교체 연출 클립 4개와 Animator. |

씬에서 HUD를 쓰려면 `CombatHUD` 프리팹을 Hierarchy에 올리고, 기능 스크립트에서 `CombatHudView`를 참조한다.

```csharp
[SerializeField] private UI.CombatHudView _hud;
```

## 2. 호출할 메서드

캐릭터는 `HudCharacter.A`(대리), `HudCharacter.B`(부장)로 구분한다.

### 캐릭터 카드

| 메서드 | 언제 호출 | 화면 변화 |
| --- | --- | --- |
| `SetHealth(character, current, max)` | 체력이 바뀔 때마다. 시작할 때 한 번도 호출한다. | 해당 캐릭터의 체력바와 숫자 |
| `SetDead(character, true/false)` | 사망 / 소생 | 초상·체력 영역이 붉어짐 / 해제 |
| `ShowActiveCharacter(character)` | **교체가 성공했을 때만** | 두 카드가 자리를 바꾸는 연출 |
| `ShowActiveCharacter(character, instant: true)` | 시작 상태를 맞출 때, 체크포인트 복귀 직후 | 연출 없이 바로 자리 변경 |
| `SetCharacterName(character, name)` | 시작할 때 | 이름 글자 (글자를 연결했을 때만) |

- 체력은 캐릭터별로 따로 넣는다. 교체해도 HUD가 값을 섞지 않는다.
- `ShowActiveCharacter`는 이미 그 캐릭터가 표시 중이면 아무 일도 하지 않는다. 실패한 입력에 호출해도 연출이 반복되지 않지만, 성공했을 때만 호출하는 것이 기준이다.
- 사망 자동 교체도 같은 메서드를 쓴다. 순서는 `SetDead(죽은 캐릭터, true)` → `ShowActiveCharacter(생존 캐릭터)`.

### 교체 칸

| 메서드 | 언제 호출 | 화면 변화 |
| --- | --- | --- |
| `SetSwapState(HudSwapState.Ready)` | 교체할 수 있을 때 | 밝은 칸 |
| `SetSwapState(HudSwapState.Locked)` | 이전 캐릭터 퇴장 중, 쿨타임 중 | 흐린 칸 |
| `SetSwapState(HudSwapState.Disabled)` | 돌아갈 캐릭터가 사망 | 흐린 칸, 쿨타임 덮개 제거 |
| `SetSwapCooldown(remaining, duration)` | 교체 쿨타임이 도는 동안 | 덮개가 시계방향으로 걷힘 |

현재 `Locked`와 `Disabled`는 둘 다 "흐린 칸"으로 보인다. 퇴장 잠금·쿨타임·사망을 서로 다른 모양으로 구분하는 외형은 아직 없다.

### 스킬 칸

칸 번호는 왼쪽부터 0, 1, 2다 (프리팹의 `Skill_01`, `Skill_02_Locked`, `Skill_03`).

| 메서드 | 언제 호출 | 화면 변화 |
| --- | --- | --- |
| `SetSkillLocked(index, true/false)` | 미습득 / 습득 | 자물쇠 표시와 흐린 칸 / 아이콘 표시 |
| `SetSkillCooldown(index, remaining, duration)` | 쿨타임이 도는 동안 매 프레임 | 덮개가 걷히고, 0이 되는 순간 테두리가 한 번 커졌다 돌아옴 |
| `SetSkillIcon(index, sprite)` | 교체로 조작 캐릭터가 바뀔 때 | 그 캐릭터의 스킬 아이콘으로 변경 |

- 쿨타임은 현재 조작 캐릭터의 값을 넣는다. 교체하면 새 캐릭터의 남은 쿨타임으로 다시 호출한다. HUD는 캐릭터별 쿨타임을 기억하지 않는다.
- 잠긴 칸에는 `SetSkillCooldown`이 무시된다.
- 프리팹 기본 상태: 0번·2번 칸은 열림, 1번 칸은 잠김. 프로토타입은 첫 스킬만 쓰므로 시작할 때 `SetSkillLocked`로 실제 상태를 한 번 맞춘다.

### 엘리트·보스 (적 담당)

| 메서드 | 화면 변화 |
| --- | --- |
| `SetEliteVisible(true/false)` | 상단 중앙 영역 전체 표시 / 숨김 |
| `SetEliteHealth(current, max)` | 붉은 체력바 |
| `SetEliteGroggy(ratio)` | 노란 그로기 바 (0~1) |
| `SetEliteName(name)` | 이름 글자 (글자를 연결했을 때만) |

화면 중앙의 일반 적 체력바 3개(`NormalEnemyHP_Preview`)는 배치 예시다. 실제 적을 따라다니지 않으며, 연결할 메서드도 없다. 실제 구현 때는 끄거나 지운다.

## 3. 연결 예시

실제 이벤트 이름과 캐릭터 구분 방법은 담당자가 정한다. 아래는 `PartyManager.Switched`에 붙이는 형태의 예시다.

```csharp
using UnityEngine;
using UI;

public class CombatHudBinder : MonoBehaviour
{
    [SerializeField] private CombatHudView _hud;
    [SerializeField] private PartyManager _party;

    private void OnEnable()
    {
        _party.Switched += OnSwitched;
    }

    private void OnDisable()
    {
        _party.Switched -= OnSwitched;
    }

    private void OnSwitched(IPartyMember previous, IPartyMember next)
    {
        _hud.ShowActiveCharacter(ToHudCharacter(next));
    }

    // 파티 멤버가 A인지 B인지 구분하는 방법은 플레이어 담당이 정한다.
    private HudCharacter ToHudCharacter(IPartyMember member)
    {
        return HudCharacter.A;
    }
}
```

체력도 같은 식으로, 각 캐릭터의 체력 변경 시점에서 `_hud.SetHealth(...)`를 호출한다.

## 4. 연결을 끝낸 뒤 할 일

1. `CombatHUD` 맨 위 오브젝트의 `CombatHudView`에서 **Preview Swap On Click**을 끈다.
   켜져 있으면 교체 칸을 마우스로 누를 때 연출만 재생된다. 실제 교체 판정이 아니다.
2. 시작할 때 한 번씩 호출해 초기 상태를 맞춘다: 두 캐릭터의 `SetHealth`, `ShowActiveCharacter(시작 캐릭터, instant: true)`, 세 칸의 `SetSkillLocked`, `SetSwapState(Ready)`.
3. 엘리트가 없는 구간에서는 `SetEliteVisible(false)`를 호출한다. 프리팹 기본은 보이는 상태다.

## 5. 글자

프리팹에는 글자가 없고 빈 자리(`..._TextAnchor`)만 있다. 글자를 만들어 넣은 뒤 `CombatHudView`의 아래 칸에 끌어다 놓으면 메서드가 글자도 같이 바꾼다. 비워 두면 그 부분만 건너뛴다.

| Inspector 칸 | 글자를 둘 자리 |
| --- | --- |
| Card A / Card B → Name Text | `PlayerStatus/CharCard_A(B)/Name_TextAnchor` |
| Card A / Card B → Hp Text | `PlayerStatus/CharCard_A(B)/HPValue_TextAnchor` |
| Skills → Cooldown Text | 각 스킬 칸 안 (자리 없음, 칸 중앙에 새로 만든다) |
| Elite → Name Text | `EliteAndBossStatus/EnemyName_TextAnchor` |

키 안내 글자(E, Q, R 등)는 각 칸의 `ActionName_TextAnchor`에 넣는다. 코드로 바꾸는 메서드는 없다.

## 6. 건드리면 안 되는 것

- **`CharCard_A`, `CharCard_B`의 위치·크기**: 교체 애니메이션이 값을 덮어쓴다. 위치를 바꾸려면 애니메이션 4개도 같이 바꿔야 한다. 두 카드를 함께 옮길 때는 부모 `PlayerStatus`를 옮긴다.
- **`CharCard_A/B` 안의 `Dim`, `ActiveRing`, `ActiveAccent`의 투명도**: 애니메이션이 제어한다.
- **`CharCard_A/B`, 그 안의 `Dim`·`ActiveRing`·`ActiveAccent`의 이름**: 애니메이션이 이름으로 찾는다. 바꾸면 연출이 멈춘다.
- **Animator의 상태 이름** (`PortraitAIdle`, `PortraitBIdle`, `PortraitFlipToA`, `PortraitFlipToB`): `CombatHudView`가 이름으로 재생한다.
- **체력바 `Fill`의 Fill Amount**: 직접 바꾸지 말고 `SetHealth`를 쓴다.

## 7. 아직 없는 것

- 퇴장 잠금 / 쿨타임 / 사망 비활성을 구분하는 교체 칸 외형
- 체력이 줄거나 찰 때의 부드러운 보간 (지금은 즉시 바뀜)
- 미니맵의 적·처리반·목표 아이콘 (담당 미배정)
- 목적지 글자, 보상 미수령 안내 등 진행 안내 표시
- 전멸 화면('사망' 글자, 암전, 기상)
