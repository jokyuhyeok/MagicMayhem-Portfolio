# 전기 엘리트 Flower Dryad 공격 설계

**설계 수준: Level 1** (클래스 책임 중심)

## 1. 기능 개요 및 요구사항

- **목적**: Flower Dryad 모델로 전기 속성 엘리트 `Enemy_EliteDryad`를 추가한다. 기존 엘리트 구성(추적, 체력, 패링 반응, 그로기, 속성 게이지, HUD, 웨이브)을 그대로 쓰고, 공격 모션과 콤보 방식만 Dryad에 맞춘다.
- **외형**: Flower Dryad 모델에 보라·금색으로 팔레트를 바꾼 `M_FlowerDryad_Lightning` 머티리얼(`Assets/03_Art/Enemy/FlowerDryad`)을 입힌다. ThirdParty 원본 모델·머티리얼은 바꾸지 않는다.
- **패턴 구성**: 패턴 선택 규칙(근거리 사거리 밖이면 원거리, 안이면 일정 확률로 콤보, 아니면 근거리)과 쿨다운 공유는 기존 `EliteAttack`과 같다.
  - **근거리 (내리치기 3연타)**: 왼손 → 오른손 → 왼손 순서로 팔을 머리 위로 들었다가 앞아래로 내리친다. 타마다 내리친 손 쪽 앞 바닥에 원형 판정이 생기고(1·2타 반경 2.0m, 3타 2.4m, 중심은 앞 5.5m·옆 0.8~1m. 추적이 멈추는 6.5m에 선 대상에게 닿도록 중심을 앞에 둔다), 예고 동안 그 자리에 원이 퍼진다. 3타에서만 패링 신호를 보낸다. 피해는 12 / 12 / 20이다. 이전의 광역 스킬 회전과 손 레이저는 Dryad에서 뺐다.
  - **원거리**: 빔 모션(`Anim_Dryad_Aatack_Beam_Cannon`, 1.208초)을 재생하고, 총구에서 직선 투사체를 쏜다. 패링 신호를 보내지 않는다.
  - **콤보**: 빔 모션 3번에 직선 투사체 3발. 3타에서만 패링 신호를 보낸다. 신호는 기존과 같이 입력 순간 판정이라, 패링에 성공하면 3발째를 쏘기 전에 경직으로 끊긴다.
  - **구체 일제 발사(Volley)**: 공격을 시작할 때 거리와 관계없이 일정 확률(Dryad 25%)로 먼저 고른다. 예고 동안 몸 뒤 위쪽 부채꼴 자리 4곳에 충전 구체를 하나씩 띄우고, 예고가 끝나면 모두 같은 순간에 쏜다. 구체마다 곡선 기준점에서 바깥쪽으로 부풀었다가 쏘는 순간 대상의 몸 중심으로 휘어 들어가는 2차 베지어 곡선(`EnemyProjectile.LaunchBezier`)으로 난다. 패링 신호를 보내지 않는다. 예고 중 공격이 끊기면 아직 쏘지 않은 구체는 지운다.
- **투사체**: 원거리와 콤보 모두 기존 직선 투사체 프리팹(`EnemyProjectile.prefab`)을 쓴다.
- **이펙트 원칙**: 기존 이펙트의 부품(머티리얼·텍스처)을 재사용한다. `RealisticDemonsVFX`(Demon 프리팹)를 먼저 찾고, 없으면 다른 `Assets/ThirdParty` 에셋을 쓴다. 부품으로 마땅한 이펙트를 만들 수 없으면 억지로 만들지 않고, 부품으로 쉽게 만들 수 있는 다른 이펙트로 바꿔 제안한다. 스타일은 젠레스 존 제로풍(선명한 형태, 강한 대비, 짧은 타이밍)이며, 한 이펙트의 요소는 같은 박자와 같은 방향으로 맞춰 하나로 읽히게 한다.
- **제외 범위**: 광역 스킬을 원형 범위 공격으로 바꾸는 일. 새 모션은 내리치기 3연타 클립(`Dryad_TripleSlam`, Idle 위에 팔·상체 회전을 스크립트로 얹어 구운 것) 하나만 만든다.

