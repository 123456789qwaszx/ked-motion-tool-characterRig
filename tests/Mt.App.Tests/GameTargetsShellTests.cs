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
