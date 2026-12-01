# 커밋 컨벤션

이 저장소는 [Conventional Commits 1.0.0](https://www.conventionalcommits.org/ko/v1.0.0/) 형식을 따른다. 표준 타입에 더해, Unity 에셋 폴더마다 대응하는 Unity 타입을 쓴다. 규칙은 commit-msg 훅([.husky/csx/commit-lint.csx](../.husky/csx/commit-lint.csx))이 커밋할 때 자동으로 검사한다.

## 메시지 형식

```
<type>[(scope)][!]: <description>

[body]

[footer]
```

- **type**: 아래 표의 타입 중 하나다. 대소문자를 구분하지 않지만 소문자로 쓴다. 영문 그대로 쓴다.
- **scope** (선택): 변경 범위를 괄호 안에 쓴다. 영문 소문자로 쓴다. 예: `feat(player)`, `art(ruins)`
- **!** (선택): 하위 호환이 깨지는 변경이면 콜론 앞에 붙인다. 예: `refactor(save)!: ...`
- **description**: 한국어로 쓰고 끝에 마침표를 찍지 않는다. 예: `대시 기능 추가`
- **body** (선택): 헤더 다음에 빈 줄 하나를 두고 한국어로 쓴다. 무엇을 왜 바꿨는지 적는다.
- **footer** (선택): 하위 호환이 깨지는 변경은 `BREAKING CHANGE: <설명>`처럼 토큰을 대문자 영문으로 쓴다.

`Merge `, `Revert "`, `fixup! `, `squash! `, `amend! `로 시작하는 git 자동 생성 메시지는 검사하지 않는다.

## 표준 타입

| 타입 | 해당하는 변경 | 예시 |
|---|---|---|
| `feat` | 새 기능이나 게임플레이 동작 추가. 스크립트와 함께 프리팹·씬·데이터가 바뀌어도 기능 하나를 이루면 `feat`으로 묶는다 | `feat(player): 대시 기능 추가` |
| `fix` | 버그 수정. 잘못된 동작, 예외, 잘못 연결된 참조 등 | `fix(camera): 회전 스냅 후 락온이 풀리는 문제 수정` |
| `docs` | 문서만 변경. `Docs/`, README, `CLAUDE.md`, `GEMINI.md`, 코드 주석만 고친 경우 | `docs: 커밋 컨벤션 문서 추가` |
| `style` | 동작이 바뀌지 않는 코드 서식 변경. 들여쓰기, 공백, 줄바꿈, `dotnet format` 결과 | `style: 플레이어 스크립트에 dotnet format 적용` |
| `refactor` | 동작을 바꾸지 않는 코드 구조 변경. 이름 변경, 클래스 분리, 중복 제거 | `refactor(npc): 욕구 처리를 별도 컴포넌트로 분리` |
| `perf` | 성능 개선이 목적인 코드 변경 | `perf(world): 타일 조회 결과 캐싱` |
| `test` | 테스트 코드 추가·수정 | `test(build): 배치 겹침 테스트 추가` |
| `build` | 빌드와 패키지 의존성 변경. `Packages/manifest.json`·`packages-lock.json`의 패키지 추가·제거·버전 변경, 빌드 프로필 | `build: Unity Pipeline 패키지 추가` |
| `ci` | CI 설정 변경. `.github/workflows/`의 GitHub Actions 워크플로 등 | `ci: Gemini 커밋 리뷰 워크플로 모델 변경` |
| `chore` | 위 어디에도 속하지 않는 저장소 관리. `.gitignore`, `.gitattributes`, `.editorconfig`, `.husky/`, `dotnet-tools.json` 등 | `chore: Artsystack PSD 원본 파일 무시` |
| `revert` | 이전 커밋 되돌리기. git이 만든 `Revert "..."` 메시지를 그대로 써도 된다 | `revert: 대시 기능 제거` |

## Unity 타입

에셋만 바뀐 커밋은 바뀐 폴더에 대응하는 타입을 쓴다.

| 타입 | 폴더 | 해당하는 변경 | 예시 |
|---|---|---|---|
| `scene` | `Assets/00_Scenes` | 씬 추가·수정. 배치, 조명, 씬 설정 | `scene: 프로토타입 월드 테스트 씬 추가` |
| `prefab` | `Assets/02_Prefabs` | 프리팹 추가·수정. 구성, 컴포넌트 값, 변형(variant) | `prefab(building): 오두막 프리팹 추가` |
| `art` | `Assets/03_Art` | 텍스처, 모델, 머티리얼, 셰이더 | `art(ruins): 빛나는 문양 머티리얼 추가` |
| `anim` | `Assets/04_Animations` | 애니메이션 클립, 애니메이터 컨트롤러 | `anim(player): 대시 애니메이션 추가` |
| `vfx` | `Assets/05_VFX` | 파티클, VFX 그래프, 이펙트용 셰이더 | `vfx: 모닥불 연기 추가` |
| `audio` | `Assets/06_Audio` | 음악, 효과음, 오디오 믹서 | `audio: 숲 환경음 추가` |
| `ui` | `Assets/07_UI` | UI 스프라이트, 폰트, UI 프리팹, UI Toolkit 문서 | `ui(hud): 허기와 체온 바 추가` |
| `data` | `Assets/08_Data` | ScriptableObject, 데이터 테이블, 수치 조정 | `data(weapon): 창 사거리 조정` |
| `settings` | `Assets/09_Settings`, `ProjectSettings/` | 렌더 파이프라인 에셋, 품질·입력·태그·레이어, 스크립팅 정의 심볼 등 프로젝트 설정 | `settings: 모바일 URP 에셋 버전 13으로 업그레이드` |
| `asset` | `Assets/ThirdParty`, `Assets/Plugins` | 외부 에셋의 추가·업데이트·제거. 아트 팩, UI 킷, 사운드 팩, 코드 플러그인(Feel, Odin 등) 등 내용의 종류와 관계없이 모두 `asset`을 쓴다 | `asset: Odin Inspector 플러그인 추가` |

## 판단이 애매한 경우

- **외부 에셋이 공용 폴더를 덮어쓴 경우**: Synty 팩처럼 `PolygonGeneric` 같은 공용 폴더의 `.meta`가 함께 바뀌면, 팩 추가 커밋에 같이 넣는다.
- **외부 에셋을 프로젝트 폴더로 가져와 고친 경우**: `ThirdParty`의 원본을 복사해 `03_Art` 등에서 수정하면, 그 커밋은 바뀐 폴더의 타입(`art` 등)을 쓴다.
- **외부 에셋 때문에 프로젝트 설정이 바뀐 경우**: Odin Inspector 설치 후 `ODIN_INSPECTOR` 심볼이 `ProjectSettings/`에 추가되는 것처럼, 설정 변경이 에셋 추가에 딸려 온 것이면 `asset` 커밋과 `settings` 커밋을 나눈다. 설정 커밋을 에셋 커밋 뒤에 둔다.
- **여러 폴더가 함께 바뀐 경우**: 서로 관련 없는 변경이면 커밋을 나눈다. 기능 하나를 이루는 변경이면 그 목적에 맞는 표준 타입(`feat`, `fix` 등) 하나로 묶는다.
- **스크립트 (`Assets/01_Scripts`)**: Unity 타입이 따로 없다. 변경 목적에 따라 `feat`, `fix`, `refactor`, `perf`, `style`, `test`를 쓴다.

## 훅 설치

클론한 뒤 한 번 실행한다.

```bash
dotnet tool restore
```

```bash
dotnet husky install
```

설치하면 커밋할 때 두 가지를 검사한다.

- **pre-commit**: 스테이징된 `Assets/01_Scripts/**/*.cs`에 `dotnet format --verify-no-changes`를 실행한다.
- **commit-msg**: 이 문서의 메시지 형식과 타입을 검사한다. 타입 목록은 `.husky/csx/commit-lint.csx`에 있고, 타입을 추가하거나 바꾸면 이 문서도 함께 고친다.