## 2. 기존 구조와 변경 범위 요약

**확인된 기존 구조**
- `EliteAttack`(`Enemy/Attack`)은 근거리·원거리·콤보 세 패턴을 한 컴포넌트에 담는다. 콤보 타 데이터(`ComboHit`)는 예고·타격·빈틈 시간, 피해, 판정 박스 크기를 가진다. 마지막 타가 아니면 근접 판정 박스, 마지막 타면 던지기 지점에서 포물선 투사체를 쓰는 규칙이 코드에 고정돼 있다([EliteComboAcornProjectileDesign.md](./EliteComboAcornProjectileDesign.md)).
- 근거리·원거리 패턴은 같은 `Attack` 트리거로 모션을 요청하고, 콤보는 `AttackCombo` 트리거로 요청한다(`IEnemyAttackMotion`). 그래서 Squif 엘리트는 근거리와 원거리가 같은 모션이다.
- `EnemyAnimationController`는 공격이 알려 준 트리거를 건다. 트리거 종류를 직접 알지 않고, 경직·그로기 때 공격이 알려 준 트리거 목록을 지운다.
- `EliteAttackVfx`는 패턴·콤보 타·단계별 파티클 배열만 가지므로 모델과 관계없이 재사용할 수 있다.
- `EnemyProjectile`은 직선 발사(`Launch`)와 포물선 발사(`LaunchArc`)를 이미 제공한다.
- `Enemy_EliteSquif`는 루트에 공격·상태·HUD 컴포넌트를 두고, `Model` 자식에 ThirdParty 모델 프리팹 인스턴스를 넣는 구조다.
- Dryad 애니메이션은 Generic 리그이며, 공격 클립은 빔과 광역 스킬 두 개뿐이다.

**변경 범위**

| 구분 | 대상 | 위치 |
|------|------|------|
| 변경 | `EliteAttack` | `Enemy/Attack` |
| 새 컨트롤러 | `EliteDryadController` | `04_Animations/Enemy/FlowerDryad` |
| 변경 | `EliteSquifController` (`AttackRanged` 전이 추가) | `04_Animations/Enemy/Squif` |
| 새 프리팹 | `Enemy_EliteDryad` | `02_Prefabs/Enemy` |
| 값 설정 | `Enemy_EliteSquif` (콤보 타별 공격 방식) | `02_Prefabs/Enemy` |

`EnemyAnimationController`, `EliteAttackVfx`, `EnemyProjectile`, `EnemyParryReaction`은 바꾸지 않는다.

## 3. 클래스별 책임

### EliteAttack (변경)
- **소유**: 콤보 타 데이터마다 **공격 방식**을 더한다. 방식은 근접 판정 / 직선 투사체 / 포물선 투사체 셋이다. 기존 시간·피해 값은 그대로 쓰고, 판정 박스 크기는 근접 판정 방식에서만 쓴다.
- **책임**
  - 콤보 각 타의 타격 순간에 그 타의 공격 방식대로 피해를 준다.
    - 근접 판정: 기존 전방 판정 박스.
    - 직선 투사체: 원거리 패턴의 총구와 투사체 프리팹으로, 그 타 예고를 시작할 때 고정한 조준 지점을 향해 쏜다.
    - 포물선 투사체: 기존 던지기 지점과 도토리 프리팹으로 던진다.
  - "마지막 타는 포물선"이라는 고정 규칙을 없앤다. 패링 신호는 지금처럼 마지막 타에서만 보내며, 공격 방식과 관계없다.
  - 원거리 패턴의 모션은 새 `AttackRanged` 트리거로 요청한다. 근거리는 `Attack`, 콤보는 `AttackCombo` 그대로다. 공격이 쓰는 트리거 목록에 `AttackRanged`를 더해 경직·그로기 때 함께 지워지게 한다.
  - 던지기 지점과 도토리 프리팹은 포물선 방식의 타가 있을 때만 필요하다. Dryad처럼 포물선 타가 없으면 비워 둘 수 있다.
  - 근거리 타 목록을 채우면 근거리도 콤보처럼 여러 타로 진행한다(다타 근거리). 콤보와 같은 루프를 쓰며, 마지막 타의 패링 신호는 설정(`_meleeParryOnLastHit`)으로 켜고, 패링 지점은 따로 둘 수 있다. 모션은 공격 시작 순간에 한 번 요청한다(`AtStart`). 목록이 비면 지금처럼 단발 근거리라 Squif는 그대로다.
  - 타의 공격 방식에 **바닥 원형**을 더한다. 루트 기준 바닥 지점을 중심으로 한 구 안의 대상에게 피해를 준다(`EnemyMeleeHitBox.ApplySphere`).
  - 다타 패턴의 대기는 패턴 시작부터 쌓은 예정 시각까지 기다린다. 단계마다 따로 기다리면 프레임 초과분이 쌓여 3타가 클립보다 0.1초 늦었기 때문이다.
  - 구체 일제 발사 패턴을 가진다. 확률, 예고·타격·빈틈 시간, 구체가 뜨는 시각과 간격, 구체 자리(루트 기준 오프셋 배열), 곡선 기준점·부풂·당김 비율, 피해, 구체 프리팹을 소유한다. 확률 기본값은 0이라 Squif는 쓰지 않는다. 모션은 새 `AttackVolley` 트리거로 공격 시작 순간에 요청하고(`AtStart`), 이 트리거도 경직·그로기 때 지워지는 목록에 넣는다.
