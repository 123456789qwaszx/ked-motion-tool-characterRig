# 유지보수 — ked-motion-tool-characterRig

코드를 고치는 사람을 위한 문서. 빌드·테스트·CI, 코드 지도, 지켜야 할 불변식, 자주 하는 작업의
절차, 테스트 작성 요령, 함정 목록. 사용법은 [`USER-GUIDE.md`](USER-GUIDE.md), 전체 그림은
[`HANDOFF.md`](HANDOFF.md). 끝난 일의 계획서(결정의 까닭)는 [`history/`](history/README.md).

## 1. 빌드 · 테스트 · CI

```
dotnet restore KedMotionTool.sln
dotnet build   KedMotionTool.sln --configuration Release      # TreatWarningsAsErrors — 경고 하나가 빌드를 깬다
dotnet test    KedMotionTool.sln --configuration Release --logger "console;verbosity=normal"
dotnet run     --project src/Mt.App/Mt.App.csproj
```

- SDK는 `global.json`(10.0.100, latestFeature). 패키지 판은 `Directory.Packages.props` 한 곳(Avalonia 12.1.1).
- `Directory.Build.props`: ImplicitUsings·Nullable·TreatWarningsAsErrors·LangVersion latest. 반입 코어만 자기 csproj에서 LangVersion 9 · netstandard2.1 · ImplicitUsings/Nullable 끔으로 되돌린다(유니티 호환).
- CI: `.github/workflows/test.yml` — `main`·`dev` 푸시와 PR, ubuntu-latest, restore → build → test. 테스트 프로젝트 셋(Core 426 · Authoring 320 · App 134건, 2026-11-12). Windows 패키지 스모크는 아직 없다.
- 릴리스: `.github/workflows/release.yml` — `v*` 태그를 밀면 windows-latest가 `Mt.App`을 exe 하나(win-x64, self-contained)로 지어 GitHub 릴리스에 붙인다(§4.8).
- 로컬에 SDK를 못 깔면 CI가 유일한 검증이다. `dotnet test`의 요약 줄이 **셋**(세 프로젝트) 나오는지 세고 "전부 통과"라고 말한다 — 빌드에 실패한 프로젝트는 조용히 건너뛴다.

## 2. 코드 지도 — 어디를 열면 되나

