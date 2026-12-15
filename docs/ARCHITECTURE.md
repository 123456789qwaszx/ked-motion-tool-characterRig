# CharacterRig 편집기 구조

키 하나를 옮겼을 때 문서와 화면이 어떻게 바뀌는지, 실행 취소와 저장은 어떤 상태를 다루는지 설명한다. 파일별 위치와 테스트 명령은 [유지보수 안내](MAINTENANCE.md)에 있다.

실행 취소를 변경하기 전에 [R01 편집 경로 조사](HISTORY-AUDIT.md)와 [R02~R03 설계 결정](HISTORY-DESIGN.md)을 확인한다. 아래 설명은 현재 구현 기준이다.

## 1. 프로젝트 참조

화살표는 각 `.csproj`에서 직접 참조하는 프로젝트를 가리킨다.

```mermaid
flowchart TD
    App[Mt.App] --> UI[Mt.Graph.Avalonia]
    App --> Authoring[Mt.Authoring]
    Cli[Mt.Cli] --> Authoring
    UI --> Graph[Mt.Graph]
    Authoring --> Graph
    Authoring --> Core[Ked.Presentation.Core]
    Graph --> Core
```

- **Mt.Graph**에는 모션·곡선·키 모델과 선택, 스냅, 키 계산이 있다. 네임스페이스가 `Mt.Authoring.Model`이어도 [MotionAsset.cs](../src/Mt.Graph/Model/MotionAsset.cs)는 이 프로젝트에서 빌드한다.
- **Mt.Graph.Avalonia**는 호스트의 편집기를 [IGraphEditor](../src/Mt.Graph/Graph/IGraphEditor.cs)로 받는다. Story Tools도 두 그래프 프로젝트를 복사해 사용한다. 공개 API를 고칠 때는 그쪽 구현과 호출부도 확인한다.
- **Mt.Authoring**은 문서와 편집 이력, 리그, 포즈 평가, 검증, 파일 출력을 맡는다. 창과 CLI가 공통으로 지킬 규칙은 여기에 둔다. **Mt.App**은 Avalonia 입력과 표시, 문서 세션을 맡고 **Mt.Cli**는 명령줄 인자를 해석한다.
- **Ked.Presentation.Core**는 런타임에서 가져온 사본이다. 원본 경로와 반입 절차는 [vendoring.md](../src/Ked.Presentation.Core/vendoring.md)에 있다.

## 2. 키를 옮기고 놓을 때

아래는 그래프에서 기존 키를 다른 시각으로 옮겨 확정하는 경우다. 선택만 바뀌거나 조작을 취소할 때는 문서 편집을 요청하지 않는다.

```mermaid
sequenceDiagram
    participant G as GraphEditorView
    participant E as MotionEditor
    participant S as DocumentSession
    participant W as MainWindow
    G->>G: 드래그 중 복사한 키로 미리보기
    G->>E: 놓을 때 KeyBatch 안에서 SetKeysMany
    G->>G: 결과 시각으로 키 다시 선택
    G->>E: 선택이 달라지면 RecordExternal
    E->>E: KeyBatch 확정 및 이력 한 칸 추가
    E->>S: Changed
    S->>W: EditorChanged
    W->>W: 제목과 검사기 및 문제 목록 갱신
    E->>G: GraphChanged
    G->>G: 곡선 다시 읽기 및 선택 정리
    G->>W: CurvesChanged
    W->>W: 활성 곡선과 채널 박스 갱신
```

[포인터 처리](../src/Mt.Graph.Avalonia/GraphEditorView.Pointer.cs)에서 시작해 [편집 이력](../src/Mt.Authoring/Editing/MotionEditor.History.cs)의 `Notify`까지 따라간다. `Changed`가 끝난 뒤 `GraphChanged`가 온다. 이 순서는 `Notify`가 보장한다. 같은 이벤트를 듣는 개별 뷰의 등록 순서에 의존하지 않는다.