- **비책임**: 투사체 비행·충돌(`EnemyProjectile`), 모션 재생(`EnemyAnimationController`와 애니메이터), 이펙트 재생(`EliteAttackVfx`).

> 아래 `EliteMeleeLaser`·`EliteMeleeLaserVfx`는 이전 회전 근거리용이다. 근거리를 내리치기 3연타로 바꾸면서 Dryad 프리팹에서 뺐고, 스크립트는 남겨 두었다.

### EliteMeleeLaser (새로 만듦, 판정)
- **소유**: 손뼈마다 레이저 한 줄(시작 뼈, 방향 기준 뼈), 켜고 끄는 시간, 아래로 기우는 각도, 길이·굵기, 피해와 같은 대상 재피격 간격.
- **책임**
  - 근거리 패턴이 시작되면 정한 구간 동안 레이저를 켠다. 공격이 끝나거나 끊기면 끈다.
  - 레이저 방향은 손목에서 손끝 쪽 수평 방향을 정한 각도만큼 아래로 기울인 것이다. 손이 높아 수평 레이저는 서 있는 대상의 머리 위로 지나가기 때문이다. 막는 것(바닥, 벽)에 닿는 곳까지가 레이저 길이다.
  - 레이저가 회전을 따라 빠르게 돌므로, 매 프레임 이전 방향부터 지금 방향까지 훑어 닿은 대상에게 번개 속성 피해를 준다. 같은 대상은 두 레이저를 합쳐 정한 시간 안에 다시 맞지 않는다.
- **비책임**: 근거리 판정 박스 피해(`EliteAttack`), 그리기(`EliteMeleeLaserVfx`).
- **알려진 제약**: 플레이어는 피격 뒤 0.6초 무적이다. 판정 박스에 맞은 직후에는 레이저가 막히므로, 레이저 피해는 주로 판정 박스를 피한 대상에게 들어간다.

### EliteMeleeLaserVfx (새로 만듦, 연출)
- `EliteMeleeLaser`가 켜져 있는 동안 레이저마다 이펙트를 시작점에 두고 끝점까지 선을 잇는다. 판정과 피해는 하지 않는다.
- 레이저 이펙트는 Lusif 2페이즈 눈 레이저(`Lusif_P2LaserBeam_Vfx`)를 복사한 `Dryad_HandLaser_Vfx`를 가늘게 고쳐 쓴다.