| 하고 싶은 것 | 자리 |
|---|---|
| 모션·채널·키 모델, 씬 모델 | `Mt.Graph/Model/MotionAsset.cs`(모션 · 채널 · 키) · `Mt.Authoring/Model/MotionDocument.cs`(문서) · `SceneAsset.cs` · `StageNodes.cs`(무대 뼈대 이름 규약·패럴랙스 상수) |
| 편집 명령 전부(undo 포함) | `Mt.Authoring/Editing/MotionEditor.cs`(+ `.Clips.cs` · `.Emojis.cs`) — `Mutate`·`Batch`·`RecordExternal`·`Undo/Redo`·끄는 조작(`BeginGesture`·`GestureChanged`·`EndGesture`) |
| 저작 원본 읽고 쓰기 | `Serialization/MotionDocumentJson.cs` (`motion-authoring/3`만 읽는다) |
| `motions.json` 읽고 쓰기 | `Serialization/MotionsJson.cs` (`motions/2` 정규 직렬화·관용 읽기) |
| 규칙·경고·돕는 손 | `Validation/MotionValidator.cs`(코어 `MotionRules`) · `ClipValidator.cs` · `EmojiValidator.cs` · `MotionFixes.cs` · `MotionExport.cs` · `EmojiExport.cs` |
| 문서가 스키마를 지키는가 · 덤프가 달라졌을 때 | `Schema/SchemaContract.cs`(막는 문제) · `SchemaDiff.cs`(알림 + 이름 바꾸기 따라가기) |
| 연출 클립 | `Model/ClipAsset.cs` · `Editing/MotionEditor.Clips.cs` · `Preview/ClipPreview.cs` · `ClipBake.cs` · `Mt.App/Views/ClipTimelineView.cs` · `MainWindow.Clips.cs` |
| 이모지 | `Model/EmojiAsset.cs` · `EmojiLife.cs` · `EmojiMoves.cs` · `Editing/MotionEditor.Emojis.cs` · `Rig/EmojiRigFrame.cs` · `EmojiLocatorFile.cs` · `Preview/EmojiPreview.cs` · `Mt.App/Views/ViewportView.Emoji.cs` · `EmojiLifeStripView.cs` · `MainWindow.Emojis.cs` · `.Life.cs` · `.NewEmoji.cs` |
| 트윈머신 | `Graph/TweenMath.cs` · `MotionEditor.TweenKeys` · `MainWindow.Tween.cs` |
| 명령줄 | `Mt.Cli/MtCli.cs`(읽기 · 검증 · 내보내기 · 포즈 · 굽기) · `MtCli.Create.cs` · `MtCli.Build.cs`(만들기 — `MotionEditor`를 지난다). 부르는 것은 저장소 루트의 `mt` · `mt.cmd` |
| 리그 덤프·내장본·컨트롤러 표·깊이·focus·기준 해상도 | `Rig/RigSchemaFile.cs` · `BuiltinTuning.cs` · `ControllersFile.cs`(`controllers/1`) · `DepthTuningFile.cs`(MaxLevel 40) · `FocusTuningFile.cs` · `BaseResolutionFile.cs` |
| 씬 조립(무대 뼈대 → 오브젝트 → 깊이 → place → 오프셋 → 샷) | `Preview/ScenePreview.cs` · `StageShotResponse.cs` |
| 시각의 포즈, 포즈 → 키 값 | `Preview/MotionPreview.cs` · `PoseEdit.cs`(`RootDeltaToLocal`·`AngleDelta`·`ScaleAlong`·`KeyValueFor`) |
| 초상 배치·사각형 | `Preview/PortraitLayout.cs`(높이 맞춤 — 런타임은 2026-11-09에 원본 픽셀 크기로 바꿨고 이 툴은 아직 따라가지 않았다, `PLAN-rig-layers.md` §6 P3) |
| 재생 시계 | `Preview/PlaybackClock.cs` |
| 그래프 수학(순수) | `Mt.Graph/Graph/` — `GraphCamera`(좌표) · `GraphHitTest` · `TangentMath` · `HandleMath` · `KeyOps` · `KeySelection` · `KeyClipboard` · `TimeSnap`(DefaultStep 1/30) · `TimeText` · `TimeSliderOps` · `CurveSampler` · `RelativeInput`(`+=3`) |
| 프리셋 모션 9종 | `Presets/MotionPresets.cs` |
| 설정 파일 | `Settings/ToolSettings.cs` |
| 셸 | `Mt.App/MainWindow.*.cs` — 맡은 일별 partial: `axaml.cs`(필드 · 화면 짜기 · 모션 목록과 인스펙터 · 명령) · `Mode`(작업 모드) · `Tools`(뷰포트 위 도구 띠) · `Shortcuts`(전역 단축키) · `Settings`(설정 · 창 배치 · 설정 창 · F1) · `Files` · `Document`(창 제목 · 저장하지 않은 것을 묻기 · 자동 저장본 되살리기) · `Scene`(하이어아키 · 씬 탭) · `ChannelBox` · `Outliner`(그래프 왼쪽 채널 목록) · `Problems`(문제 칸) |
| 뷰포트 바인딩·보기 이동·입력 | `Mt.App/Views/ViewportView.cs`, 이모지 조작은 `ViewportView.Emoji.cs` |
| 재생 시계·편집 시각 | `ViewportView.Playback.cs` · `Mt.Authoring/Model/ClipAsset.cs`의 `ClipTiming` |
| 모션·클립 포즈 | `ViewportView.Pose.cs` · 미확정 축의 이력은 `ViewportView.Pending.cs` |
| 이모지 포즈·변환 캐시 | `ViewportView.EmojiPose.cs` · `Mt.Authoring/Preview/MotionPreviewCache.cs` |
| 무대 그리기·잔상·궤적 | `ViewportView.Render.cs` · `ViewportView.Guides.cs` |
| 그래프 표시·바인딩·키보드 | `Mt.Graph.Avalonia/GraphEditorView.cs` |
| 그래프 포인터 입력·확정 | `GraphEditorView.Pointer.cs`에서 버튼과 도구에 따라 동작을 고른다. 포인터 캡처와 해제는 `PointerDrag.cs`가 맡는다. |
| 그래프에서 키·핸들·곡선 찾기 | `GraphEditorView.HitTest.cs`에서 보이는 곡선과 잠금 상태를 검사한다. |
| 그래프 드래그 미리보기 | `GraphEditorView.Preview.cs`에서 복사한 키에 이동·스케일·탄젠트 편집을 적용한다. |
| 도프 시트 · 타임 슬라이더 · 레인지 | `Mt.Authoring/Graph/DopeSheetRows.cs` · `Views/DopeSheetView.cs` · `TimeSliderView.cs` · `RangeSliderView.cs` |
| 문서 경로·자산 동기화·저장·내보내기·자동 저장 | `Mt.App/Services/DocumentSession.cs` |
| 내장 데이터 | `Mt.Authoring/Defaults/` — `ExportedTuning/`(덤프 사본, 원본 커밋은 `BuiltinTuning.Source`) · `controllers.json` · `stage-skeleton.json` |
| 유니티 프리팹에서 뼈대 다시 뽑기 | `tools/prefab-to-stage-rig.py` · `prefab-tree.py` |

