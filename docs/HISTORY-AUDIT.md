# R01 · CharacterRig 편집 경로 조사

2026-12-16 · [조사한 dev 코드 2592043](https://github.com/123456789qwaszx/ked-motion-tool-characterRig/commit/2592043379ecfe308a50f850b3620d8b2770a8a6) · [R02~R03 설계와 이전 순서](HISTORY-DESIGN.md)

**결론**　키 하나가 바뀌어도 시작과 확정 때마다 문서를 직렬화한다. 이력의 저장 단위를 줄이려면 먼저 어떤 명령이 무엇을 바꾸는지 알아야 한다. 기존 알림 종류만으로 범위를 정하면 클립 참조, 새 채널, 이웃 탄젠트가 빠진다. 추가로 세 조작에서 실행 취소 후 다른 키가 선택되는 문제를 재현했다. 아래 내용은 수정 전 기록이다.

## 1. 우선 보호할 작업

[기존 교차 이동 검사](../tests/Mt.App.Tests/EditingUxTests.Crossing.cs)와 같은 30fps 모션을 사본에서 연다. 몸 Y의 키를 0f에서 0, 3f에서 −30, 6f에서 +40, 15f에서 0으로 놓는다. 각 행마다 새로 시작한다. 조작 후 그래프에 포커스를 두고 Ctrl+Z를 한 번 누른 뒤 선택을 검사한다. 검증용 사본에서만 Delete를 누른다.

| 경로 | 실행 직후 | Ctrl+Z 직후 실제 선택 | Delete 후 남은 키 |
|---|---|---|---|
| [그래프 붙여넣기](../src/Mt.Graph.Avalonia/GraphEditorView.cs) · 3f를 복사해 5f에 붙임 | 5f | 6f | 0, 3, 15f |
| [선택 키 등간격](../src/Mt.App/MainWindow.MotionTools.cs) · 0, 3, 15f 선택 | 0, 7.5, 15f | 0, 6, 15f | 3f |
| 같은 메뉴의 선택 키 시간 반전 · 0, 3, 15f 선택 | 0, 12, 15f | 0, 6, 15f | 3f |

세 경우 모두 문서의 네 키는 취소 시 복원된다. 선택을 결과 인덱스로 바꾸는 시점이 문서 확정 뒤라서 6f가 이전 선택의 자리를 물려받는다. **수정 후에는 6f가 삭제되면 안 된다.** 취소하면 붙여넣기 전의 3f 또는 변환 전의 0, 3, 15f를 선택하고, 다시 실행하면 표의 실행 직후 선택으로 돌아가야 한다. 수정 전에는 취소 직후 삭제할 키를 다시 선택한다.

Linux x64, .NET 10.0.405, Release, Avalonia Headless에서 임시 검사를 실행했다. 붙여넣기는 그래프의 복사·붙여넣기 메서드, 변환은 도구 모음 메뉴의 Click 이벤트, 취소·삭제는 키 입력으로 실행했다. 세 관찰 실험에서 선택과 삭제 결과를 기록했다. 기존 교차 이동 관련 검사 5건은 통과했다. 임시 검사를 제거한 뒤 이력·키·클립·이모지 관련 Authoring 55건과 선택·시간 슬라이더·입력·복구 관련 App 34건을 선별해 실행했고 89건 모두 통과했다. 전체 제품 테스트 수와 별도로 집계했다. 관찰 실험은 정규 테스트에 포함되지 않는다.

**원인과 범위**　Q03의 [EditWithSelection](../src/Mt.Graph/Graph/KeySelection.cs)은 그래프 이동, 도프 시트 이동·복제·스케일, 시각 입력을 감싼다. 이번 세 경로에는 적용되지 않는다. [도프 시트 붙여넣기](../src/Mt.App/Views/DopeSheetView.cs), [시간 슬라이더](../src/Mt.App/Views/TimeSliderView.cs), [단축키](../src/Mt.App/MainWindow.Shortcuts.cs), 키 삽입·삭제, 버퍼 교환도 이전 시 각각 검사한다. 이 후보들에서 같은 증상이 발생한다고 단정하지 않는다.

## 2. 조사 방법과 경계

- Git이 추적하는 `src/Mt.*`의 C# 137개 파일을 Roslyn으로 분석했다. Graph 25개, Graph.Avalonia 6개, Authoring 54개, App 48개, CLI 4개다. 프로젝트별 전역 using과 Avalonia가 생성한 창 선언도 심볼 해석에 사용했다. 반입한 Core, 테스트, 생성 코드는 137개에서 제외했다.
- `MotionEditor`의 일곱 partial 파일에서 public 메서드 선언 96개를 찾았다. 생성자, 속성, 이벤트, 명시적 인터페이스 구현은 제외했다. 아래 85개 중 76개가 직접 `Mutate` 또는 `Batch`를 부르고 9개는 다른 편집 명령에 위임한다. 85개는 진입점 수다. 하나의 사용자 조작이 여러 명령을 호출할 수 있다.
- 모델 속성 대입, 목록 변경, 채널 설정, 에디터 호출을 수신 타입별로 추적하고 사본·미리보기·실제 문서를 수동으로 구분했다. 동적 호출이나 외부 소비자의 모든 동작을 보장하는 검사는 아니다. 코드에서 호출 여부와 관계없이 공개 진입점은 모두 분류했다.

## 3. 문서 변경 명령 85개

아래 단위는 이전 시 한 조작에서 함께 기록할 대상이다. 최초 구현에서 변경 범위를 안전하게 정할 수 없으면 상위 자산 단위로 보관한다. [기본 편집기](../src/Mt.Authoring/Editing/MotionEditor.cs)와 [그래프 변경 함수](../src/Mt.Graph/Graph/MotionKeyEdits.cs)가 키 명령을 나누어 처리한다.

### 키와 커브 19개

| 진입점 | 함께 보관할 대상 |
|---|---|
| `SetKeys`, `SetKeysMany`, `SetKeyValues` | 정렬·정규화 뒤 달라진 키 구간과 성분 존재 여부. 빈 키 목록은 성분 제거다. |
| `SetTangentMode`, `SetBroken`, `SetTangents` | 양쪽 기울기, 모드, 분리 여부와 다시 계산한 이웃 키 |
| `AddKey`, `UpdateKey`, `RemoveKeys`, `RemoveKeysAt` | 삽입·덮어쓰기·정렬·제거가 일어난 구간과 선택. 마지막 키 제거도 포함한다. |
| `MoveKeys`, `ScaleKeys`, `DuplicateKeys`, `ShiftKeysAfter`, [TransformKeys](../src/Mt.Authoring/Editing/MotionEditor.Transforms.cs) | 축별 이동 전후 구간. 시간 반전은 기울기 방향도 바꾼다. 거부된 충돌은 기록하지 않는다. |
| `KeyComponents`, `KeyPose`, `PasteKeys` | 없던 채널·성분의 생성과 같은 시각의 기존 키. 채널 생성도 현재 알림은 Keys다. |
| `TweenKeys` | 미리보기 시작 전과 최종 키, 확정된 포즈의 축. 그림 채널과 계산 불가 축 제외 |

### 모션·채널 12개와 문서 설정 4개

| 진입점 | 함께 보관할 대상 |
|---|---|
| `AddMotion`, `RemoveMotion`, `DuplicateMotion`, `ImportClips` | 모션 목록 위치, 자산 내용, 교체·추가 구분. 삭제 후 기존 검증기가 알리던 끊어진 참조를 임의로 정리하지 않는다. |
| `RenameMotion` | 이름과 이를 가리키는 모든 클립 블록. 현재 알림은 Metadata다. |
| `SetDuration`, `SetEnd`, `SetPreviewMode` | 해당 속성. 길이 변경 자체는 키를 이동하지 않는다. |
| [Retime](../src/Mt.Authoring/Editing/MotionEditor.Transforms.cs) | 길이와 모든 채널 교체. 현재 알림은 Metadata다. |
| `AddChannel`, `RemoveChannel`, `SplitMotion` | 채널의 원래 순서와 내용, 분리 시 두 모션의 구성과 새 모션의 위치 |
| `SetRigSchemas`, `SetBaseResolution`, [SetBuiltOn](../src/Mt.Authoring/Editing/MotionEditor.Schema.cs) | 파일 참조, 해시, 스키마 지문의 독립 복사본. 첫 저장 시 지문을 넣는 경로도 포함한다. |
| `FollowSchemaRenames` | 대상 리그의 각 모션에서 실제로 바뀐 채널 노드 이름 |

### 씬 12개

| 진입점 | 함께 보관할 대상 |
|---|---|
| `AddSceneObject`, `RemoveSceneObject`, `DuplicateSceneObject` | 씬과 오브젝트 목록의 순서, 대상의 독립 복사본 |
| `RenameSceneObject` | ID와 해당 씬을 쓰는 클립 배역의 Object. 씬 미지정 클립의 활성 씬 해석도 포함한다. |
| `SetObjectPlacement`, `SetObjectLayer`, `SetObjectVisible`, `SetCamera`, `SetObjectStage`, `SetObjectPlace` | 변환, 레이어, 표시, 카메라, 무대와 배치 관련 필드 |
| `SetObjectCharacter`, `SetObjectPortrait` | 인물과 초상 경로. 프로젝트 초상 적용은 두 쓰기가 한 조작이다. |

### [클립 16개](../src/Mt.Authoring/Editing/MotionEditor.Clips.cs)

| 진입점 | 함께 보관할 대상 |
|---|---|
| `AddClip`, `RemoveClip`, `RenameClip`, `SetClipDuration` | 목록 위치, 자산, 이름 또는 길이 |
| `AddClipRole`, `RemoveClipRole`, `BindClipRole` | 배역과 바인딩. 배역 제거 시 종속 트랙 및 블록도 함께 제거된다. |
| `AddClipTrack`, `RemoveClipTrack` | 트랙 위치와 포함된 블록 |
| `AddClipBlock`, `UpdateClipBlock`, `MoveClipBlock`, `RemoveClipBlock` | 출발·도착 트랙과 정확한 목록 위치, 교체 전후 블록. 같은 시각의 상대 순서를 보존한다. |
| `SetClipBlockMode`, `SetClipBlockMuted` | 해당 블록의 모드 또는 저장되는 뮤트 값. 뷰포트 임시 뮤트와 구분한다. |
| `MakeClipBlockUnique` | 새 모션 삽입과 해당 블록의 참조 변경. 현재 복제 준비에도 문서 전체 JSON 왕복이 한 번 더 있다. |

### [이모지 22개](../src/Mt.Authoring/Editing/MotionEditor.Emojis.cs)

| 진입점 | 함께 보관할 대상 |
|---|---|
| `AddEmoji`, `StartEmoji`, `RemoveEmoji`, `RenameEmoji`, `DuplicateEmoji` | 목록 위치와 이모지 전체. 이름 변경에 타임라인 이름이 따라간다. 생성 마법사의 중첩 명령은 한 칸이다. |
| `SetEmojiOffset`, `SetEmojiFixedSide` | 오프셋과 방향 고정 |
| `AddEmojiRig`, `RemoveEmojiRig`, `RenameEmojiRig`, `MoveEmojiRig` | 리그 순서, 제거·이름 변경이 영향을 주는 타임라인 채널 |
| `SetEmojiRigPlace`, `SetEmojiRigUpright`, `SetEmojiRigImages` | 리그 속성과 이미지 목록 순서. 이미지 키가 인덱스를 사용한다. |
| `LayEmojiImageFlips`, `LayEmojiMove` | 생성한 채널과 교체한 구간, 그림 채널의 Step 규칙 |
| `AddEmojiSpan`, `AddEmojiLifeSpan`, `SetEmojiSpan`, `RenameEmojiSpan`, `RemoveEmojiSpan`, `SetEmojiLinks` | 구간·순서와 함께 달라진 In, Hold, Out 연결 |

나머지 11개는 [이력과 문서 교체](../src/Mt.Authoring/Editing/MotionEditor.History.cs)의 `Undo`, `Redo`, `Replace`, `RecordExternal`, `Batch`, `BeginGesture`, `GestureChanged`, `EndGesture`, `CancelGesture`와 조회·계산인 [TimesFor](../src/Mt.Authoring/Editing/MotionEditor.KeyTimes.cs), `NextObjectId`다.

## 4. 여러 변경을 한 조작으로 묶는 자리

편집기 구현 일곱 파일을 제외하고 `Batch` 호출식 25곳을 확인했다. 구체 클래스 호출 23곳과 그래프 인터페이스 호출 2곳이다. 호출식 수는 실행 횟수나 이력 칸 수와 다르다.

| 출발점 | 수 | 조작과 보존할 경계 |
|---|---:|---|
| [채널 박스](../src/Mt.App/MainWindow.ChannelBox.cs) · [아웃라이너](../src/Mt.App/MainWindow.Outliner.cs) | 3 + 3 | 첫 키의 미리보기 모드 변경, 배율 XY와 깊이, 컨트롤러의 여러 축 생성·제거 |
| [클립](../src/Mt.App/MainWindow.Clips.cs) · [프로젝트](../src/Mt.App/MainWindow.Project.cs) · [문서 세션](../src/Mt.App/Services/DocumentSession.cs) | 1 + 1 + 1 | 배역과 트랙, 인물과 초상, 리그와 지문·기준 해상도 |
| [이모지](../src/Mt.App/MainWindow.Emojis.cs) · [수명](../src/Mt.App/MainWindow.Life.cs) · [뷰포트](../src/Mt.App/Views/ViewportView.Emoji.cs) | 3 + 1 + 3 | 구성 변경, 수명 구간과 동작 키, 조작기와 키 확정 |
| [트윈](../src/Mt.App/MainWindow.Tween.cs) · [미확정 포즈](../src/Mt.App/Views/ViewportView.Pending.cs) | 1 + 1 | 트윈 버튼, 포즈와 키를 함께 확정. 슬라이더는 별도 BeginGesture 진입점 한 곳을 사용한다. |
| [선택](../src/Mt.Graph/Graph/KeySelection.cs) · [그래프 핸들](../src/Mt.Graph.Avalonia/GraphEditorView.Pointer.cs) | 1 + 1 | 키와 선택 이동, 여러 탄젠트 핸들 확정 |
| [프리셋](../src/Mt.Authoring/Presets/MotionPresets.cs) · [클립 굽기](../src/Mt.Authoring/Preview/ClipBake.cs) | 1 + 1 | 새 모션과 그 안의 채널·키 전체 |
| [CLI 구성](../src/Mt.Cli/MtCli.Build.cs) · [CLI 생성](../src/Mt.Cli/MtCli.Create.cs) | 2 + 1 | 씬 배치, 블록 구성, 채널과 키 생성. UI 없이 같은 규칙을 사용한다. |

`RecordExternal`을 등록하는 제품 경로는 두 곳이다. 선택은 편집기와 현재 모션이 일치할 때, 미확정 포즈는 편집기와 모션·클립·블록·접두사가 일치할 때 복원한다. 후자는 문서 변경 없이도 한 칸을 만들 수 있다. 선택만 바꾸는 클릭은 이력에 넣지 않는다.

## 5. 문서 소유권과 우회 쓰기

| 조사 위치 | 확인한 동작 | 설계에 미치는 영향 |
|---|---|---|
| [KeyOps.MapValues](../src/Mt.Graph/Graph/KeyOps.cs) · `SplitMotion` | 맵 함수나 분리 조건에 실제 키·채널을 넘기는 시점이 쓰기 기록보다 빠르다. | 읽기 전용 값 또는 복제본으로 계산한다. 사용자 코드를 실행한 후 원본을 캡처하면 늦다. |
| `MotionEditor.Document`, `AddMotion` 등의 반환값, `SetBuiltOn`의 입력 | 가변 객체와 컬렉션을 호출자가 계속 가질 수 있다. | 반환·입력 양쪽의 소유권을 제한한다. 저장된 이력은 원본과 참조를 공유하지 않는다. |
| `RequireScene`, 생성자, `Replace`, CLI | `EnsureDefaultScene`은 씬 생성이나 활성 씬 지정을 할 수 있다. | 생성·로드 때 정규화한다. 편집 중 조회가 문서를 고치지 않게 한다. |
| `StepAlwaysSteppedChannels`와 [역직렬화](../src/Mt.Authoring/Serialization/MotionDocumentJson.cs) | 편집 확정과 트윈 미리보기에서 모든 모션을 순회한다. 복원 시 문서 정규화와 탄젠트 재계산도 일어난다. | 변경 축을 기록한 뒤 그 축의 최종 상태를 캡처한다. 파일 입력의 정규화와 이력 재생을 분리한다. |
| [그래프 미리보기](../src/Mt.Graph.Avalonia/GraphEditorView.Preview.cs), [블록 검사기](../src/Mt.App/MainWindow.Clips.cs), [비교 창](../src/Mt.App/Views/MotionComparison.cs) | 그래프는 복제 키, 검사기는 Clone한 블록, 비교 창은 복제 모션과 별도 편집기의 씬을 바꾼다. | 이 대입들은 현재 저작본을 우회하는 쓰기로 집계하지 않는다. |
| [저장과 복구](../src/Mt.App/Services/DocumentSession.Storage.cs) · `DocumentSession.SetPortrait` | 저장 전에 제스처 확정과 최초 지문 기록이 가능하다. 초상 변경은 상위 묶음에서 앱 자산 갱신을 일으킬 수 있다. | 모델 변경은 기록하고 파일 작업은 이력 밖에 둔다. 자산 갱신은 확정 후 한 번으로 모은다. |

### 공개 API의 경계 실험

제품에서 이런 인자를 넘긴다는 보고가 아니다. 별도 .NET 콘솔에서 실제 Release 어셈블리를 호출해 오용 시 방어 범위를 확인했다.

1. 저장 상태인 편집기에서 `SetKeyValues`에 키의 V를 444로 바꾼 뒤 예외를 던지는 함수를 넘겼다. 원래 값 −2.6470351이 444로 남았고 Revision과 StateId는 0, CanUndo는 거짓이었다. 현재 [값 입력창](../src/Mt.App/MainWindow.axaml.cs)은 V를 읽기만 한다.
2. `AddMotion`으로 1초 모션을 추가하고 반환된 객체에 직접 7초를 대입했다. Revision은 1에 머물렀고 실행 취소 후 다시 실행하면 1초로 돌아왔다. 화면에 보이는 상태와 마지막 확정본이 달라질 수 있다.

## 6. 저장 방식 비교

[기존 12,000키 부하 조건](QA-ANIMATOR.md)을 변형했다. 위치 Y축 1,000키에서 인덱스 500의 값만 1부터 200까지 바꿨다. 시각은 `i / 30f`, 초기값은 `20 * sin(i * 0.05f)`, 모드는 Flat이다. `SetKeys`에 수정한 축 전체를 넘겼다. 12개 모션은 각각 Y축 하나, 단일 대형 모션은 노드 4개에 각각 XYZ를 채웠다.

| 구성 | 기존 이력의 JSON 합계 | 각 항목에 Deflate Fastest 적용 | 변경 구간 데이터 계산값 |
|---|---:|---:|---:|
| 1모션 × 1,000키 | 17,954,299 B | 2,901,640 B | 12,000 B |
| 12모션 × 1,000키 | 214,894,499 B | 34,159,335 B | 12,000 B |
| 1모션 × 12,000키 | 214,578,299 B | 33,900,510 B | 12,000 B |

- 기존 이력은 `_undo`에 남은 200개 바이트 배열의 길이를 합산했다. 압축은 이 배열을 각각 별도로 압축한 결과다. 압축 전 문서 직렬화와 복원 비용은 그대로 남는다.
- 별도 실험에서 변경 전후 축의 공통 앞·뒤 구간을 제외했다. 키 값 구조체는 T, V, 양쪽 기울기, 모드, Broken을 담아 24바이트였다. 한 칸당 시작점과 전후 개수 12바이트에 키 2개 48바이트를 더했다. 구간을 역순·정순으로 각각 200회 적용해 시작과 끝의 여섯 필드가 일치했다.
- **12,000바이트는 단일 키 사례의 데이터 크기다.** 배열·객체 헤더, 소유자 주소, 선택, 포즈, 스택, 임시 할당은 제외했다. 실제 제품의 힙 절감이나 성능 개선 수치로 사용할 수 없다. 멀리 떨어진 키를 편집하면 중간 구간도 포함된다.
- 앞선 동일 조건의 UI 제외 측정에서 1,000키와 12×1,000키의 편집 중앙값은 각각 2.23ms와 24.93ms였다. 기본 이력의 문서 크기 의존성을 보여 준다. 새 구현의 속도는 R04 이후 측정한다.
