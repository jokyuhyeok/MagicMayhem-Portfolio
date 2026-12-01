# 마법은 언제나 대소동! (Magic Mayhem)

> 두 마법사를 실시간으로 교체하며 싸우는 3D 숄더뷰 액션 게임
> 게임 아카데미 3D 팀 프로젝트 · 팀 칠성사이다 · 2026.11 (약 4주)

<!-- TODO: 플레이 영상 / GIF -->
<!-- [![플레이 영상](썸네일 이미지 경로)](영상 링크) -->

> **이 저장소는 코드·문서 공개용입니다.**
> 유료·외부 에셋(모델, 애니메이션, 이펙트, 사운드, 일부 플러그인)은 라이선스 때문에 포함하지 않았습니다.
> 그래서 Unity에서 열면 일부 스크립트가 컴파일되지 않으며, 씬·프리팹·아트도 들어 있지 않습니다.

---

## 게임 소개

- **장르**: 3D 액션 (숄더뷰, 근거리·원거리 캐릭터 교체 전투)
- **핵심 시스템**
  - **캐릭터 교체**: 번개·쌍권총 마법사(A)와 불·검 마법사(B)를 즉시 교체. 교체 지원 패링, 지원 돌격
  - **속성 폭발**: 적마다 번개·불 게이지를 따로 쌓고, 반대 속성으로 맞히면 폭발
  - **증강**: 웨이브를 클리어할 때마다 능력치·스킬 강화 선택
  - **적 AI**: 근거리·원거리·엘리트·보스(3페이즈)

## 내 담당

1. **플레이어 공통 구조 설계 (A·B)**: Player A 담당 팀원과 회의를 거쳐 함께 설계
2. **Player B (불·검 근거리 캐릭터)**: 설계·구현 전담

### 1. 플레이어 공통 구조 (A·B 공동 설계)

두 캐릭터가 같은 뼈대를 공유하고, 전투·교체 규칙을 한 곳에서 맞추도록 설계했습니다.
코드는 편의상 `Assets/01_Scripts/PlayerA` 아래에 두었습니다.

| 영역 | 내용 |
|---|---|
| 플레이어 레이어 구조 | `Input → State(행동 사용권) → Locomotion/Combat → Motor` 흐름, `Order`(실행 순서 상수), `Stat`(ScriptableObject 수치) 분리. 실제 이동은 `Motor` 한 곳에서만 수행 |
| 공통 전투 인터페이스 | `IDamageable`·`DamageInfo`(피해·속성 전달), `CombatHit`, `IParryable`·`IParryReceiver`·`ParrySignal`(패링), `PlayerDamageGate`, `ElementBurstInfo`(속성 폭발) |
| 파티 교체 구조 | `PartyManager`, `IPartyMember`, `IPartySwitchGate`, `PartySwitchRules`, `PartyLeaving`: 즉시 교체, 이전 캐릭터 퇴장 처리, 사망 자동 교체·부활 |

### 2. Player B (불·검 근거리 캐릭터)

`Assets/01_Scripts/PlayerB` · C# 114개 파일 · 약 1.6만 줄

| 영역 | 내용 |
|---|---|
| 전투 구조 | 공격·스킬·회피·피격이 동시에 몸을 쓰지 않도록 **사용권 심판**(`State/PlayerBActionOwner`)에서 우선순위로 조율 |
| 3타 일반 공격 | 예약 입력 1개, 자동 조준(가장 가까운 적), 준비 구간 방향 보정, 다단 피해 총량 분배 |
| 스킬 4종 (E/Q/R/T) | 모션 조각 단위 재생(`Combat/Core/PlayerBPiecePlayer`) + 조각 % 시점 이벤트(카메라·슬로우·범위 피해·검기) |
| 회피 | 땅·공중 회피, 연속 2회 후 쿨타임, 극한 회피 |
| 공중 전투 | 점프·공중 공격·공중 회피 |
| 패링 | 교체 지원 패링 → 공격 입력 시 지원 돌격 |
| 카메라 | Cinemachine 기반 평소 카메라(땅 처리·전투 상태·벽 투명화·관통 방지), 스킬 연출 카메라 |
| 파티 교체 | 등장·퇴장 처리, 퇴장 중 공격은 속성만 축적 |
| 데이터 | 이동·카메라·체력·스킬 수치는 모두 ScriptableObject로 분리 |