### 그래프 입력을 고칠 때

`Mt.Graph.Avalonia`를 다른 도구로 옮길 때는 `GraphEditorView*.cs` 네 파일과 `PointerDrag.cs`, `EditorMarkers.cs`를 함께 가져간다.

- 포인터를 누르면 `StartDrag`에서 캡처한다. 놓을 때 `PointerDrag.Finish`가 시작한 포인터인지 확인한 뒤 `CommitDrag`가 편집을 확정한다. Esc, 캡처 상실, 뷰 분리는 `ResetDrag`에서 미리보기를 버린다.
- 키와 핸들을 여러 번 움직여도 확정은 이력 한 칸이다. `IGraphEditor.SetKeysMany` 또는 `Batch`로 묶는다. 라소와 박스는 놓는 순간에만 도프 시트와 공유하는 키 선택을 바꾼다.
- `GraphEditorViewTests.Pointer.cs`는 키 삽입, 핸들, 라소, 리전과 이력 복원을 검사한다. `InteractionStabilityTests`는 편집 중 문서·도구·잠금 상태 변경도 다룬다.

```sh
dotnet test tests/Mt.App.Tests -c Release --filter 'FullyQualifiedName~GraphEditorViewTests|FullyQualifiedName~InteractionStabilityTests'
```

### 뷰포트의 시각과 포즈를 고칠 때

- 모션과 클립은 `PlaybackClock` 하나를 사용한다. 클립에서 `Time`은 무대 시각이고 `EditTime`은 고른 블록의 현재 회차 안에서 키를 놓을 시각이다. `ClipTiming.CycleStart`가 포즈 합성과 눈금의 기준을 정한다. `CycleAt`은 반복 경계에서 앞 회차의 마지막 키를 편집 대상으로 둔다.
- `PoseAt(seconds)`는 그 시각의 씬을 평가한다. `CurrentPose()`는 들고 있는 포즈가 있으면 그것을 사용하고, 평소에는 평가한 씬 위에 미확정 축과 드래그를 순서대로 적용한다. 잔상과 궤적은 `PoseAt`을 사용한다.
- 이모지 수명 보기에서는 `LifeMoment`로 현재 구간과 프레임을 구한다. `EmojiTimelineTime`은 구간의 시작 프레임을 더해 그래프와 도프 시트가 읽을 초로 바꾼다. `EmojiNow`가 정한 인물과 포즈를 함께 그린다.
- 변환 캐시는 뷰포트마다 따로 둔다. 편집·복원 중에는 변경 번호가 같아도 이전 변환을 재사용하지 않는다. 탄젠트 미리보기 교체·해제 시 임시 변환을 비운다.

