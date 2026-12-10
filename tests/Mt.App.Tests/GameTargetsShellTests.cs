using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Mt.App.Services;
using Mt.Authoring.Delivery;

namespace Mt.App.Tests;

/// <summary>
/// 「게임 파일 자리…」 — 저장할 때 다시 쓸 게임 파일의 자리를 화면에서 정한다(<c>mt target</c>과 같은 길 — 런처로 받은 zip에는 <c>mt</c>가 없다).
/// 실제 세트(<c>library/</c>)의 사본으로 본다.
/// </summary>
public class GameTargetsShellTests
{
    private static void Run(Action<MainWindow, string, string> body)
    {
        HeadlessUi.Run(() =>
        {
            string directory = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"targets-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.Combine(directory, "work"));
            Directory.CreateDirectory(Path.Combine(directory, "game"));
            string settings = Path.Combine(directory, "settings.json");
            File.WriteAllText(settings, "{}");
            string document = Path.Combine(directory, "work", "cards.motion-authoring.json");
            File.Copy(Path.Combine(EmojiExampleWindow.RepoRoot(), "library", "cards.motion-authoring.json"), document);
            var window = new MainWindow(settings) { Width = 1280, Height = 800 };
            window.Show();

            try
            {
                body(window, document, Path.Combine(directory, "game"));
            }
            finally
            {
                window.Close();
                Directory.Delete(directory, recursive: true);
            }
        });
    }