- **화면 갱신** — 모션 또는 클립 안에서 키만 바꾸면 `MainWindow.OnEditorChanged`가 목록과 씬 계층을 다시 만들지 않는다. 이모지 키를 바꾸면 수명 표시까지 갱신한다. 채널 박스와 트윈 안내는 그래프가 새 곡선과 선택을 읽은 뒤 갱신한다.
- **선택 복원** — 키 순서가 바뀔 수 있으므로 `KeySelection.SetByTime`에 곡선과 결과 시각을 넘긴다. `KeyOps.IndexAt`은 정렬된 키에서 허용 오차 안의 첫 항목을 찾는다. 드래그 중 순서가 바뀐 임시 목록에는 적용하지 않는다. 그래프 드래그, 도프 시트 이동·복제·스케일, 시각 입력은 [KeySelection.EditWithSelection](../src/Mt.Graph/Graph/KeySelection.cs)에서 편집과 재선택을 묶는다. `IGraphEditorWithHistory`를 제공하는 호스트에서만 선택 변경을 이력에 붙인다. 기존 `IGraphEditor` 구현은 이전처럼 편집과 재선택만 실행한다.
- **잠금과 삭제** — 그래프에서 편집할 수 없는 곡선과 키를 걸러낸 뒤 [MainWindow.Selection.cs](../src/Mt.App/MainWindow.Selection.cs)가 도프 시트와 뷰포트에 활성 곡선을 전달한다.

## 3. 실행 취소와 문서 교체

[공통 이력](../src/Mt.Authoring/Editing/MotionEditor.History.cs)은 키 구간, 자산, 문서 스냅샷과 외부 상태를 한 스택에서 처리한다. [변경 기록](../src/Mt.Authoring/Editing/MotionEditor.Changes.cs)의 `Apply`는 반대 방향에서 적용할 기록을 반환한다. 현재 `StateId`와 대상이 일치하고 문서와 외부 상태 복원이 성공한 뒤에만 스택을 이동한다. 한도는 200칸이다.

모션·이모지 타임라인·씬·클립과 하위 오브젝트·블록의 식별자는 편집기 안에서만 유효하다. 전체 복원 시 `AllMotions`, 씬, 클립, 씬 오브젝트, 클립 블록 순서로 식별자를 다시 연결한다. 동일한 내용으로 객체만 교체한 묶음은 시작 시점의 식별자를 유지한다. 문서 일부를 변경한 뒤에는 이전 문서의 캐시를 비운다. 이후 전체 복원이 필요하면 그때의 문서로 반대쪽 기록을 만든다.

| 작업 | 이력과 화면에서 확인할 점 |
|---|---|
| 단독 길이 변경 | `SetDuration`은 모션과 전후 길이만 기록한다. 같은 값이면 이력과 저장 표시를 유지한다. |
| 기존 채널의 단독 축 변경 | `SetKeys`, 단일 항목 `SetKeysMany`, `UpdateKey`는 [키 구간](../src/Mt.Authoring/Editing/MotionEditor.CurveChange.cs)만 기록한다. 정렬과 이웃 탄젠트 계산을 끝낸 뒤 같은 앞뒤 구간을 제외한다. 복원할 때 채널의 유일성, 축 존재 여부, 키 수와 교체할 구간을 검사한다. |
| 붙여넣기·등간격·시간 반전 | `KeySelection.EditAndSelect`가 원래 선택과 결과 선택을 바깥 묶음 안에서 기록한다. 선택만 바뀐 경우 다시 실행 분기를 보존한다. |
| 키 명령 여러 개 | `IGraphEditor.Batch`와 뷰포트·채널 박스가 [KeyBatch](../src/Mt.Authoring/Editing/MotionEditor.KeyEdit.cs)를 사용한다. 바뀐 축·신규 채널·첫 키의 재생 기준을 한 칸에 담는다. 외부 상태만 변하면 문서 저장 표시는 유지한다. |
| 구조 변경과 키 편집을 한 번에 실행 | [AssetBatch](../src/Mt.Authoring/Editing/MotionEditor.AssetEdit.cs)는 편집기 명령만 받는다. 예를 들어 모션 생성과 키 입력을 묶으면 새 모션 하나를 기록한다. 이름 변경은 영향을 받은 클립도 같이 기록한다. |
| 모델에 직접 쓰는 임의 작업 | 앱에서는 편집기 명령으로 분리한다. 전체 문서 비교는 검사 전용 내부 경로로 제한한다. |
| 트윈 슬라이더 | `BeginKeyGesture`로 시작하고 `GestureChanged`로 중간값을 알린다. `EndGesture`에서 한 번 확정한다. `CancelGesture`는 시작할 때의 문서와 외부 상태를 복원한다. |
| 키 없는 포즈 | [ViewportView.Pending.cs](../src/Mt.App/Views/ViewportView.Pending.cs)가 독립적인 축·노드 값과 대상 식별자를 기록한다. 포즈만 바뀐 칸은 문서 스냅샷이 없으며 저장 상태도 바꾸지 않는다. |
| 문서 편집 실행 취소·다시 실행 | `Replay`가 문서와 포즈, 해당 편집에 묶인 키 선택을 복원하고 키 편집이면 바뀐 축을, 그 외에는 `Structure`를 알린다. 기존 자산 객체를 계속 쓰면 편집 대상이 어긋난다. 현재 `Editor.Document`에서 이름과 축으로 다시 찾는다. |
| 다른 파일 열기 | [DocumentSession.Replace](../src/Mt.App/Services/DocumentSession.cs)가 이전 편집기의 구독을 해제하고 새 편집기로 바꾼 뒤 `DocumentReplaced`를 보낸다. 창은 새 편집기에 뷰를 연결한다. |

