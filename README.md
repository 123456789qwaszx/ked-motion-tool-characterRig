# ked-motion-tool-characterRig

**캐릭터 모션과 이모지**를 만드는 저작 도구(.NET 10 + Avalonia 12). 유니티 런타임(`ked-presentation-runtime`)이
정한 리그 위에서 마야식 그래프로 움직임을 만들고, 런타임이 읽는 파일로 내보낸다.

| 만드는 것 | 내보내는 파일 |
|---|---|
| 캐릭터 모션 — 초상을 리그의 컨트롤러로 움직인다(끄덕 · 숙임 · 깡충 …) | `motions.json` (`motions/2`) |
| 이모지 — 그림 여럿 + 자기 타임라인, 등장 · 머묾 · 퇴장 | `emojis.json` (`emojis/2`) |
| 연출 클립 — 모션 여럿을 한 캐릭터(또는 여러 캐릭터)에 겹쳐 보고, 구워서 모션 하나로 | (굽기 → `motions.json`) |

- **구조는 유니티가 정한다.** 리그 · 노드 · 컨트롤러 표는 런타임의 덤프(`ExportedTuning/rig-schemas.json`)에서 온다. 툴은 그 위에서 움직임만 만든다.
- **미리보기**는 런타임과 같은 코어(`Ked.Presentation.Core`)로 포즈를 계산한다. 초상 크기 처리 차이는 [인수인계](docs/HANDOFF.md)에 정리했다.
- 툴은 대본(Yarn) · 커맨드를 모른다. 카메라를 움직이는 일 · 컷 · 화면 전환은 형제 저장소의 일이다(`ked-motion-tool-extend` · `ked-motion-tool-screenTransition`).

## 처음 열기

[Releases](https://github.com/123456789qwaszx/ked-motion-tool-characterRig/releases)에서 `…-win-x64.zip`을 받아 `Mt.App.exe`를 연다(.NET을 따로 깔지 않아도 된다). 소스에서 돌릴 때는:

```
dotnet run --project src/Mt.App/Mt.App.csproj
```

1. 툴바 맨 앞에서 **모션 · 클립 · 이모지** 가운데 할 일을 고른다.
2. 예시를 연다. **파일 → 열기…** → `examples/emoji/emoji-examples.motion-authoring.json`(이모지 견본 셋).
3. 캐릭터 모션은 왼쪽 **프리셋 추가**로 시작해 보거나, 런타임의 `motions.json`을 **파일 → motions.json 가져오기…**로 읽는다.
4. **저장**으로 저작본(`*.motion-authoring.json`)을 남긴다. **게임 파일 자리…**를 설정했다면 저장 후 게임 파일 반영 상태를 확인한다. 별도 파일은 **내보내기**로 만든다. 검증 오류가 있으면 게임 파일 반영이 막힐 수 있다.

[세 작업 화면과 Story Tools 연결 방법](docs/USER-GUIDE.md#2-화면)

리그 덤프를 따로 싣지 않으면 내장본을 쓴다. 조작은 마야를 따른다 — **F1**이 단축키 표다.

## 명령줄 `mt` — 창 없이(AI · 스크립트 · CI)

```
./mt info     a.motion-authoring.json
./mt validate a.motion-authoring.json
./mt export   a.motion-authoring.json motions.json
./mt emojis   a.motion-authoring.json emojis.json
./mt pose     a.motion-authoring.json --motion nod --time 0.3
./mt pose     a.motion-authoring.json --emoji star --time 1.2 --off 1.0
./mt bake     a.motion-authoring.json --clip greet --object s1 --name greet_s1
```

만드는 명령도 있다 — 파일을 손으로 쓰지 않고 문서를 짓는다:

```
./mt new        a.motion-authoring.json
./mt add-motion a.motion-authoring.json --preset nod
./mt key        a.motion-authoring.json --motion nod --controller body --axis y --time 0.25 --value -30
./mt add-emoji  a.motion-authoring.json --name spark --images art/star.png --life stay --in pop_in --hold pulse --out float_out
```

`mt`는 저장소 루트의 스크립트다(Windows: `mt …` · bash: `./mt …`). 처음 한 번 빌드하고 그 뒤로는 바로 돈다 — Windows에서 소스를 받아 온 뒤에는 `mt-build`.

결과는 stdout의 JSON, 종료 코드는 0 됨 · 1 막는 문제 · 2 쓰는 법. 인자 없이 부르면 전체 쓰는 법이 나온다. 자세한 것은 [`docs/AUTHORING-FILES.md`](docs/AUTHORING-FILES.md).

## 문서

| 읽을 것 | 내용 |
|---|---|
| [`docs/guide/README.md`](docs/guide/README.md) | **그림으로 보는 사용 설명서** — 실제 화면에 번호를 얹어 따라 하는 순서대로. 처음이면 여기부터 |
| [`docs/USER-GUIDE.md`](docs/USER-GUIDE.md) | 화면으로 만드는 법(조작 전부를 적은 글) — 캐릭터 모션 · 클립 · 이모지 |
| [`docs/AUTHORING-FILES.md`](docs/AUTHORING-FILES.md) | 파일을 직접 써서 만드는 법(AI · 스크립트) — 형식 · 규칙 · `mt`. 예시는 [`examples/authoring/`](examples/authoring) |
| [`library/README.md`](library/README.md) | **실제로 쓸 세트** — 연출 카드의 몸짓 17(G01~G16 + G12의 좌우 반대) · 감정 아이콘 22(I01~I22)를 저작본 하나에. 그림(`library/art`)은 git 밖 |
| [`docs/HANDOFF.md`](docs/HANDOFF.md) | 일을 이어받는 사람이 먼저 읽는 것 — 무엇인가 · 구조 · 지켜야 하는 것 · 연관 저장소 |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | 프로젝트 의존 관계 · 키 편집과 화면 갱신 · 실행 취소 · 시간과 포즈 · 저장 |
| [`docs/PERFORMANCE.md`](docs/PERFORMANCE.md) | 12,000키 성능 측정과 화면 갱신 횟수 |
| [`docs/MAINTENANCE.md`](docs/MAINTENANCE.md) | 코드를 고치는 사람 — 코드 지도 · 불변식 · 자주 하는 작업 · 테스트 요령 · 함정 |
| [`docs/PLAN-characterRig.md`](docs/PLAN-characterRig.md) | 이 저장소의 방향 |
| [`docs/PLAN-cleanup.md`](docs/PLAN-cleanup.md) | M01–M08 변경 내역과 이전 조사 기록 |
| [`docs/history/`](docs/history/README.md) | 끝난 일의 계획서 — 결정의 까닭 |
| [`examples/emoji/README.md`](examples/emoji/README.md) | 이모지 예시 |

## 빌드 · 테스트

```
dotnet build KedMotionTool.sln -c Release
dotnet test  KedMotionTool.sln -c Release --no-build
```

.NET 10 SDK(`global.json`). 패키지 판은 `Directory.Packages.props` 한 곳. 경고는 빌드를 깬다(`TreatWarningsAsErrors`).