아래 명령은 900×600에서 모션과 포즈 유지, 반복 클립과 뮤트, 이모지 타임라인과 수명 구간을 PNG 9장으로 남긴다. 같은 환경에서 변경 전후 결과를 비교한다. 경로를 생략하면 상태 검사만 실행한다.

```sh
MT_RENDER_DIR="$PWD/viewport-shots" dotnet test tests/Mt.App.Tests -c Release --filter FullyQualifiedName~ViewportEvaluationTests
dotnet test tests/Mt.Authoring.Tests -c Release --filter FullyQualifiedName~ClipPreviewTests
```

### 창에서 선택과 시각을 연결할 때

- `MainWindow.Selection.cs`에서 키 선택, 곡선 잠금·뮤트, 클립보드를 공유한다. 그래프가 삭제하거나 잠근 곡선을 선택에서 제외한 뒤 도프 시트와 뷰포트가 활성 곡선을 읽는다. 하이어아키나 아웃라이너에서 직접 고른 노드는 키를 선택해도 유지한다. 다른 모션을 연결하면 다시 키를 따라간다.
- `MainWindow.TimeSync.cs`의 `SynchronizeTime`에 그래프·도프 시트가 요청한 초를 넘기면 뷰포트를 한 번 이동한다. 뷰포트 알림을 받을 때는 인자 없이 호출해 현재 시각을 읽는다. 대상 패널이 보내는 알림은 갱신을 마칠 때까지 무시한다.
- `ViewportView.Playback.cs`는 재생 범위 끝에서 다시 시작하거나 모션 길이를 줄여 시계가 이동하면 첫 재생 틱 전에 알린다. `MainWindow.TimeAxes.cs`는 패널에 보이는 시간 범위를 맞춘다.

| 편집 대상 | 커서가 가리키는 시각 |
|---|---|
| 단독 모션 | 그래프와 도프 시트는 길이 뒤에도 키를 놓을 수 있다. 뷰포트는 끝에서 멈춘다. |
| 클립 블록 | 뷰포트는 무대 시각을 쓴다. 편집기와 눈금은 현재 회차의 `ClipBlockTimeOffset`을 읽는다. 역할을 뮤트하거나 복구할 때는 재생 헤드를 옮기지 않는다. |
| 이모지 수명 | 그래프·도프 시트·수명 띠는 현재 원본 프레임을 공유한다. 구간 편집과 실행 취소 뒤에는 같은 경과 시간에서 다시 계산하고 퇴장이 끝나면 마지막으로 본 프레임을 유지한다. 키 편집기에서 시간을 옮기면 타임라인 보기로 돌아간다. |

`EditingUxTests.Synchronization.cs`와 `ViewportEvaluationTests.cs`에서 커서 위치, 알림 횟수, 선택 유지와 보기 전환을 확인한다.

```sh
dotnet test tests/Mt.App.Tests -c Release --filter 'FullyQualifiedName~EditingUxTests|FullyQualifiedName~ViewportEvaluationTests'
```

## 3. 깨면 안 되는 불변식