**키 이력 구현 규칙**　축을 처음 쓰기 전에 `TrackCurve`로 등록한다. 붙여넣기는 대상 재배치가 끝난 뒤, 채널을 추가하기 직전에 등록한다. 키만 놓는 동안은 채널을 목록 끝에 추가할 수 있다. 취소하면 바뀐 축부터 복원한 뒤 새 채널을 뒤에서부터 제거한다. 재실행은 정확히 역순이다. 기존 채널 삭제가 섞이면 처음부터 `AssetBatch`를 사용한다. 중첩 호출에서 바깥 작업의 기록 범위를 넓힐 수 없다. 복원 중 한 축이 실패하면 `ChangeGroup`이 직전까지 적용한 변경을 역순으로 복구한다.

**자산 이력 구현 규칙**　쓰기 전에 `Mutate` 또는 `TrackAsset`으로 변경할 자산을 등록한다. 참조가 바뀌는 클립과 새로 추가할 항목도 등록한다. [목록 이력](../src/Mt.Authoring/Editing/MotionEditor.AssetList.cs)은 편집 중 원래 순서만 얕게 복사한다. 이력에는 등록한 항목의 위치, 식별자와 독립적인 전후 값만 남긴다. 복원할 때 목록 크기와 교체 대상부터 확인하고, 새 값을 모두 준비한 뒤 뒤에서부터 제거하고 앞에서부터 삽입한다. 단독 채널 편집은 부모 모션과 채널 위치로 대상을 찾는다. 새 명령은 [명령 비교 검사](../tests/Mt.Authoring.Tests/AssetHistoryTests.cs)에도 넣는다.

**화면 상태**　`HistoryBinding`은 화면이 소유한다. 편집기는 주소별로 약한 참조를 유지하고, 이력에는 주소와 전후 값을 보관한다. 다른 문서 세대·모션·블록에 이전 선택을 적용하지 않는다. 포즈에는 배우의 식별자와 노드 접두사도 검사한다. 화면이 사라지면 해당 값 복원만 건너뛴다.

**갱신 범위**　[변경 기록 분석](../src/Mt.Authoring/Editing/MotionEditor.Invalidation.cs)으로 모션별 내용과 시각 버전을 분리한다. 키 값만 바꾸면 시각 배열을 재사용한다. 변경 범위가 불명확한 경우와 설정 변경은 전체 갱신한다. 제스처·복원 중에는 확정본 캐시의 재사용을 제한한다.

**저장 여부**는 `DocumentSession.IsDirty`가 판정한다. `StateId`는 실행 취소로 저장 시점에 돌아오면 같은 값이 된다. 진행 중인 제스처에 변경이 있으면 `HasGestureChanges`도 확인한다. **캐시 갱신**에는 `Revision`을 쓴다. 문서를 실행 취소해도 이 번호는 증가한다. 제스처 취소로 같은 번호에 다른 문서 객체가 올 수 있다.

## 4. 재생 시각과 포즈