### EliteDryadController (새 애니메이터 컨트롤러)
- `EliteSquifController`와 같은 파라미터(`Speed`, `Attack`, `AttackRanged`, `AttackCombo`, `Hit`, `IsDead`, `IsGroggy`)를 쓴다.
- `Attack`은 내리치기 3연타 상태(`Dryad_TripleSlam`, 3초, 재생 속도 1)로, `AttackRanged`는 빔 상태로 간다. `AttackCombo`는 빔 상태 3개를 이어 재생한다(Squif의 Attack1 → 2 → 3과 같은 구조).
- 내리치기 클립은 몸통이 팔과 같이 움직인다. 팔을 들 때 상체를 반대로 비틀어 젖히고, 내리칠 때 그쪽으로 비틀며 숙인다(골반 30%·허리 35%·가슴 35%로 나눠 꽃 몸통도 함께 돈다). 내리칠 때 몸이 0.12~0.22m 가라앉는다. 몸통 값은 키 사이를 3차 에르미트로 이어 꺾이지 않게 한다.
- 내리친 자세에서 멈추지 않는다. 내리치기(가속) 끝 각속도를 이어받아 팔이 조금 더 아래로 따라 내려가며 감속하고(0.13~0.16초), 바로 원래 자세로 돌아온다. 손이 거의 멈추는 구간은 방향이 바뀌는 순간의 2프레임뿐이다.
- 내리치기 클립의 타격 순간은 0.55 / 1.25 / 2.30초이며, `EliteAttack`의 근거리 타 시간(예고 0.55·0.45·0.70초, 3타는 패링 허용 0.1초가 더해짐)과 맞춘다. 그로기 상태는 Dryad에 전용 클립이 없으므로 피격 클립을 쓴다.
- 원거리·콤보의 조준 상태(`RangedAim`, `ComboAim1~3`)는 정지 포즈에 머물지 않게, 들어가는 전이를 조준 길이의 85% 동안 블렌드한다(0.213 / 0.312 / 0.337 / 0.694초). 그래서 이전 동작에서 조준 자세로 계속 움직이다가 빔 직전에만 잠깐(최대 0.1초) 멈춘다.
- `AttackVolley`는 `VolleyCharge`(Idle 클립 한 바퀴, 1.167초) → 0.3초 블렌드 → `VolleyAim`(조준 포즈, 0.35초) → `Volley`(빔) → `Idle`로 간다. 조준 포즈(`Dryad_BeamAim`)는 움직임이 없는 정지 포즈라 충전 내내 쓰면 몸이 멈춰 보이므로, 충전 동안은 Idle로 흔들리다가 발사 직전에만 조준 자세로 넘어간다. 충전과 조준의 합은 예고(1.6초)에서 빔 클립의 발사 순간(0.083초)을 뺀 1.517초라, 구체를 쏘는 순간 빔 동작이 나온다.

### EliteSquifController (변경)
- `AttackRanged` 파라미터와, 그 트리거로 기존 `Attack` 상태에 들어가는 전이를 더한다. 원거리 모션은 지금과 같다.
- `AttackVolley` 파라미터만 더한다(상태·전이 없음). 경직 때 트리거를 지울 때 없는 파라미터 경고가 나지 않게 하기 위해서다.

### Enemy_EliteDryad (새 프리팹)
- `Enemy_EliteSquif`와 같은 루트 컴포넌트 구성을 쓰고, `Model` 자식에 Flower Dryad 모델 인스턴스를 넣어 머티리얼을 `M_FlowerDryad_Lightning`으로 덮어쓴다. 원본 프리팹은 바꾸지 않는다.
- 총구·패링 지점·HUD 높이·충돌체는 Dryad 체형에 맞춘다. Squif 전용 이펙트(발톱 이펙트, 도토리 던지기 지점)는 넣지 않는다.
- 콤보 타 3개를 모두 직선 투사체 방식으로 둔다.

### Enemy_EliteSquif (값 설정)
- 콤보 타의 공격 방식을 근접·근접·포물선으로 둬 현재 동작을 유지한다. 기존 프리팹에 새 데이터가 생기면 기본값으로 채워지므로, 3타가 포물선으로 남도록 값을 직접 맞춘다.

## 4. 핵심 클래스 관계 및 설계 원칙