1. **편집은 `MotionEditor`만 지난다.** 뷰·세션은 모델을 직접 바꾸지 않는다. 새 편집 기능은 `MotionEditor`에 메서드를 더하고(`Mutate` 또는 `Batch`), 뷰는 그것을 부른다. 드래그 중간값은 렌더만(`_overrides`), 놓는 순간이 편집 하나.
2. **조작 하나 = 되돌리기 한 칸.** 여러 명령이 한 조작이면 `Batch`로 감싼다. 문서 밖 상태(키 없는 포즈 등)의 변화는 `RecordExternal(undo, redo)`로 같은 줄에 올린다. 무변경 조작은 기록하지 않는다(`Commit`이 JSON 전후를 비교). 던지는 명령은 흔적이 없다. 끄는 동안 문서를 바꿔 보이는 조작(트윈머신의 슬라이더)은 `BeginGesture` … `EndGesture`로 묶는다 — 놓을 때 한 칸. 자세한 정책과 테스트는 `history/PLAN-undo.md`.
3. **Core 사본(`src/Ked.Presentation.Core`)은 고치지 않는다.** 소비자 쪽에서 적응한다. 필요한 것은 런타임(`ked-presentation-runtime`)에서 먼저 정한다. 동기화 절차는 `src/Ked.Presentation.Core/vendoring.md`.
4. **산출물 등가.** `MotionsJson` 쓰기는 정규 직렬화(§7)이고 유니티 `MotionClipExporter`와 바이트까지 같아야 한다. `MotionsJsonTests.nod_bow를_편집기로_지어_내보내면_Unity_산출물과_바이트까지_같다`가 심판이다.
5. **보이는 것 = 재생하는 것.** 뷰포트 포즈는 코어 `MotionMath.Compose`·`StageState` 폴드 함수로만 만든다. 화면용 근사 수식을 두지 않는다.
6. **툴은 Yarn·커맨드를 모른다.** `Mt.Authoring`에 그 타입을 들이지 않는다.
7. **스키마 계약.** 문서(모션 · 클립 · 이모지)는 덤프에 있는 리그와 노드만 쓴다 — 어긋나면 막는 문제다. 그 검사는 `SchemaContract` 한 곳에만 둔다.
8. **이모지 화면의 말.** 화면은 "그림"(코드 · 파일의 `Rig`) · "이모지 전체"(`Emoji_Offset`)라고 쓴다. 검증 · 오류 문구도 화면의 말을 쓴다.
9. **순서 규약.** 씬 조립은 런타임 대본과 같이 slot → size(깊이) → place → 오프셋 → **샷(카메라)**. 바꾸면 자리·오프셋·카메라가 서로 되감는다(2026-10-28에 두 번 겪었다).

## 4. 자주 하는 작업

### 4.1 코어 재반입 (런타임의 코어가 바뀌었을 때)

정본은 `ked-presentation-runtime`의 `Assets/Ked.Presentation/Core`다. 지금 사본은 런타임 `dev`의 `7847bf63`(2026-12-03)과 통째로 같다 — 어느 커밋에서 어떻게 떴는지는 `vendoring.md`의 표가 적는다.

1. `vendoring.md`의 절차대로 `diff -r`로 갈래를 가르고 저쪽 본으로 교체(`Tests/`·`*.meta`·`*.asmdef` 제외). 일부만 가져올 때는 가져온 파일과 원본 커밋을 표에 적는다.
2. 순수 테스트만 `tests/Ked.Presentation.Core.Tests/EditMode/`로 복사(유니티·DOTween·Newtonsoft 참조는 제외).
3. 컴파일 적응은 `Mt.Authoring`·`Mt.App`에서. 형식이 바뀌었으면 `MotionsJson`·`MotionDocumentJson`·`AuthoringFormat`·`EmojiExport`와 골든 픽스처(`tests/Mt.Authoring.Tests/Fixtures/`)를 갱신한다. 덤프가 바뀌었으면 내장본(`Defaults/ExportedTuning`)과 픽스처도.
4. 전체 빌드·테스트. `vendoring.md` 표의 원본 커밋·반입일 갱신.

### 4.2 컨트롤러 표 바꾸기 (손잡이 추가·이름·성분 라벨)

- 내장본 `Mt.Authoring/Defaults/controllers.json`(스키마 `controllers/1`). 필드: `id`·`group`(placement/depth/acting)·`label`·`node`·`kind`(position/euler/scale)·`axes`·`unit`·`axisLabels`(성분별 이름)·`manipulator`(W/E/R 기본 손잡이)·`bake`/`bakeY`(깊이 굽기)·`note`.
- 노드는 덤프 `rig-schemas.json`에 있어야 한다 — `ControllersFileTests.내장_표는_…_노드가_전부_덤프에_있다`가 지킨다.
- 덤프 옆 `presets/controllers.json`이 있으면 그것이 내장본을 이긴다(리거가 바꾸는 길).

### 4.3 프리셋 모션 추가

