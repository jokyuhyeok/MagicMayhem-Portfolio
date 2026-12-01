# 몬스터 사운드 삽입 위치 전수조사

몬스터와 관련해 효과음을 넣을 수 있는 지점을 코드 기준으로 모두 찾아 정리한 문서다. 대상은 일반 몬스터(Goatz, FireSquif, Firetree, LightningTree), 엘리트(EliteSquif, EliteDryad), 보스 Lusif, 그리고 이들이 등장하고 사라지는 웨이브 연출이다.

## 0. 적용 현황

몬스터 효과음 일부를 `AudioManager`에 연결했다. 클립은 `Assets/06_Audio/SFX/` 아래 유형별 폴더(Footstep, Explosion, MagicSpell, ChargeUp, Break, TimeWarp, Parry)에 있고 `AudioManager.prefab` 슬롯에 들어 있다. 새 슬롯은 3D(최대 40m)다. 아래 2장 표의 **현재** 열은 조사 시점 기준이므로 이 표를 먼저 본다.

| 소리 | SoundKey | 재생 시점 | 클립 |
|---|---|---|---|
| 몬스터 스폰 | `EnemySpawn` (507) | `EnemySpawnReveal.Revealed` (디졸브 시작, 보스 제외) | 있음 |
| 다람쥐 이동 | `SquirrelFootstep` (508) | `EnemyFootstepSoundHook`이 이동 1.4m마다. 12개 무작위 | 있음 |
| 과부하 | `ElementBurst` (502) | `EnemyHealth.OnBurstRequested` | 있음 |
| 공격 신호 | `EnemyAttackCue` (509) | `EnemyDodgeCue.OnCueShown` (회피 십자선) | 있음 |
| 구체 발사 | `EnemyOrbFire` (512) | `EnemyProjectile.Launched`. 원거리 몬스터와 드라이어드 | 있음 |
| 보스 원거리 착탄 폭발 | `BossRangedImpact` (514) | `EnemyProjectile.Impacted` (보스가 쏜 투사체) | 있음 |
| 보스 1차 전환 구체 폭발 | `BossPhaseBlast` (515) | `LusifPhaseTransition` Blast | 있음 |
| 천둥 | `LightningStrike` (516) | `LusifGroundStrike.Struck` (번개 장판만) | 있음 |
| 보스 레이저 | `BossLaser` (517) | `LusifPhase2Patterns` LaserStart | 있음 |
| 다람쥐 할퀴기 | `SquirrelClaw` (510) | 다람쥐 근접 타격 (일반, 엘리트) | 있음 (`MAGIC_SPELL_Power`, 보스와 동일) |
| 몬스터 패링당함 | `EnemyParried` (519) | `EnemyParryReaction.Parried` (보스·엘리트 포함, 처리를 넘겨 받은 경우도 알림) | 있음 (`ParryClash_Ref`, 외부 mp3 기반, 앞 0.1초 자름) |
| 보스 할퀴기 | `BossClaw` (518) | 보스 근거리 1·2, 2·3페이즈 근거리 타격 | 있음 (`MAGIC_SPELL_Power`) |
| 다람쥐 도토리 투척 | `SquirrelAcorn` (511) | 다람쥐가 쏘는 투사체 | **비어 있음** |
| 보스 원거리 발사 | `BossRanged` (513) | 보스가 쏘는 투사체 | **비어 있음** |

- **다람쥐 판별:** 프리팹 이름에 `Squif`가 들어가면 다람쥐로 본다 (FireSquif, EliteSquif).
- **엘리트 다람쥐 콤보:** 마지막 타는 도토리를 던지므로 같은 프레임에 도토리가 나가면 할퀴기 소리를 내지 않는다.
- **연결 못 한 것:** 드라이어드 레이저. 레이저 컴포넌트(`EliteMeleeLaser`)가 어느 프리팹에도 없어 연결 지점이 없다. 클립도 미정이다.
- **해석한 것:** "공격 신호 이펙트"는 회피 십자선으로, "레이저 소리"는 보스 눈 레이저 발사 시점으로 봤다.
- **추가한 코드 이벤트:** `EnemyProjectile.Launched`/`Impacted`, `LusifGroundStrike.Struck`, `EnemySpawnReveal.Revealed` (모두 static), `EnemyParryReaction.Parried`. `AudioEventHooks`가 구독한다.

