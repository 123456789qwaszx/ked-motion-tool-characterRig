# Ked.Presentation.Core — 복사 반입본 (정본은 ked-presentation-runtime)

`ked-presentation-runtime` 저장소 `Assets/Ked.Presentation/Core/`의 복사본이다.
**정본은 언제나 저쪽이고, 흐름은 한 방향이다: 런타임 → 이 사본.**
패키지화는 하지 않는다(소유자 결정). 아래 절차가 반복 가능한 대체물이다.

| 항목 | 값 |
|---|---|
| 원본 | `ked-presentation-runtime` `dev` @ `a8063598` ([전체 커밋](https://github.com/123456789qwaszx/ked-presentation-runtime/commit/a80635984acfaa8cf21388cf1c78cfe771196aa8)) |
| 반입일 | 2026-12-16 |
| 반입 범위 | 기존 코어 소스와 문서 64개, 내장 덤프 5개를 원본 Git blob으로 대조했다. 삭제된 `PlacementTargetLedger`, `SizeToken`과 장부 검사를 제거했다. 순수 테스트 30개 파일을 유지한다. Unity 의존 코드에서 분리해 둔 `EmojiPlaybackTests`는 기존 사본을 유지했다. |
| 호환성 | 씬 저작 파일의 레이어 이름은 `SceneLayers.DepthOf`에서 0·10·14·16·20으로 변환한다. Story Tools의 숫자 깊이는 그대로 넘긴다. 기본 깊이 14에서 배율 1, Y 0이다. 사용자 덤프와 이전 깊이 견본은 각각 자체 앵커로 읽는다. |

## 이전 반입 기록

| 항목 | 값 |
|---|---|
| 이전 원본 | `ked-presentation-runtime` `dev` @ `7847bf63`(2026-12-03 — 런타임 `dev`의 판. 코어에서 바뀐 것은 컷인 셋뿐이다: `cutin_panel` — 열린 컷인의 판 그림만 바꾼다(`StageReducer.CutIn.cs` · `StageReducer.cs` · `State/CutInState.cs`). 그 앞 `refactor/overlay-screens` @ `8c89b42c`(2026-12-03 — 덮는 화면: 닫으면 그 화면의 슬롯을 걷는다 `StageState.RemoveSlot` · `insert_open` · `insert_close`. 바뀐 파일 4 · 시험 사본 `StageReducerTests`. 그 앞 `feat/depth-rig-tool` `d9f05b89`)(2026-12-02 — 슬롯의 깊이: 깊이의 데이터는 앵커의 목록, 옛 층 눈금 걷음. 아래 「2026-12-02 반입」. **전체 동기화**다). 그 앞 `da4e591d` — 명세 표 · 줄 읽기를 런타임에서 걷은 판(2026-11-29 — 그 둘은 ked-story-tools `src/St.Spec`의 것이 됐다. 이 툴은 쓰지 않았다). 그 사이의 `motion`의 길이 배율 · 세기 배율 · `flip`(`27228323` — `Motion/MotionPlay.cs`, `MotionMath`에 겹쳐 적은 함수 넷)도 함께 들어왔다. **전체 동기화**다. 그 앞 `ddee266e`(이동의 축) |
| 반입일 | 2026-12-04. 그 앞 2026-12-03 · 2026-12-02 · 2026-11-29. 더 앞의 전체 동기화는 2026-11-23 `ddee266e`(`docs/PLAN-move-axes.md` S2) · 2026-11-22 `b56a2ebc`(리그의 계층 — `docs/PLAN-rig-layers.md` S3) |
| 뜬 방법 | 작업 트리가 아니라 **커밋**에서 — `git archive ddee266e Assets/Ked.Presentation/Core Assets/Ked.Presentation/Tests/EditMode ExportedTuning`. 저쪽 커밋의 파일은 LF다(작업 트리는 CRLF) |
| 범위 | `Ease/`·`Emoji/`·`Motion/`·`Primitives/`·`Reduce/`·`State/`·`Tokens/`·`Transforms/`·`Tuning/` 소스와 `Documentation~/`(`Read/` · `Spec/`은 2026-11-29부터 저쪽에 없다 — 아래 문장의 그 둘 이야기는 지난 것이다). `Read/`(줄 읽기) · `Spec/`(커맨드 명세 표)는 이 툴이 쓰지 않지만 코어의 일부라 함께 둔다(추출기가 명세 표를 부른다) |
| 제외 | `Tests/`·`*.meta`·`*.asmdef` |
| 테스트 | 순수 테스트 31개 파일을(2026-12-02 — `EpisodeScriptReaderTests`와 시험의 견본 곡선 `FiveLayerSamples`가 들어왔다. `DepthAnchorCurveTests` · `EaseFunctionsGoldenTests`는 유니티를 쓰고 `RollbackHistoryTests` · `RigDrawOrderTests`는 런타임의 형식을 써서 들이지 않는다. 2026-11-29 — 명세 표 · 줄 읽기의 시험 셋이 빠지고 `MotionPlayTokenTests`가 들어왔다) **그대로**(이름공간도 저쪽 것) `tests/Ked.Presentation.Core.Tests/EditMode/`로. `EmojiPlaybackTests.cs`만 다르다 — 저쪽 파일은 유니티를 쓰므로, 유니티를 쓰지 않는 절(형식의 규칙 · 그 프레임의 모습 · 재생의 단계 · 좌우의 둘 · fps 30)만 떼어 둔 이쪽 판을 지킨다(`0faca847` 뒤로 저쪽에서 바뀐 것은 유니티 절의 노드 이름 한 줄뿐이다). `StageCommandSpecTableParserTests`는 들이지 않는다 — using 없이 런타임의 `StageCommandParser` · `ScreenCoverPresetDBSO`를 쓰고 파서 표의 원문(`Stage/Grammar/`)을 읽는다. `YarnLineReaderTests`의 하나(예제 대본과 추출기의 대조)는 저쪽의 `Assets/Dialogue`가 없어 Ignore된다 |
| 덤프 | `Mt.Authoring/Defaults/ExportedTuning/`의 `rig-schemas.json` · `export-report.json` · `base-resolution.json` · `presets/depth.json` · `presets/focus-tuning.json`과 시험 픽스처 `tests/Mt.Authoring.Tests/Fixtures/rig-schemas.json`은 같은 커밋의 `ExportedTuning/`에서(익스포트 2026-12-03 — `rig-schemas.json`에 screenEffect의 노드 `Bars_Graphic`(화면의 띠)이 들었다). 저쪽이 함께 내는 나머지(`command-specs.json` · `portrait-dimensions.json` …)는 들이지 않는다 — 이 툴은 대본 · 커맨드를 모른다. 픽스처의 `presets/depth.json` · `focus.json`은 손으로 줄인 것이다(앵커의 값은 같다 — 소수 자리만 줄였다) |
| 견본 | 시험 픽스처 `runtime-emojis.json`(이모지 견본 셋)과 `stage-parity/`(무대 등가 견본)는 **이쪽이 원본**이다 — 런타임이 사본을 받는다(`docs/MAINTENANCE.md` §4.7) |
| 이쪽 살림 | `Ked.Presentation.Core.csproj`·`vendoring.md` (동기화 때 유지) |

선반영은 없다.

**2026-12-04 반입(`8c89b42c` → `7847bf63`)**: 릴리스 앞에 사본을 런타임 `dev`의 판에 맞췄다(앞의 원본은 가지의 커밋이었다). 바뀐 파일 3(컷인 — `cutin_panel`)과 덤프 둘(`rig-schemas.json` · `export-report.json`) · 시험 픽스처 `rig-schemas.json`. 소비자가 따를 것은 없다 — 이 툴은 컷인 · 화면의 띠를 다루지 않는다. 그 사이 새 시험(`CutInTests` · `ScreenBarsTests` · `StageAspectFitTests` · `DialogueBoxFrameTests` · `EmojiLocatorTests`는 유니티를, `DialogueSurfaceStateStackTests` · `MessengerRunTests`는 using 없이 런타임의 `Playback` 형식을 써서) 들이지 않는다.

**2026-12-02 반입(`da4e591d` → `d9f05b89`)**: 런타임의 슬롯의 깊이(저쪽 `docs/PLAN_slot-depth.md`)와 그 사이의 일(DOTween 걷기 — `Ease/` 주석 · 에피소드 대본 읽기 `Script/` · 되감기)이 함께 들어왔다. 바뀐 파일 18 · 새 파일 4(`Ease/AnchorCurve.cs` · `Script/` 셋) · 걷힌 파일 1(`Tuning/StageLayerLabels.cs` — 층의 d 눈금). 소비자가 따라간 것은 하나다 — **`depth.json`이 앵커의 목록이 됐다**(`DepthTuningFileDto.MonoBehaviour`가 곧 `DepthLevelTuningDto { anchors }` — 프리셋 다섯과 `level` 커브가 걷혔다): `Mt.Authoring/Rig/DepthTuningFile.cs`가 앵커를 읽고, 내장 덤프(`Defaults/ExportedTuning/presets/depth.json`)와 시험 픽스처를 새 꼴로 바꿨다. 깊이의 값은 앵커 자리(0 · 10 · 14 · 16 · 20)에서 전과 같고, 사이와 20 너머는 `AnchorCurve`(단조 3차 · 끝 기울기 연장)가 잇는다 — 옛 커브와 조금 다를 수 있다. 구문은 저쪽에서 확인했다 — **전체 빌드 · 시험은 소유자 확인**.

앞선 부분 반입(이모지 11-11 · 30fps 11-18)은 11-22의 전체 동기화에 들어 있다.

**소비자가 아직 따라가지 않은 것.** 런타임은 2026-11-09에 초상을 원본 픽셀 크기로 그리게 바꿨다(`NodeTargets.SourcePixelsSizing` — 그림 크기와 배역 앵커의 배율이 든다).
이 툴의 미리보기(`Mt.Authoring/Preview/PortraitLayout.cs`)는 높이 맞춤 그대로다 — 사본에는 그 식이 없어 소비자 쪽에 한 줄로 남아 있다. 따로 정할 일이다(`docs/PLAN-rig-layers.md` §6).

## 동기화 절차

0. **뜨기** — 런타임의 작업 트리가 아니라 정한 커밋에서 뜬다(`git archive <커밋> …`). 작업 트리에는 다른 가지의 일이 섞여 있을 수 있고 줄바꿈도 CRLF다.
1. **감사** — `diff -r`로 세 갈래를 가른다: ⓐ 저쪽에만 있는 파일(가져온다) ⓑ 내용이 다른
   파일(저쪽 본으로 교체) ⓒ 이쪽에만 있는 코드 멤버 — 그건 과거 로컬 수정이다. 목록으로
   남기고 저쪽 반영을 소유자에게 물은 뒤 처리한다.
2. **이식** — 저쪽 트리에서 `Tests/`·`*.meta`·`*.asmdef` 제외 전부 복사. 테스트는
   `Tests/EditMode/*.cs` 중 순수한 것만 `tests/Ked.Presentation.Core.Tests/EditMode/`로.
   기준: `UnityEngine`·`UnityEditor`·`DG.`·`Ked.Presentation.Runtime/Editor/Stage/Playback`·
   `Ked.CommandExecutor`·`Newtonsoft`·`LogAssert`를 참조하면 제외. using 없이 런타임의 형식을 쓰는
   파일도 있다(2026-11-22: `CastRegistrySlotOnlyTests` · `CharacterRigRegistryOutsideFoldTests`, 2026-11-23: `StageCommandSpecTableParserTests`) — 빌드가 알려 준다.
3. **보수** — 소비자(`Mt.Authoring`·`Mt.App`)의 컴파일·의미 적응은 **소비자 쪽에서** 고친다.
   이 사본의 파일을 고쳐 맞추지 않는다 — 사본을 고치는 순간 다음 동기화가 그 수정을
   조용히 지운다.
4. **고정** — 전체 빌드 + 전체 테스트. 이 표의 원본 커밋·반입일을 갱신한다. 저장소 뿌리 `release.json`의 `pins`와 `BuiltinTuning.Source`도 같은 커밋으로 — `ReleaseManifestTests`가 이 표와 견준다.

## 검증

```
diff -r --exclude=Tests --exclude='*.meta' --exclude='*.asmdef' \
        --exclude=Ked.Presentation.Core.csproj --exclude=vendoring.md \
        <ked-presentation-runtime의 그 커밋>/Assets/Ked.Presentation/Core src/Ked.Presentation.Core
```

차이 0줄이 동기화 완료다.

## 유니티 호환 안전핀

csproj가 원본 asmdef의 `noEngineReferences: true`와 유니티 C# 수준(LangVersion 9,
netstandard2.1)을 컴파일러 제약으로 유지한다.