```mermaid
classDiagram
    class EliteAttack
    class ComboHit {
        공격 방식
        시간·피해·판정 박스
    }
    class EnemyProjectile
    class EnemyMeleeHitBox
    class EnemyAnimationController
    class EliteAttackVfx
    class Animator
    EliteAttack *-- ComboHit : 타별 데이터
    EliteAttack --> EnemyMeleeHitBox : 근접 판정
    EliteAttack --> EnemyProjectile : 직선 / 포물선 발사
    EnemyAnimationController ..> EliteAttack : 현재 트리거 조회 (IEnemyAttackMotion)
    EnemyAnimationController --> Animator : Attack / AttackRanged / AttackCombo
    EliteAttackVfx ..> EliteAttack : 단계 알림 구독
```

**승인된 설계 결정**
- **콤보 공격 방식은 타마다 정한다.** 콤보 전체에 하나의 스위치를 두는 방식보다 설정 항목은 하나 늘지만, Squif(근접·근접·포물선)와 Dryad(직선 3발)를 같은 컴포넌트로 표현할 수 있다. 엘리트별 공격 컴포넌트를 따로 만들면 패턴 선택·패링 신호·쿨다운 처리가 중복되므로 쓰지 않는다.
- **직선 투사체 타는 원거리 패턴의 총구와 투사체를 같이 쓴다.** Dryad의 빔은 원거리 패턴과 같은 동작이고, 타별로 다른 프리팹이 필요하다는 요구가 없다.
- **원거리 모션은 새 트리거로 나눈다.** 패턴별 트리거 이름을 Inspector 설정으로 두는 방식보다 설정이 적다. Squif는 컨트롤러에 전이를 하나 더해 지금 모습을 유지한다.
- **동작을 먼저 완성한 뒤 이펙트를 붙였다.** 이펙트는 `EliteAttackVfx`의 패턴·타·단계별 목록에 연결하며, 코드는 바꾸지 않았다.

**이펙트 구성** (`Assets/05_VFX/Enemy`, 머티리얼은 Demon·Hovl 부품 재사용)

| 패턴·단계 | 이펙트 | 내용 |
|------|------|------|
| 원거리·콤보 예고 | `Dryad_BeamCharge_Vfx` | TripleAVFX `Sci-fi laser`의 충전 파트(0~1초: 번개 일렁임 구체, 코어, 감기는 번개, 플레어, 트레일, 모이는 불꽃, 연기)를 보라로 옮겼다. 원본 1초 길이라 인스턴스마다 예고 길이에 맞춰 재생 속도를 정한다(원거리 1.43배, 콤보 1·2타 2.2배, 3타 1.18배) |
| 원거리·콤보 타격 | `Dryad_BeamMuzzle_Vfx` | `Sci-fi laser`의 발사 파트(원본 1초 지점: 섬광, 깜빡임, 끝 플레어, 폭발 불꽃, 옆 광선, 뒤쪽 충격파)를 0초로 당겨 보라로 옮겼다. 레이저 파트는 쓰지 않는다 |
| 투사체 | `EnemyProjectile_Lightning` (`Dryad_BoltProjectile_Vfx`) | 흰 코어와 보라 발광, 몸에 붙은 번개, 리본 트레일 |
| 착탄 | `Dryad_DemonHit_Vfx` | Demon `Demon_Hit`의 시작색과 색 그라데이션을 보라로 옮겼다 |
| 콤보 3타(패링 타) | 충전·섬광을 1.4배로 키운 인스턴스 | 패링할 타라는 것을 드러낸다 |
| 근거리 타별 예고 | `SlamVfx/Slam1~3_Telegraph` (`Dryad_SlamCircle_Telegraph_Vfx` 인스턴스) | Demon `Holy_Buff_FX` 사본에서 아래 그룹의 부품 8개(반짝이 3개, 바닥 빛 `FuzzAlpha`, 연기 2개, 문양, 원형 장판 `Demon_Circle_panner_alpha`)만 남겼다. 룬 원·채움·세로 플레어와 위쪽 그룹은 뺐다. 버프용 수명(1.4~10초)을 0.8~1초로 줄이고 연속 방출은 그만큼 늘려 밀도를 유지했다. 예고 동안 피어오르고 타격 순간 지워진다. 모든 부품을 원형 장판(프리팹 단위 반경 6.25) 안으로 줄였고(바닥 빛 크기 24→11, 연기 15→6·10→3.5, 반짝이·문양·연기 방출 반경 축소), 원형 장판 알파를 0.33→0.75로, 바닥 빛을 밝은 보라로 올려 원판이 진하게 보이게 했다. 크기는 원형 장판 메시 지름(12.5m)을 판정 지름에 맞춰 반경 2.0m에 0.32배, 2.4m에 0.384배 |
| 근거리 타별 타격 | `SlamVfx/Slam1~3_Strike` | Lusif 2페이즈 근거리 1 3타(내려치기)의 낙뢰 장판(`Lusif_LightningStrike`) 구성을 그대로 옮겼다. 낙뢰 `Lusif_P2Strike_Vfx`(1.2배)와 착탄 `Lusif_ClawImpact_P2_Vfx`(0.35배)를, Lusif 장판 반경 1.8m 대비 판정 반경 비율(1·2타 1.11배, 3타 1.33배)로 키웠다. 피해는 `EliteAttack`이 주므로 `LusifGroundStrike`는 가져오지 않았고, 낙뢰 소리(`AudioSource`)는 자식으로 상주하면 생성 순간 울리므로 꺼 두었다 |
| 근거리 3타 패링 | `Elite_MeleeParrySignalVfx` | 콤보와 같은 패링 예고 이펙트를 3타 판정 원 앞쪽(루트 기준 (-0.6, 1.8, 4.5))에 둔다 |
| 구체 일제 발사 구체 | `EnemyProjectile_LightningOrb` | `EnemyProjectile_Lightning`의 프리팹 변형. 볼트 이펙트를 2.8배로 키우고, 뜨는 순간 `Dryad_BeamCharge_Vfx`(0.8배)를 재생한다. 속도 16, 반경 0.55, 사거리 40 |