재생 헤드가 어긋나면 [MainWindow.TimeSync.cs](../src/Mt.App/MainWindow.TimeSync.cs)에서 이동을 요청한 쪽을 먼저 찾는다. 그래프·도프 시트의 요청은 뷰포트를 움직인다. 뷰포트가 보낸 알림은 현재 시각을 읽어 패널에 표시한다. 가로 눈금과 확대율은 [MainWindow.TimeAxes.cs](../src/Mt.App/MainWindow.TimeAxes.cs)에서 따로 맞춘다.

예를 들어 0.1초에 시작하는 0.5초 모션을 두 번 반복하면 무대 0.8초는 두 번째 회차의 0.2초다. 정확히 0.6초에서는 첫 회차의 끝 키인 0.5초를 편집한다. 키 명령과 포즈 평가 모두 [뷰포트 시계](../src/Mt.App/Views/ViewportView.Playback.cs)의 현재 회차를 사용한다.

| 보이는 증상 | 먼저 확인할 상태 |
|---|---|
| 이동한 키의 잔상이나 눈금이 남는다 | [MotionEditor.KeyTimes.cs](../src/Mt.Authoring/Editing/MotionEditor.KeyTimes.cs)의 `TimesFor`는 모션 객체와 `Revision`을 비교한다. 전체 시각과 선택 축 시각을 따로 저장하고, 축 집합이 바뀌면 선택 축 시각을 다시 구한다. |
| 키를 고쳤는데 포즈가 그대로다 | [MotionPreviewCache.cs](../src/Mt.Authoring/Preview/MotionPreviewCache.cs)는 모션과 이모지 변환 결과를 보관한다. 문서 객체나 `Revision`이 바뀌면 기본 변환을 비운다. 탄젠트 미리보기 교체 시 `SetPreview`가 임시 변환을 비운다. |
| 트윈을 끌거나 복원할 때만 값이 어긋난다 | 두 캐시는 편집·복원 중에 확정본의 값을 재사용하지 않는다. `IsEditing`과 `IsRestoring`을 확인한다. |
| 키를 놓기 전과 잔상의 자세가 다르다 | [ViewportView.Pose.cs](../src/Mt.App/Views/ViewportView.Pose.cs)의 `CurrentPose`는 들고 있는 포즈나 미확정 축을 반영한다. 잔상과 궤적은 `PoseAt`으로 해당 시각의 씬을 평가한다. |

## 5. 열기와 저장의 경계

1. **창 열기** — [Program.cs](../src/Mt.App/Program.cs)가 같은 저작본을 연 창에 모션과 미리보기 조건을 전달한다. 전달되지 않으면 [App.axaml.cs](../src/Mt.App/App.axaml.cs)가 첫 위치 인자와 `--motion=`, `--project=`, `--preview=`를 읽어 창을 연다. Story Tools에서 받은 [MotionCue](../src/Mt.App/Services/MotionCue.cs)는 임시 재생 조건이다.
2. **저작본 저장** — [DocumentSession.Storage.cs](../src/Mt.App/Services/DocumentSession.Storage.cs)가 같은 경로의 원본 변경 여부를 검사하고 제스처를 확정한다. `AtomicFile`로 저작본을 교체한 뒤 저장한 `StateId`를 기록한다. 자동 저장은 복구본만 쓰며 제스처 중에는 건너뛴다.
3. **복구 안내** — 문서를 편집하거나 키 없는 포즈를 만들면 안내를 닫는다. 세션은 안내 때의 문서 `Revision`과 자동 저장본의 내용 지문을 기록한다. 복구·삭제 요청은 한 번만 소비한다. 원본이 있는 문서는 원본 경로, 첫 저장 전에는 복구본 경로를 기준으로 자동 저장과 같은 뮤텍스를 잡고 내용을 확인한다. 파일이 바뀌면 사용자가 다시 선택해야 한다. 복구할 때는 검사한 JSON을 그대로 읽는다.
4. **게임 파일 반영** — 저작본 옆 `<이름>.game.json`에 지정된 파일은 [GameDelivery.cs](../src/Mt.Authoring/Delivery/GameDelivery.cs)가 처리한다. 저작본이 저장돼도 대상 미지정, 검증 실패, 외부 변경 등으로 게임 파일이 갱신되지 않을 수 있다. `LastDelivery`와 `DeliveryError`, [상태 표시](../src/Mt.App/MainWindow.Project.cs)를 확인한다.