    // 프로젝트(ked-project.json이 든 폴더)를 지어 그 안의 relative 자리에 저작본을 둔다 — 진짜 프로젝트는 쓰지 않는다.
    private static void RunInProject(string relative, Action<MainWindow, string, string> body)
    {
        HeadlessUi.Run(() =>
        {
            string directory = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"targets-{Guid.NewGuid():N}");
            string project = Path.Combine(directory, "sample-project");
            Directory.CreateDirectory(Path.Combine(project, "game"));
            File.WriteAllText(Path.Combine(project, ProjectFolder.FileName), "{}");
            string settings = Path.Combine(directory, "settings.json");
            File.WriteAllText(settings, "{}");
            string document = Path.Combine(project, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(document)!);
            File.Copy(Path.Combine(EmojiExampleWindow.RepoRoot(), "library", "cards.motion-authoring.json"), document);
            var window = new MainWindow(settings) { Width = 1280, Height = 800 };
            window.Show();

            try
            {
                window.Session.Open(document);
                body(window, document, project);
            }
            finally
            {
                window.Close();
                Directory.Delete(directory, recursive: true);
            }
        });
    }

    // 고친 창을 눈으로 본다 — MT_RENDER_DIR이 있을 때만 그림 파일(targets-*)로 뽑는다.
    private static void Shot(MainWindow window, string name)
    {
        if (RenderShots.Directory is not { } directory || window.GameTargetsWindow is not { } targets)
        {
            return;
        }

        Directory.CreateDirectory(directory);
        Bitmap? frame = targets.CaptureRenderedFrame();
        frame?.Save(Path.Combine(directory, name + ".png"), new PngBitmapEncoderOptions());
    }

    [Fact]
    public void 프로젝트의_motions에_든_저작본은_game의_두_파일이_채워지고_정하면_저장이_쓴다()
    {
        RunInProject(Path.Combine("motions", "cards.motion-authoring.json"), (window, document, project) =>
        {
            // 견본처럼 저작본 없이 실은 게임 파일이 이미 있다.
            string motions = Path.Combine(project, "game", "motions.json");
            string emojis = Path.Combine(project, "game", "emojis.json");
            File.WriteAllText(motions, "{ \"note\": \"견본의 몸짓\" }");
            File.WriteAllText(emojis, "{ \"note\": \"견본의 이모지\" }");

            window.OpenGameTargetsFromForm();
            Assert.Equal((motions, emojis, "프로젝트의 자리를 채웠다 — 맞으면 「정하기」", "정하기"), window.GameTargetsFormState);
            Assert.False(File.Exists(GameTargets.PathFor(document))); // 채우기만 했다 — 적는 것은 「정하기」다
            Shot(window, "targets-project-motions");

            // 이 툴이 쓴 적 없는 파일이라 한 번 더 묻는다(R7).
            Assert.StartsWith("이미 있는 파일이다 — motions.json · emojis.json", window.SetGameTargetsFromForm());
            Assert.Null(window.SetGameTargetsFromForm());

            GameTargets targets = GameTargets.Load(document)!;
            Assert.Equal("../game/motions.json", targets.Motions);
            Assert.Equal("../game/emojis.json", targets.Emojis);

            window.Session.Save();
            Assert.All(window.Session.LastDelivery, r => Assert.Equal(DeliveryState.Written, r.State));
            Assert.Equal(2, window.Session.LastDelivery.Count);
            Assert.DoesNotContain("견본의 몸짓", File.ReadAllText(motions));
            Assert.DoesNotContain("견본의 이모지", File.ReadAllText(emojis));
        });
    }

    [Fact]
    public void 이야기의_샷_저작본은_그_이야기의_모션_파일이_채워지고_없는_폴더도_받는다()
    {
        RunInProject(Path.Combine("stories", "leafia", "shots", "leafia01.motion-authoring.json"), (window, document, project) =>
        {
            string motions = Path.Combine(project, "game", "story", "leafia", "leafia01.motions.json");

            window.OpenGameTargetsFromForm();
            Assert.Equal((motions, "", "프로젝트의 자리를 채웠다 — 맞으면 「정하기」", "정하기"), window.GameTargetsFormState);
            Shot(window, "targets-project-shots");

            // game/story/leafia는 아직 없다 — 프로젝트의 game/ 안이라 받고, 저장할 때 만든다(R6).
            Assert.Null(window.SetGameTargetsFromForm());
            Assert.Equal("../../../game/story/leafia/leafia01.motions.json", GameTargets.Load(document)!.Motions);

            window.Session.Save();
            Assert.Equal(DeliveryState.Written, Assert.Single(window.Session.LastDelivery).State);
            Assert.True(File.Exists(motions));
        });
    }

    [Fact]
    public void 프로젝트_안이라도_정해진_곳_밖의_저작본은_채우지_않는다()
    {
        RunInProject("cards.motion-authoring.json", (window, _, _) =>
        {
            window.OpenGameTargetsFromForm();
            Assert.Equal(("", "", "", "정하기"), window.GameTargetsFormState);
        });
    }

    [Fact]
    public void 자리_파일이_있으면_정한_값_그대로이고_걷은_칸은_다시_채우지_않는다()
    {
        RunInProject(Path.Combine("motions", "cards.motion-authoring.json"), (window, document, project) =>
        {
            // 이모지 칸은 일부러 걷었다 — 모션만 다른 자리에 정했다.
            string gestures = Path.Combine(project, "game", "gestures.motions.json");
            GameTargets.Point(document, gestures, null);

            window.OpenGameTargetsFromForm();
            Assert.Equal((gestures, "", "", "정하기"), window.GameTargetsFormState);
        });
    }

    [Fact]
    public void 프로젝트의_저작본이_자리를_정하지_않았으면_저장할_때_알린다()
    {
        RunInProject(Path.Combine("motions", "cards.motion-authoring.json"), (window, document, _) =>
        {
            window.Session.Save();

            Assert.Empty(window.Session.LastDelivery);
            Assert.Equal($"저장했다: {document} — {DocumentSession.NoTargetsNotice}", window.Session.Status);
        });
    }

    [Fact]
    public void 자리_파일이_있고_칸을_비웠으면_저장할_때_조용하다()
    {
        RunInProject(Path.Combine("motions", "cards.motion-authoring.json"), (window, document, _) =>
        {
            // 일부러 걷었다 — 자리 파일은 있고 칸은 비었다.
            GameTargets.Point(document, string.Empty, string.Empty);
            Assert.True(File.Exists(GameTargets.PathFor(document)));

            window.Session.Save();

            Assert.Empty(window.Session.LastDelivery);
            Assert.Equal($"저장했다: {document}", window.Session.Status);
        });
    }

    [Fact]
    public void 프로젝트_밖의_저작본은_저장할_때_조용하다()
    {
        Run((window, document, _) =>
        {
            window.Session.Open(document);
            window.Session.Save();
            Assert.Equal($"저장했다: {document}", window.Session.Status);
        });
    }

    [Fact]
    public void 프로젝트_안이라도_정해진_곳_밖의_저작본은_저장할_때_조용하다()
    {
        RunInProject("cards.motion-authoring.json", (window, document, _) =>
        {
            window.Session.Save();
            Assert.Equal($"저장했다: {document}", window.Session.Status);
        });
    }

    [Fact]
    public void 저장하지_않은_새_문서는_자리를_정할_수_없다고_알린다()
    {
        Run((window, _, game) =>
        {
            window.OpenGameTargetsFromForm();
            Assert.True(window.GameTargetsOpen);
            Assert.StartsWith("저작본을 먼저 저장한다", window.GameTargetsFormState.Note);

            window.FillGameTargetsFromForm(Path.Combine(game, "motions.json"), "");
            Assert.StartsWith("저작본을 먼저 저장한다", window.SetGameTargetsFromForm());
            Assert.True(window.GameTargetsOpen);
        });
    }

    [Fact]
    public void 자리를_정하면_저장할_때_거기에_쓰고_빈_칸으로_정하면_걷는다()
    {
        Run((window, document, game) =>
        {
            window.Session.Open(document);
            window.OpenGameTargetsFromForm();
            Assert.Equal(("", "", "", "정하기"), window.GameTargetsFormState);

            // 없는 폴더는 받지 않는다.
            window.FillGameTargetsFromForm(Path.Combine(game, "nowhere", "motions.json"), "");
            Assert.StartsWith("폴더가 없다", window.SetGameTargetsFromForm());
            Assert.False(File.Exists(GameTargets.PathFor(document)));

            string motions = Path.Combine(game, "motions.json");
            window.FillGameTargetsFromForm(motions, "");
            Assert.Equal("", window.GameTargetsFormState.Note); // 칸을 고치면 알림이 걷힌다
            Assert.Null(window.SetGameTargetsFromForm());
            Assert.False(window.GameTargetsOpen);
            Assert.Equal("게임 파일 자리를 정했다 — 저장(Ctrl+S)하면 거기에 쓴다: motions.json", window.Session.Status);

            // 자리 파일에는 저작본에서 본 상대 경로로 — 정하기만 하고 쓰는 것은 저장이다.
            GameTargets targets = GameTargets.Load(document)!;
            Assert.Equal("../game/motions.json", targets.Motions);
            Assert.Null(targets.Emojis);
            Assert.False(File.Exists(motions));

            window.Session.Save();
            Assert.Equal(DeliveryState.Written, Assert.Single(window.Session.LastDelivery).State);
            Assert.True(File.Exists(motions));

            // 다시 열면 정한 자리가 칸에 서 있다.
            window.OpenGameTargetsFromForm();
            Assert.Equal(motions, window.GameTargetsFormState.Motions);
            Assert.Equal("", window.GameTargetsFormState.Emojis);

            window.FillGameTargetsFromForm("", "");
            Assert.Null(window.SetGameTargetsFromForm());
            Assert.Equal("게임 파일 자리를 모두 걷었다 — 저장해도 게임 파일은 쓰지 않는다", window.Session.Status);
            Assert.Null(GameTargets.Load(document)!.Motions);

            window.Session.Save();
            Assert.Empty(window.Session.LastDelivery);
        });
    }

    [Fact]
    public void 이_툴이_쓰지_않은_파일이_있는_자리는_한_번_더_물은_뒤에_덮는다()
    {
        Run((window, document, game) =>
        {
            window.Session.Open(document);
            string motions = Path.Combine(game, "motions.json");
            File.WriteAllText(motions, "{ \"note\": \"게임의 기본 파일\" }");

            window.OpenGameTargetsFromForm();
            window.FillGameTargetsFromForm(motions, "");
            Assert.StartsWith("이미 있는 파일이다 — motions.json", window.SetGameTargetsFromForm());
            Assert.True(window.GameTargetsOpen);
            Assert.Equal("덮어도 된다 — 정하기", window.GameTargetsFormState.Button);
            Assert.False(File.Exists(GameTargets.PathFor(document))); // 아직 아무것도 적지 않았다

            // 칸을 고치면 물음은 처음으로 — 같은 자리라도 다시 묻는다.
            window.FillGameTargetsFromForm(motions + " ", "");
            Assert.Equal("정하기", window.GameTargetsFormState.Button);
            Assert.StartsWith("이미 있는 파일이다", window.SetGameTargetsFromForm());

            // 두 번째 누름이 덮어도 된다고 정한다 — 다음 저장이 덮는다.
            Assert.Null(window.SetGameTargetsFromForm());
            Assert.False(window.GameTargetsOpen);
            Assert.Equal(GameDelivery.FingerprintOf(motions), GameTargets.Load(document)!.DeliveredMotions);

            window.Session.Save();
            Assert.Equal(DeliveryState.Written, Assert.Single(window.Session.LastDelivery).State);
            Assert.DoesNotContain("게임의 기본 파일", File.ReadAllText(motions));

            // 이제는 이 툴이 쓴 파일이다 — 다시 정해도 묻지 않는다.
            window.OpenGameTargetsFromForm();
            Assert.Null(window.SetGameTargetsFromForm());
        });
    }
}