## 1. 요약

- **연결 구조:** 몬스터 소리는 `AudioEventHooks`가 이벤트를 구독해 `AudioManager.Play(SoundKey)`로 재생한다. 지금 연결된 키는 `EnemyHit`, `EnemyDeath`, `ElementBurst`, `EnemyDeathElite`, `EnemyWindup`, `EnemyStrike`, `EnemyDetect` 7개와 웨이브 키 3개다.
- **클립이 없다:** 조사 시점에는 위 10개 슬롯(키 300~302, 500~506)이 모두 비어 있었다. 이후 `ElementBurst`(502)만 채웠고 나머지는 여전히 비어 있다.
- **보스 공격이 연결되지 않았다:** `AudioEventHooks`는 `EnemyMeleeAttack`, `EnemyRangedAttack`, `EliteAttack`의 단계 알림만 구독하고 `LusifAttack`의 `OnPhaseChanged`는 구독하지 않는다. 보스의 공통 공격 예고(`EnemyWindup`)와 타격(`EnemyStrike`)은 무음이다. 할퀴기·레이저·폭발 등 개별 소리는 0장 표대로 연결했다.
- **보스 연출은 이벤트가 거의 없다:** 보스 등장 연출(`BossAppearanceSequence`)과 쓰러진 뒤 연출(`BossDefeatSequence`)은 단계마다 코루틴으로 진행되고 외부로 알리는 이벤트가 없다. 소리를 넣으려면 각 단계에 호출을 직접 추가해야 한다.
- **이미 열려 있는 슬롯:** `GameFeelProfile`의 `Sound` 필드가 보스 프로필 7개에 있고 모두 비어 있다. 클립만 넣으면 `GameFeelRunner`가 재생한다.

소리를 넣어야 할 지점은 57곳이다. 공통 11, 일반 몬스터 3, 엘리트 5, 보스 33, 웨이브·스폰 5이다. 상태나 카메라만 바뀌고 들리는 사건이 없는 지점, 같은 순간 다른 지점이 이미 소리를 내는 중복, 몬스터와 무관한 UI는 제외했다. 표의 **현재** 열은 `연결됨`(코드 연결 있음, 슬롯만 비어 있음), `미연결`(코드 연결 없음), `슬롯`(프리팹 슬롯만 있음)으로 구분했다.

## 2. 삽입 위치

### 2.1 공통 (모든 몬스터)

