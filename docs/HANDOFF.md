# CharacterRig 인수인계

**2026-12-16 · 유지보수 M01–M08 완료** · [변경 기록](PLAN-cleanup.md) · [아키텍처](ARCHITECTURE.md) · [빌드와 검증](MAINTENANCE.md)

사용법은 [그림 설명서](guide/README.md), [화면 조작](USER-GUIDE.md), [파일과 CLI](AUTHORING-FILES.md)에서 찾는다. 설계의 배경은 [저장소 방향](PLAN-characterRig.md)과 [이전 계획서](history/README.md)에 있다.

## 1. 무엇인가

유니티 런타임(`ked-presentation-runtime`)이 정한 리그 위에서 **캐릭터 모션**과 **이모지**를 만드는 저작 도구다.
마야식 그래프 에디터 · 뷰포트 · 도프 시트로 움직임을 만들고, 런타임이 읽는 파일로 내보낸다.

| 만드는 것 | 화면 | 내보내는 것 |
|---|---|---|
| 캐릭터 모션 | 모션 — 모션 목록 · 하이어아키 · 채널 박스 · 그래프 | `motions.json` (`motions/2`) |
| 이모지 | 이모지 — 이모지 목록 · 그림 목록 · 수명의 띠 · 그래프 | `emojis.json` (`emojis/2`) |
| 연출 클립 | 클립 — 배역별 트랙에 모션 블록을 놓고, 선택한 블록의 원본 모션을 그래프에서 편집한다 | 굽기로 모션 하나가 되어 `motions.json`으로 |

- 저장소 `123456789qwaszx/ked-motion-tool-characterRig`. 일은 **`dev`**에서 한다(`main`은 릴리스한 판 — `MAINTENANCE.md` §4.8). CI는 푸시와 PR에서 빌드 · 테스트(Linux).
- .NET 10 SDK · Avalonia 12 · xunit + Avalonia.Headless(화면) · NUnit(코어 사본의 테스트).
- 새 이모지, 트윈머신, 비교, 설정, 단축키(F1)는 별도 창으로 열린다.

## 2. 편집기와 런타임의 역할

| 결정 | 뜻 |
|---|---|
| **구조는 유니티가 정한다** | 리그 · 노드 · 컨트롤러 표는 런타임의 덤프(`rig-schemas.json`)가 유일한 진실이다. 툴은 리그를 짓지 않는다. 이모지는 리그의 **틀**만 런타임이 정하고, 그림이 몇 장인가 · 이름 · 키는 툴이 정한다 |
| **코어 사본은 고치지 않는다** | `src/Ked.Presentation.Core`는 런타임 코어의 사본. 흐름은 한 방향(런타임 → 사본). 필요한 것은 런타임에서 먼저 정한다 — `vendoring.md` |
| **형식을 이끌지 않는다** | `motions/2` · `emojis/2`는 런타임의 형식이다. 툴이 먼저 바꾸지 않는다 |
| **포즈 평가** | 런타임 코어로 모션과 이모지를 평가한다. 초상 크기는 툴의 `PortraitLayout`이 높이에 맞추므로 원본 픽셀 크기를 적용한 런타임과 다를 수 있다 |
| **진실은 저작 원본** | `*.motion-authoring.json`(`motion-authoring/3`)이 주인이고 `motions.json` · `emojis.json`은 산출물이다 |
| **편집 이력** | `MotionEditor`에서 한 조작을 한 칸으로 묶는다. 문서 변경은 `Revision`, 저장 지점은 `StateId`, 키 없는 포즈는 `RecordExternal`과 뷰포트 상태로 확인한다 |
| **재생 기준** | 저작본의 `previewMode`는 편집용이다. 런타임의 상대·절대 재생은 대본에서 정한다. Story Tools가 전달한 미리보기 조건은 저작본에 기록하지 않는다 |
| **조작은 마야** | 단축키 · 그래프 · 타임 슬라이더 · 트윈머신. 표는 F1 |
| **이 툴이 하지 않는 것** | 카메라를 움직이는 것 · 컷 · 세트 · 화면 전환(형제 저장소의 일). 대본(Yarn) · 커맨드. 씬은 "캐릭터를 세워 보는 자리"이고 하나만 쓴다(멈춘 카메라 값은 있다) |
| **공유 코드** | `Mt.Graph`와 `Mt.Graph.Avalonia`는 Story Tools도 사용한다. 공개 API의 사용처를 확인하고 직렬화 필드는 저장·내보내기 결과로 검증한다 |

## 3. 작업별 시작점