`Presets/MotionPresets.cs`에 항목을 더한다 — 컨트롤러 id로 채널을 적고 키는 초 단위. 전부 연기(relative) 컨트롤러여야 어느 자리에서도 같다. `MotionPresetsTests.아홉_프리셋_전부_문제_없이_더해지고_내보내진다`가 규칙 위반을 잡는다(이름·개수 갱신).

### 4.4 라벨·문구 바꾸기

채널 종류 표시는 `Model/ChannelKindLabel.cs`, 재생 기준은 `MotionModeLabel.cs`, 컨트롤러 성분은 `controllers.json`의 `axisLabels`. 종료 처리·재생 기준 콤보는 `MainWindow`의 모션 탭. 바꾸면 USER-GUIDE의 표도 같이.

### 4.5 전역 단축키 추가

`MainWindow.Shortcuts.cs`의 `OnShellKeyDown`(tunnel 핸들러, `PhysicalKey` 기준). 글 입력 칸(`e.Source is TextBox`)은 건너뛴다. 그래프 안에서 그래프 도구가 먼저인 키(Q/W/R)는 `InsideGraph` 검사. 단축키 창(`MainWindow.Settings.cs`의 `OpenShortcuts`)의 표와 USER-GUIDE를 같이 고친다.

### 4.6 기능을 지울 때

소유자 방침은 "흔적 없이": 모델 필드 · 편집기 명령 · 직렬화 키 · 화면 · 테스트 · 문서를 한 커밋에서 다 뺀다. 지운 뒤 `grep`으로 식별자와 문서 언급을 한 번 더 훑는다. **마이그레이션은 두지 않는다** — 옛 형식 · 지운 기능을 옮겨 읽는 코드를 남기지 않는다(소유자, 2026-11-12).

### 4.7 무대 등가 견본 바꾸기

`tests/Mt.Authoring.Tests/Fixtures/stage-parity/`의 `motions.json`(툴 산출물)·`poses.json`(포즈 표)은 **이쪽이 원본**이고
런타임 저장소(`ked-presentation-runtime`) `Assets/Ked.Presentation/Tests/EditMode/UnityParity/ToolExport~/`가 사본이다(코어와 반대 방향).
고치면 `StageParityTests`를 녹색으로 만든 뒤 두 파일을 그대로 런타임 쪽에 복사하고(런타임은 소유자가 커밋한다), 그쪽 테스트 머리 주석의 출처 커밋을 고친다.
`motions.json`은 바이트 비교 대상이라 손으로 고치지 않는다 — `StageParityTests.ParityDocument()`를 고치고 내보낸 결과로 바꾼다.

### 4.8 릴리스

`main`은 릴리스한 판이다. 판 번호는 `v0.x.y` — 쓰는 사람이 따라 바꿀 것(저작본 형식 · 내보내는 파일 · 짝 런타임)이 바뀌면 가운데를, 고치기만 했으면 끝을 올린다.

1. 코어 사본이 런타임 `dev`의 커밋과 같은지 본다(`vendoring.md` — 가지의 커밋이면 먼저 맞춘다). 저장소 뿌리 `release.json`의 `pins`가 그 커밋인지도 — 어긋나면 `ReleaseManifestTests`가 막는다.
2. 릴리스 노트 `docs/releases/<태그>.md`를 쓴다 — 받기 · 짝(런타임 커밋 · 저작본 · 내보내는 파일) · 들어 있는 것 · 없는 것. 없으면 GitHub이 커밋 목록으로 채운다.
3. `dev`를 푸시하고 CI(test)가 통과하는 것을 본다.
4. `git checkout main && git merge --ff-only dev && git push origin main`
5. `git tag <태그> && git push origin <태그>` — release가 시험을 돌린 뒤 exe zip과 `release.json`을 붙인 릴리스를 만든다.