| 지점 | 위치 | 현재 | 비고 |
|---|---|---|---|
| 플레이어 발견 | `EnemyPlayerDetector.OnDetected` (`Enemy/Brain/EnemyPlayerDetector.cs:33`) | 연결됨 (`EnemyDetect`) | 등장 디졸브 직후 `ForceDetect`로 여러 마리가 동시에 발견한다. 최소 재생 간격 설정이 필요하다 |
| 이동 소리 | `EnemyChase`, `EnemyKiting` (`Enemy/Movement/`) | 다람쥐만 연결 (`SquirrelFootstep`) | 몬스터 애니메이션에 이벤트가 없다(이벤트가 있는 클립은 `Goatz_GoreAttack.anim` 1개). 속도 기준 반복 훅이 필요하다 |
| 피격 | `EnemyHealth.OnHealthChanged` (`EnemyHealth.cs:32`) | 연결됨 (`EnemyHit`) | |
| 속성 폭발 요청 | `EnemyHealth.OnBurstRequested` (`:37`) | 연결됨, 클립 있음 (`ElementBurst`) | 폭발 피해 이펙트는 `GFP_ElementOverload`의 Sound 슬롯도 있다 |
| 속성 게이지 완충 | `EnemyElementGauge.OnElementReady` (`:88, 117`) | 미연결 | 폭발 가능 상태를 알리는 소리 후보 |
| 패링당함 / 경직 | `EnemyParryReaction.OnParried` (`EnemyParryReaction.cs:61`), 상태 Staggered (`EnemyStateMachine.cs:148`) | 패링당함 연결됨 (`EnemyParried`). 경직 상태는 미연결 | 플레이어 패링음과는 별개로 적 반응음 |
| 그로기 진입 | `EnemyGroggyGauge.OnFull` (`:84`), 상태 Groggy (`EnemyStateMachine.cs:162`) | 미연결 | 엘리트와 보스만 해당 |
| 그로기 회복 | `EnemyGroggyGauge.OnDrainingChanged`, `EndGroggy` (`:95, 99`) | 미연결 | |
| 회피 타이밍 큐 | `EnemyDodgeCue.OnCueShown` (`EnemyDodgeCue.cs:86`) | 연결됨, 클립 있음 (`EnemyAttackCue`) | 공격 예고음과 역할이 겹치는지 정해야 한다 |
| 사망 | `EnemyHealth.OnDied` (`EnemyHealth.cs:35`) | 연결됨 (`EnemyDeath`, 그로기 게이지가 있으면 `EnemyDeathElite`) | 사망 순간 한 번 재생된다 |
| 사망 디졸브 시작 | `EnemyDeathDissolve.DissolveRoutine` (`EnemyDeathDissolve.cs:161`, 입자 `:175`) | 미연결 | 사망 모션이 끝나고 약 3초 뒤 녹기 시작한다. 보스(`Enemy_Lusif`)에는 이 컴포넌트가 없다 |

### 2.2 일반 몬스터

- **근접 (Goatz, FireSquif):** `EnemyMeleeAttack.OnPhaseChanged`가 Windup(`:84`), Strike(`:91`), Recovery(`:95`)를 알린다. Windup과 Strike는 연결됨(`EnemyWindup`, `EnemyStrike`)이고 Recovery는 쓰지 않는다. 명중은 플레이어 쪽 `PlayerDamaged`가 담당하고 적 쪽 명중음은 따로 없다.
- **원거리 (Firetree, LightningTree):** `EnemyRangedAttack.OnPhaseChanged`가 Windup(`:90`), Strike(`:98`, 발사 `Fire`), Recovery(`:102`)를 알린다. Windup과 Strike는 연결됨이다.
- **발사체:** 발사(`Launched`)와 착탄(`Impacted`) static 이벤트를 추가했다. 발사는 원거리 몬스터·드라이어드 구체, 다람쥐 도토리, 보스 투사체로 나눠 연결했고 착탄은 보스 투사체만 연결했다. 일반 몬스터 착탄음은 미연결이며, 발사체 프리팹이 8종(`EnemyProjectile`, `_Acorn`, `_Lightning`, `_LightningOrb`, `_OrbLightning`, `_Spear`, `_LusifHaloSpear`, `_LusifSlash`)이라 종류별로 나눌지 정해야 한다.

### 2.3 엘리트 (EliteSquif, EliteDryad)