| 하려는 일 | 먼저 읽을 곳 |
|---|---|
| 키를 움직인 뒤 다른 화면이 따라오지 않는다 | [키 편집과 알림 순서](ARCHITECTURE.md#2-키를-옮기고-놓을-때) |
| 저장 표시가 남거나 실행 취소 후 다른 키가 바뀐다 | [이력과 문서 교체](ARCHITECTURE.md#3-실행-취소와-문서-교체) |
| 클립의 반복 경계, 이모지 수명, 잔상이 어긋난다 | [시각 변환과 캐시](ARCHITECTURE.md#4-재생-시각과-포즈) |
| 저작본은 저장됐는데 플레이어에서 바뀌지 않는다 | [파일 반영 흐름](ARCHITECTURE.md#5-열기와-저장의-경계) · [게임 파일 자리](../src/Mt.Authoring/Delivery/GameDelivery.cs) |
| 편집 지연을 측정한다 | [성능 측정 조건과 명령](PERFORMANCE.md) |
| 화면 구성을 검토한다 | [변경 전 UX 조사](UX-REVIEW.md) · [현재 작업 흐름](USER-GUIDE.md) |

## 4. 파일과 형식

| 파일 | 형식 | 주인 | 비고 |
|---|---|---|---|
| `*.motion-authoring.json` | `motion-authoring/3`(11-18 — 이모지의 프레임이 30fps) | 이 툴 | 모션 · 씬 · 클립 · 이모지 · 덤프 참조 · 지을 때의 스키마(`builtOn`). 손으로(또는 AI가) 써도 된다 — 키에는 값과 탄젠트 **종류**만 적으면 읽을 때 값이 선다 |
| `motions.json` | `motions/2` | 런타임 | 정규 직렬화 — 유니티 내보내기와 바이트까지 같다(골든 테스트) |
| `emojis.json` | `emojis/2` | 런타임 | 구간마다 따로 선 클립. 내보낸 것을 런타임 로더로 다시 읽어 본다 |
| `ExportedTuning/rig-schemas.json` 외 | 유니티 덤프 | 런타임 | 내장본 `Mt.Authoring/Defaults/ExportedTuning`. 덤프 옆의 깊이 · focus · 기준 해상도 · 컨트롤러 표 · 이모지 자리 표도 읽는다 |
| `controllers.json` | `controllers/1` | 리거 | 손잡이 표. 내장본 `Defaults/controllers.json` |
| `<이름>.game.json` | `ked-motion-game/1` | 이 툴 | 저작본 기준 게임 파일 경로와 마지막으로 반영한 내용의 지문 |
| `settings.json` | 툴 내부 | 사용자 | `%APPDATA%/ked-motion-tool-characterRig/` |

읽는 것은 지금 형식뿐이다 — 옛 형식을 옮겨 읽는 길(마이그레이션)은 두지 않는다. 다른 판의 저작본은 거부하고, 지운 기능의 흔적이 든 문서는 검증이 문제로 알린다.

## 5. 연관 저장소와 견본

| 대상 | 변경 방향 |
|---|---|
| `ked-presentation-runtime` | 코어와 덤프의 원본이다. [반입 기록](../src/Ked.Presentation.Core/vendoring.md)과 [런처용 버전 정보](../release.json)의 커밋을 대조한다. 무대 등가 견본은 반대로 툴에서 런타임으로 전달한다. |
| `ked-story-tools` | 그래프 모듈을 복사해 사용한다. 저작본을 열 때 모션 이름과 미리보기 조건도 전달한다. |
| `ked-launcher` | 릴리스의 `release.json`을 읽고 저작본 경로를 전달한다. |
| `ked-motion-tool-extend` · `ked-motion-tool-screenTransition` | 컷과 화면 전환을 각각 담당한다. 설정 파일은 도구별로 분리한다. |

[이모지 견본](../examples/emoji/README.md)은 `EmojiExamples.cs`에서 만들고 [파일 예시](../examples/authoring/)는 `AuthoringExampleTests`로 검증한다. [연출 카드 모음](../library/README.md)은 `LibraryTests`가 저작본에서 다시 내보낸 결과와 저장된 산출물을 비교한다.

## 6. 검증 범위

[유지보수 안내](MAINTENANCE.md)의 같은 기준 커밋에서 빌드와 세 테스트 프로젝트의 결과를 확인한다. Linux 헤드리스에서 확인할 수 있는 것은 입력 처리, 문서 상태, Skia 렌더링이다. Windows 배포본을 확인할 때는 다음 동작을 따로 점검한다.

- 런처로 저작본을 열고 Story Tools에서 같은 파일의 다른 모션을 호출한다. 기존 창이 활성화되고 지정한 모션과 미리보기 조건이 적용되는지 확인한다.
- 파일 선택 창과 외부 파일 끌어놓기, 한글 조합 중 입력, 보조 창의 포커스를 확인한다.
- 복사한 프로젝트에서 저장 후 게임 파일 반영 상태를 확인한다. 외부에서 대상 파일을 바꾼 뒤 다시 저장하면 저작본 저장과 덮어쓰기 거부가 구분돼야 한다.

## 7. 변경을 남길 때

작업 브랜치는 `dev`다. 기능과 회귀 테스트, 관련 안내를 함께 갱신한다. [릴리스 절차](MAINTENANCE.md#48-릴리스)는 별도로 진행한다.