`release.json`은 런처(`ked-launcher`)가 읽는 설명 파일이다 — 이 판의 zip · 여는 파일 · 짝(런타임의 부품과 커밋) · 다루는 형식. 저장소 뿌리의 것은 바탕이고(`version` `0.0.0` · `{version}`), 판 번호와 zip의 지문은 워크플로가 채운다. 꼴은 런처 저장소 `docs/SPEC.md` §1. 코어 사본을 들일 때 `vendoring.md`와 함께 `pins`를 고친다.

## 5. 테스트 작성 요령

- **Authoring**: xunit. 편집기 테스트는 `TestDocuments.Nod()` 같은 견본으로 시작한다 — 견본은 편집기로 지어서 `CanUndo`가 이미 참이다(처음 기록이 비어 있다고 가정하지 말 것). 새 문서는 기본 씬에 `s1`이 이미 있다.
- **화면의 기능에는 테스트 손잡이를 붙인다** — `internal … FromForm()`(화면과 같은 명령 경로를 지난다)과 상태를 읽는 `internal` 속성. 이모지 셸 테스트는 `EmojiExampleWindow.Run`으로 예시 문서를 연 창에서 시작한다.
- **화면을 그림으로 뽑아 눈으로 본다** — `MT_RENDER_DIR=<폴더> dotnet test tests/Mt.App.Tests -c Release --filter EmojiShots`(헤드리스가 Skia로 실제 렌더). 전체 테스트를 `MT_RENDER_DIR`과 같이 돌리지 않는다.
- **예시 문서**는 빌더(`tests/Mt.Authoring.Tests/EmojiExamples.cs`)가 쓴다 — 고친 뒤 `MT_WRITE_EXAMPLES=1 dotnet test tests/Mt.Authoring.Tests -c Release --filter EmojiExampleTests`.
- **App(Avalonia.Headless)**: `HeadlessUi.Run(() => …)`, 입력은 `window.MouseDown/Move/Up`·`KeyPressQwerty`·`KeyTextInput`, 좌표는 `view.TranslatePoint(local, window)`. 포즈·기즈모는 `view.GizmoCenter()`·`ObjectQuad()`·`CurrentPose()` 손잡이로 읽는다.
- 헤드리스의 한계: PNG를 디코딩·인코딩하지 못한다(초상은 자리표시 사각형으로 검증) · 접힌 Expander·안 고른 탭 안의 컨트롤은 포커스를 못 받는다(늘 보이는 `RangeStartBox` 같은 칸을 쓴다) · 두 번째 창은 `ShowDialog`면 세션이 멈춘다(설정·단축키 창은 열지 않는다, 08df523 — 새 이모지 · 트윈머신 창은 `Show`라 테스트한다) · 모드를 바꾼 뒤에는 `Dispatcher.UIThread.RunJobs()`로 자리를 잡게 한다 · 되돌리기는 문서 객체를 바꾸니 `Undo()` 뒤에는 자산을 다시 찾는다 · 재생 시계는 실제 시간이라 `Assert.InRange`로 느슨하게.
- 되돌리기 테스트는 `editor.Revision`·`CanUndo`·`HasPending`로 칸 수를 센다. "조작 하나 = 한 칸"을 깨는 변경은 `MainWindowTests.복합_조작은_되돌리기_한_칸이다`가 잡는다.
- 무대 등가(`StageParityTests`)는 포즈 표를 `1e-3` 안에서 비교한다. 시작값은 표의 `start`(0이 아닌 값 — relative와 absolute가 갈리게)이고, 길이를 지난 표본이 리듀서의 끝 상태다.
- 산출물 테스트는 바이트 비교다. 직렬화 순서·소수 표기(`R`, 정수는 소수점 없이)·`-0 → 0`·LF·끝 개행 하나를 지킨다.

## 6. 함정과 메모