| 지점 | 위치 | 현재 | 비고 |
|---|---|---|---|
| 공격 예고 / 타격 / 회복 | `EliteAttack.OnPhaseChanged` (`EliteAttack.cs:248, 371, 385, 392, 396`) | 연결됨 (Windup, Strike) | |
| 콤보 각 타 | `EliteAttack.OnComboPhaseChanged` (`:282, 315, 343`) | 미연결 | 현재는 콤보의 첫 예고와 마지막 타격만 소리가 날 수 있다. 세부 동작은 확인이 필요하다 |
| 패링 가능 신호 | `EliteAttack.OnParrySignalSent` (`:193`) | 미연결 | 패링 타이밍을 알리는 소리 후보 |
| 근접 레이저 | `EliteMeleeLaser.OnPhaseChanged` (`EliteMeleeLaser.cs:82`) | 미연결 | 충전, 발사, 지속이 있어 반복 재생 키가 필요하다 |
| 엘리트 등장 연출 | `WaveIntroCamera.EliteRoutine` (`WaveIntroCamera.cs:228`) 화면 정지 `:254`, 이름 표시 `:263~266` | 미연결 | "엘리트 몬스터 / 이름" 팝업 등장·퇴장음 |

### 2.4 보스 Lusif

보스는 구간이 많아 다섯 묶음으로 나눈다.

**등장 연출** (`BossAppearanceSequence.cs`). 모두 이벤트가 없어 호출을 추가해야 한다.

| 지점 | 위치 | 현재 |
|---|---|---|
| 어둠이 퍼짐 | `SpreadDarkness` (`:332`) | 미연결 |
| 어둠이 걷힘 | `FadeDarkness` (`:342`) | 미연결 |
| 마법진 3겹 등장 / 터짐 | `PlayGroup` (`:355`), 터지는 시각은 `BurstTime` | 미연결. 터짐은 `GFP_BossRuneBurstPulse` 슬롯 사용 가능 |
| 광원 재등장 | `_core.Reappear` (`:367`) | 미연결 |
| 바닥 연기 | `_groundSmoke.Play` (`:376`) | 미연결 |
| 가로 빛줄기 | `_core.FlashHorizontal` (`:384`) | 슬롯 (`GFP_BossEyeFlareWind`) |
| 보스 나타남 | `ShowLusif` (`:389`) | 미연결 |
| 전투 시작 | `StartBattle` (`:408`), `BattleStarted` (`:614`) | 미연결 |

**결계** (`Interaction/BossBarrier*.cs`)

| 지점 | 위치 | 현재 |
|---|---|---|
| 결계 잠금 해제 | `BossBarrierGate.Unlocked` (`:75`) | 미연결 |
| 돔에 부딪힘 | `BossBarrierDome.PlayerBumped` (`:98`) | 미연결 |
| 돔 열림 시작 / 완료 | `OpenStarted` (`:112`), `Opened` (`:164`) | 미연결 |
| 실드 깨짐 | `BossBarrierShield.Break` (`:117`) | 미연결 |
| 광원 폭발 | `BossBarrierCore.Detonate` (`:83`), `Exploded` (`:118`) | 미연결 |

**전투 패턴**