### Player B 폴더 구조

```
PlayerB/
├─ Input/        입력 → 이벤트 변환
├─ State/        사용권 심판 (공격·스킬·회피·피격 우선순위)
├─ Order/        스크립트 실행 순서 상수
├─ Stat/         수치 ScriptableObject
├─ Locomotion/   이동·점프·회전·시점 (실제 이동은 Motor 한 곳에서만)
├─ Animation/    Animator 래퍼, 루트 모션
├─ Camera/       평소 카메라, 스킬 연출 카메라, 벽 투명화
├─ Health/       체력·피격·사망
├─ Party/        교체·등장·퇴장
└─ Combat/
   ├─ Core/      공통 액션 뼈대, 모션 조각 재생, 판정 구간
   ├─ Attack/    3타
   ├─ Skill/     스킬 4종, 연출 큐, 효과
   ├─ Dodge/     회피
   ├─ Air/       공중 전투
   ├─ Parry/     패링
   ├─ Hit/       칼 판정, 중복 피해 방지 규칙
   └─ Targeting/ 자동 조준, 적 고정
```

**스킬 한 번의 흐름**

```
키 입력 → InputHandler → PlayerBSkill(슬롯)
  → ActionOwner 사용권 확인 → 쿨타임 적용
  → 중심 대상 선택(고정 대상 / 가장 가까운 적)
  → 조각마다: PiecePlayer(모션·판정) + SkillMove(이동) + TimedEvents(카메라·슬로우·범위·검기)
  → 종료·끊김 시 정리
```

## 전체 코드 구성

| 폴더 | 파일 | 줄 수 | 담당 |
|---|---:|---:|---|
| PlayerA (공통 구조 포함) | 162 | 26,331 | 팀원 (공통 구조는 공동 설계) |
| **PlayerB** | **114** | **16,134** | **본인** |
| UI | 94 | 15,802 | 팀원 |
| Enemy | 71 | 11,931 | 팀원 |
| Interaction | 17 | 3,577 | 팀원 |
| Spawn | 21 | 2,990 | 팀원 |
| Audio | 9 | 2,219 | 팀원 |
| ElementObstacle | 14 | 2,039 | 팀원 |
| 기타 (FloatingDamage, Save, Optimization, Editor) | 16 | 2,045 | 팀원 |

`Docs/`에는 적 AI·보스 패턴 설계 문서, UI·오디오 가이드, 코드 리뷰·커밋 규칙이 있습니다.

## 기술 스택

- Unity 6 (6000.3.22f1), URP
- Cinemachine 3, Input System, AI Navigation, Timeline
- UniTask
- 협업: GitHub Flow(기능 브랜치 → develop PR), `.editorconfig` + pre-commit hook, AI PR 리뷰

## 포함하지 않은 외부 에셋

라이선스상 재배포가 불가능하여 제외했습니다. 아래 코드가 이 에셋들을 참조합니다.

| 에셋 | 용도 |
|---|---|
| Odin Inspector (Sirenix) | 인스펙터 확장 (`using Sirenix.OdinInspector`) |
| Redcode Pools | 오브젝트 풀링 |
| Shift - Complete Sci-Fi UI | UI |
| Kanagawa Open World City | 맵 |
| Feel, MagicaCloth2, 각종 캐릭터·VFX·사운드 팩 | 연출·아트 |

## 팀

| 이름 | 역할 |
|---|---|
| 하지호 | 기획 · 아트 |
| 안광희 | 성장·진행 · UI |
| 유승훈 | 적 AI |
| **조규혁** | **플레이어 공통 구조 설계(공동) · Player B** |
| 최재원 | 플레이어 공통 구조 설계(공동) · Player A |

원본 저장소는 팀 조직의 비공개 저장소이며, 이 저장소는 팀원 동의를 받아 코드와 문서만 공개한 것입니다.