| 함정 | 메모 |
|---|---|
| `ScenePreview.Build` 순서 | 깊이 → place → 오프셋 → 샷. place는 그 순간의 무대를 재서 `CharFocus_Track`의 값을 푸는 것이라 뒤에 넣은 것만 살아남는다 |
| SwayPivot 같은 스트레치 노드 | 원점이 화면 크기 rect의 아래 끝이라 그림 밖이다. 뷰포트 `GizmoAnchor`가 그림 가운데로 옮긴다 |
| 그래프 마우스 동작 | 빈 곳에서 RMB 드래그 또는 Alt+LMB·MMB로 팬한다. MMB 드래그는 선택한 핸들이나 키를 옮기고, MMB 클릭은 선택한 곡선에 키를 끼운다. 이동 도구의 LMB 클릭은 키를 추가하지 않는다. |
| 시간 스냅 기본 1/30(1프레임, 30fps) | 테스트는 기대값을 1/60으로 쓰는 곳이 있어 `Show()`에서 `SnapStep = 1.0 / 60`을 둔다 |
| 재생 기준 자동 변경 | 채널이 없는 모션의 **첫 키**를 자리·깊이 컨트롤러에 놓을 때만 절대값으로 바뀐다(`EnsurePreviewModeForGroup`) |
| 자산 동기화 | `DocumentSession`은 편집기 Changed에서 리그·초상 지문(`rig=…\nbase=…\nportrait id=…`)이 바뀐 때만 다시 읽는다. 키 편집은 다시 읽지 않는다 |
| 글 칸 확정 | `OnCommit`: Enter는 확정 + 포커스를 뷰포트로, LostFocus는 글이 바뀐 때만 확정. 같은 값 재확정은 기록이 아니다 |
| 깊이 슬라이더 | 0‥40, close = 20, 그 너머는 `depth.json` 앵커의 끝 기울기로 잇는다(런타임 규칙 — 코어 `AnchorCurve`). 놓으면 DepthScale X·Y + DepthOffset의 Y를 한 번에 굽는다(둘 다 level 커브의 값) |
| 옛 파일 | 읽지 않는다. 저작본은 `motion-authoring/3`이 아니면 거부한다(/2는 이모지의 프레임이 24fps — 툴 밖의 한 번 쓰는 `tools/authoring-24to30.py`로 옮긴다, 11-18). `motions.json`도 `motions/2`가 아니면 읽지 않는다. 지운 기능(카메라 모션 · 상태 블록)이 든 문서는 열리되 검증이 문제로 알린다 |
| 안 쓰는 using | 빌드가 막지 않는다(`IDE0005`는 꺼져 있다). 훑는 법은 `PLAN-cleanup.md` §4 |
| 설정 파일 | `%APPDATA%/ked-motion-tool-characterRig/`. 옛 자리(`ked-motion-tool`)는 형제 툴의 것이다 — 읽지도 쓰지도 않는다 |
| 커밋 메시지 | 모델 식별자를 저장소 산출물에 넣지 않는다. 한국어, "무엇을 왜" |

## 7. 문서 지도

| 문서 | 내용 |
|---|---|
| `README.md` | 무엇인가 · 처음 열기 · `mt` · 문서의 지도 · 빌드 |
| `docs/HANDOFF.md` · `MAINTENANCE.md` | 인수인계 · 이 문서 |
| `docs/guide/README.md` + `img/` | 그림 설명서. 그림은 `GuideShots` · `EmojiShots`가 뽑은 화면에 `tools/guide-figures.py`가 번호를 얹은 것 — **화면의 배치가 바뀌면 다시 뽑고 그 스크립트의 자리(px)를 고친다** |
| `docs/USER-GUIDE.md` · `AUTHORING-FILES.md` | 설명서 두 권 — 화면으로 만들기 · 파일로 만들기. **화면 · 형식 · 규칙 · `mt`의 출력을 바꾸면 같이 고친다**(`AUTHORING-FILES.md`의 예시는 `AuthoringExampleTests`가 지킨다) |
| `docs/PLAN-characterRig.md` | 이 저장소의 방향(스키마 계약 · 컨트롤러 · 산출물) |
| `docs/PLAN-cleanup.md` | 정리 → 설명서 → 불편 고치기 |
| `docs/history/` | 끝난 일의 계획서 — 결정의 까닭. 지금의 명세가 아니다 |
| `src/Ked.Presentation.Core/vendoring.md` | 코어 반입 절차와 출처 |
| `examples/emoji/README.md` | 이모지 예시 |