| 지점 | 위치 | 현재 |
|---|---|---|
| 공통 공격 예고 / 타격 | `LusifAttack.OnPhaseChanged` (`LusifAttack.cs:361, 385, 395, 401`) | 미연결 (훅 누락) |
| 휘두르기 / 타격 | `LusifAttack.OnSwing` (`:368, 380, 391`), `OnStrike` (`:402`) | 타격만 연결 (근거리 1·2, 2·3페이즈 근거리 타격 → `BossClaw`) |
| 패링 가능 신호 | `LusifAttack.OnParrySignalSent` (`:242`) 외 패턴별 동명 이벤트 | 미연결 |
| 2페이즈 근접1 휘두름 / 명중 | `LusifPhase2Patterns.OnStep` Melee1Swing, Melee1Hit (`:164, 172`) | 미연결 |
| 2페이즈 원거리1 충전 / 구역 | Ranged1Charge, Ranged1Zones (`:186, 192`) | 미연결. 낙뢰 구역 프리팹(`Lusif_LightningStrike_Zone`)은 스스로 재생한다 |
| 2페이즈 레이저 충전 / 발사 / 종료 | LaserCharge, LaserStart, LaserEnd (`:202, 213, 233`), `LusifEyeLaser` | 발사만 연결 (`BossLaser`, 한 번 재생). 충전·종료는 미연결 |
| 사라졌다 찌르기 | `LusifStabSequence.OnHiddenChanged` (`:140`), OnStep Appear, Dash, Stab, Clash (`:169, 186, 209, 232`) | 미연결 |
| 3페이즈 휘두름 / 명중 / 백스텝 | `LusifPhase3Patterns.OnStep` Swing, Hit, Backstep (`:151, 160, 171~182`) | 미연결 |
| 3페이즈 베기 방출 | SlashRelease (`:193`) | 미연결 |
| 3페이즈 창 배치 / 발사 | SpearDeploy, SpearFire (`:208, 217`) | 발사·착탄은 투사체 이벤트로 연결 (`BossRanged` 비어 있음, `BossRangedImpact`). 배치는 미연결 |
| 바닥 내려찍기 예고 / 타격 | `LusifGroundStrike.OnTelegraph` (`:47`), `OnStrike` (`:97`) | 번개 장판 타격만 연결 (`LightningStrike`). 예고와 불기둥은 미연결 |
| 양초 점화 | `LusifCandle.OnLit` (`LusifCandle.cs:51`) | 미연결 |
| 불기둥 | `LusifFireColumn.Play` (`LusifFireColumn.cs:54`) | 미연결 |

**페이즈 전환**

| 지점 | 위치 | 현재 |
|---|---|---|
| 1차 전환: 포효, 양초 생성 | `LusifPhaseTransition.OnStep` Begin (`:85`) | 미연결 |
| 1차 전환: 구체 충전 | Charge (`:90`) | 미연결 |
| 1차 전환: 구체 낙하 | Drop (`:97`) | 미연결 |
| 1차 전환: 폭발 | Blast (`:118`) | 연결됨 (`BossPhaseBlast`). 이 순간 어두운 기운도 퍼진다 |
| 마지막 전환 | `LusifFinalTransition.OnStep` Begin, Vanish, AerialAppear, Swing, Release, Slash, Land, Clash, End (`:196~303`) | 슬롯 (`GFP_LusifFinalAppear`, `Clash`, `Slash`, `Stab`) |

**처치 뒤 연출** (`BossDefeatSequence.cs`)

| 지점 | 위치 | 현재 |
|---|---|---|
| 카메라가 공중으로 | `TakeCamera` (`:424`) | 미연결 |
| 기운이 걷힘 | `FadeAura` (`:439`) | 미연결 |

### 2.5 웨이브와 스폰

| 지점 | 위치 | 현재 | 비고 |
|---|---|---|---|
| 웨이브 시작 / 클리어 / 실패 | `AudioEventHooks.cs:124~126` | 연결됨 | 엘리트 웨이브는 시작음이 "전투 시작" 배너보다 먼저 난다 (3장 참고) |
| 대기 중 투명 이펙트 | `EnemySpawnReveal.Begin` (`:55`), 호출은 `WaveController.cs:122` | 미연결 | 반복 재생 3D 소리 후보. 미리 배치된 몬스터가 많다 |
| 등장 디졸브 시작 | `EnemySpawnReveal.Reveal` (`:76`), `RevealRoutine` (`:84`) | 연결됨, 클립 있음 (`EnemySpawn`) | 여러 마리가 동시에 시작한다 |
| 속성 기믹 웨이브 입구 | `WaveIntroCamera.ElementRoutine` (`:199`), 일제 발견 `ReleaseMonsters` (`:215`) | 미연결 | 느낌표 일제 표시 |
| 체력 구간 추가 소환 | `WavePoint.OnPriorityHealthChanged` (`:353`), `SpawnWave` (`:358, 360`) | 미연결 | 보스·엘리트 체력 2/3, 1/3에서 추가 몬스터 소환 |

## 3. 기존 연결의 문제