- `Holy_Buff_FX` 부품(Piloto `UberFXSG` 셰이더)은 색 램프를 쓰지 않아(`_USERAMP` 0) 머티리얼 그라데이션 색이 화면에 나오지 않는다. 색은 무지개 노이즈 텍스처에 파티클의 Color over Lifetime을 곱한 값이다. 그래서 파티클 색 키를 보라로 옮겼다. 무지개 텍스처를 쓰는 연기·문양 두 부품만 머티리얼 사본(`Materials/Dryad_Holy_Smoke_loop_flipbook_thingy_alpha_soft`, `Dryad_Holy_Holy_symbols_alpha_Soft`)으로 바꿔 `_Desaturate`를 1로 두었고, 나머지는 원본 머티리얼을 쓴다. 흰색인 원형 장판은 색을 직접 보라로 정했다.
- Hovl `Circle8` 텍스처의 원은 쿼드의 약 40%만 차지하므로, 원하는 지름의 약 2.5배로 크기를 준다.
- 파란색이 텍스처에 칠해진 부품은 파티클 색만으로 보라가 되지 않는다. 구체(`ShockWave18`)는 회색 그라데이션으로 바꾼 머티리얼 사본(`Dryad_ShockWave18_Gray`)에 보라 틴트를 주고, 번개(`Lightning10`)는 색상만 보라로 옮긴 텍스처·머티리얼 사본(`Dryad_Lightning10l`)을 쓴다.

**실패 처리 책임**
- 총구·투사체 프리팹 참조는 프리팹 구성 계약으로 본다. 포물선 방식의 타가 있는데 던지기 지점이나 도토리 프리팹이 비어 있으면 `EliteAttack`이 Inspector 단계에서 드러낸다.

**미결정 사항**
- 광역 스킬·빔 모션 안의 실제 타격 시점, 광역 스킬 재생 속도, 콤보 타별 예고·타격·빈틈 시간은 구현할 때 모션을 녹화해 맞춘다. 콤보 한 타의 시간 합은 빔 클립 길이(1.208초)를 기준으로 한다.
