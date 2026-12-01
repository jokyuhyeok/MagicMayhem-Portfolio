# 게임 UI (일시정지·설정·웨이브 알림·확인 팝업·로딩·엔딩)

임시 그래픽(단색 + 기본 UI 스프라이트)으로 만든 기능 UI다. 리소스는 프리팹을 열어 `Image`의 스프라이트·색, TMP 폰트만 바꾸면 된다. 스크립트 연결은 그대로 유지된다.

## 파일

| 경로 | 내용 |
|---|---|
| `Assets/01_Scripts/UI/GameMenu/` | 런타임 스크립트 |
| `Assets/01_Scripts/UI/GameMenu/Editor/GameUiBuilder.cs` | 프리팹·타이틀 씬 생성 도구 (`Tools/Game UI` 메뉴) |
| `Assets/07_UI/GameUI/GameUI.prefab` | 게임 씬용: 웨이브 알림, 엔딩, 일시정지, 설정, 확인 팝업 |
| `Assets/07_UI/GameUI/TitleMenu.prefab` | 타이틀용: 새 게임 / 이어하기 / 설정 / 종료, 설정, 확인 팝업 |
| `Assets/07_UI/GameUI/Resources/LoadingScreen.prefab` | 로딩 화면 (SceneLoader가 자동으로 띄움) |
| `Assets/00_Scenes/BuildScene/Title.unity` | 타이틀 씬. Build Settings 0번 |
| `Assets/00_Scenes/BuildScene/IntegrationTest.unity` | 통합 테스트 씬 (맵 + A·B + 전투 HUD + GameUI). 타이틀의 새 게임이 여기로 들어간다. Build Settings 1번 |
| `Assets/00_Scenes/BuildScene/MainGame.unity` | 최종 게임 씬 자리 (아직 비어 있음) |

## 메인 씬에 넣기

게임 씬을 열고 `Tools/Game UI/2. 열린 씬에 GameUI 넣기`를 실행한다. EventSystem이 없으면 같이 만든다.
그다음 `GameUI/Ending`의 **Final Stage Id**에 마지막(보스) 스테이지 ID를 넣는다. 0이면 자동으로 뜨지 않고 `EndingView.ShowEnding()` 호출로만 뜬다.

> 통합 테스트 씬(`IntegrationTest`)에는 이미 들어가 있다. 다른 팀원 씬에는 씬 담당자가 넣는다(씬 충돌 방지).

## 기능

| UI | 동작 |
|---|---|
| 일시정지 (`PauseMenuView`, `GamePause`) | 플레이 중 ESC → `Time.timeScale = 0`, 소리 정지, "UI" 맵을 뺀 입력 액션 끄기, 커서 풀기. 보상 창·스킬창이 떠 있으면 열리지 않음. ESC를 다시 누르면 팝업 → 설정 → 메뉴 순으로 닫힘 |
| 설정 (`SettingsView`, `GameSettings`) | 마스터/BGM/SFX 볼륨, 마우스 감도(PlayerALook·PlayerBLook에 적용), 그래픽 품질, 해상도, 전체 화면, 수직 동기화. PlayerPrefs에 저장, 게임 시작 때 자동 적용 |
| 웨이브 알림 (`WaveHudView`) | 웨이브 시작·클리어·실패 배너, 진행 중 남은 적 수와 시간제 웨이브의 남은 시간 |
| 확인 팝업 (`ConfirmPopupView`) | 세이브가 있을 때 새 게임, 타이틀로, 게임 종료 확인 |
| 로딩 (`SceneLoader`, `LoadingScreenView`) | 비동기 로딩 + 진행 바 + 랜덤 팁. `SceneLoader.Load(경로)` |
| 엔딩 (`EndingView`) | 클리어 결과(플레이 시간, 클리어 웨이브, 증강 수) → 크레딧 스크롤 → 타이틀 |

### BGM/SFX 볼륨
오디오 매니저([Audio.md](Audio.md))로 재생하는 소리에는 설정 창의 BGM/효과음 볼륨이 바로 적용된다. 매니저를 거치지 않는 소리(예: GameFeel 효과음)까지 묶고 싶을 때만 `Resources/GameAudioMixer.mixer`를 만들어 `BgmVolume`, `SfxVolume`을 노출하면 된다.

### 일시정지와 같이 바뀐 기존 코드
- `TimeScaleController`, `PlayerTime`: 일시정지 중에는 timeScale을 덮어쓰지 않고, 플레이어 슬로우 예외도 멈춤
- `CursorManager`: 일시정지 메뉴가 쓴 ESC로 커서를 다시 풀지 않음
- `SkillWindowToggle`(G), `WavePoint`(Z 테스트 키): 일시정지 중 무시
- `WaveController`/`WavePoint`: `OnWaveStarted`, `OnWaveAborted` 이벤트와 남은 적 수·경과 시간 읽기 전용 속성 추가
- `StartMenuView`: 새 게임 확인, 설정·종료 버튼, SceneLoader로 로딩

## 프리팹을 다시 만들 때
`Tools/Game UI/1. UI 프리팹 만들기`는 프리팹을 **덮어쓴다**. 리소스를 넣기 시작한 뒤에는 실행하지 말 것.