- **`LusifAttack` 구독 누락:** `AudioEventHooks.cs:276~281`에 `EnemyMeleeAttack`, `EnemyRangedAttack`, `EliteAttack`만 있다. `LusifAttack.OnPhaseChanged`를 같은 `OnEnemyPhase`로 연결하면 보스 공격 예고와 타격에 기존 키를 쓸 수 있다.
- **일부 슬롯이 비어 있음:** 키 300~302, 503~506과 새 `SquirrelAcorn`, `BossRanged`에 클립이 없다. 클립이 들어가기 전에는 소리가 나지 않는다.
- **엘리트와 보스의 처치음이 같다:** 처치음 선택 기준이 그로기 게이지 유무라서 EliteSquif, EliteDryad, Lusif가 모두 `EnemyDeathElite`를 쓴다. 보스 전용 처치음이 필요하면 `Lusif` 구분이 따로 있어야 한다.
- **웨이브 시작음과 배너가 어긋남:** 엘리트 웨이브는 "전투 시작" 배너를 등장 연출 뒤로 미룬다. 시작음은 `OnWaveStarted`에서 바로 재생되므로 연출이 길면 소리가 한참 먼저 난다.
- **동시 재생:** 디졸브 직후 `ForceDetect`와 일제 발견은 같은 프레임에 여러 마리가 소리를 요청한다. 슬롯의 최소 재생 간격과 동시 재생 수를 설정하지 않으면 소리가 겹쳐 커진다.
- **GameFeel 경로의 볼륨:** `GameFeelProfile.Sound`로 재생하는 소리는 `AudioManager`의 채널 음량과 설정 창 볼륨이 적용되지 않는다 (`Docs/Audio.md`).

## 4. 연결 방식

새 소리를 넣는 방법은 네 가지이고, 지점마다 맞는 것이 다르다.

1. **슬롯만 채우기:** 이미 연결된 키 10개다. 코드 변경 없이 `AudioManager` 인스펙터에서 클립만 넣는다.
2. **기존 키에 이벤트 연결:** `LusifAttack`처럼 이미 있는 키에 이벤트만 잇는다. `AudioEventHooks.ScanEnemies`에 한 줄을 더한다.
3. **새 `SoundKey` 추가:** 단계가 반복되는 소리나 반복 재생이 필요한 소리용이다. `SoundKey.cs` 500번대 끝에 숫자를 바꾸지 않고 추가하고, `SoundKeys`에 이름과 설명을 적는다.
4. **사용자 정의 이름:** 보스 등장·전환처럼 한 번만 쓰는 소리는 `AudioManager.Play("이름")`으로 시작한다. 키를 늘리지 않고도 슬롯을 만들 수 있다.

보스 연출처럼 이벤트가 없는 곳은 각 단계에 `AudioManager.Play(...)` 호출을 직접 추가해야 한다. 프리팹이 스스로 재생하는 입자(낙뢰, 불기둥, 마법진)에 맞춰야 하는 소리는 `GameFeelProfile.Sound` 슬롯이 현실적이다.

## 5. 우선순위

1. **먼저:** 비어 있는 10개 슬롯에 클립을 넣고, `LusifAttack`을 `AudioEventHooks`에 연결한다. 코드 한 줄과 클립만으로 일반·엘리트·보스의 기본 전투음이 모두 난다.
2. **다음:** 보스 페이즈 전환(1차 폭발 포함)과 쓰러진 뒤 연출, 엘리트 등장 팝업, 보스 등장 연출의 핵심 단계에 소리를 넣는다. 화면에서 가장 두드러지는 구간이다.
3. **그다음:** 이동, 경직, 그로기, 속성 게이지 완충, 발사체 착탄 같은 일반 전투 보조음을 넣는다.
4. **마지막:** 대기 중 투명 이펙트 같은 앰비언트와, 결계·돔처럼 한 번만 쓰는 소리를 정리한다.
