using Mt.Authoring.Editing;

namespace Mt.App.Tests;

/// <summary>
/// 켤 때 받은 경로(2026-12-11 — docs/PLAN-cleanup.md G5) — 런처가 프로젝트의 저작본을 골라 이 툴을 연다. 받은 저작본이 열린 채로 뜬다.
/// </summary>
public class StartPathTests
{
    private static void Run(Action<string> body)
    {
        HeadlessUi.Run(() =>
        {
            string directory = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"start-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);

            try
            {
                body(directory);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        });
    }

    private static string Settings(string directory)
    {
        string settings = Path.Combine(directory, "settings.json");
        File.WriteAllText(settings, "{}");
        return settings;
    }

    /// <summary>몸짓 하나가 든 저작본을 그 폴더에 저장해 둔다.</summary>
    private static string SaveDocument(string directory)
    {
        var writer = new MainWindow(Settings(directory)) { Width = 1280, Height = 800 };
        MotionEditor editor = writer.Session.Editor;
        editor.AddMotion("wave", "character", 1f);

        string path = Path.Combine(directory, "cards.motion-authoring.json");
        writer.Session.Save(path);
        return path;
    }

    [Fact]
    public void 명령줄의_이름_없는_첫_인자가_열_것이다()
    {
        Assert.Null(App.StartPath(null));
        Assert.Null(App.StartPath([]));
        Assert.Null(App.StartPath(["", "  "]));
        Assert.Equal(@"C:\작품\motions\cards.motion-authoring.json", App.StartPath([@"C:\작품\motions\cards.motion-authoring.json"]));
        Assert.Equal("저작본", App.StartPath(["--어떤-옵션", "저작본", "둘째"]));
    }

    [Fact]
    public void 저작본을_받으면_그것을_연_채_뜬다()
    {
        Run(directory =>
        {
            string path = SaveDocument(directory);
            var window = new MainWindow(Settings(directory), path) { Width = 1280, Height = 800 };
            window.Show();

            try
            {
                Assert.Equal(path, window.Session.DocumentPath);
                Assert.Equal("cards.motion-authoring.json — ked-motion-tool-characterRig", window.Title);
                Assert.Contains(path, window.Settings.RecentFiles);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void 못_여는_경로를_받으면_까닭을_말하고_빈_문서로_뜬다()
    {
        Run(directory =>
        {
            string missing = Path.Combine(directory, "없는.motion-authoring.json");
            var window = new MainWindow(Settings(directory), missing) { Width = 1280, Height = 800 };
            window.Show();

            try
            {
                Assert.Null(window.Session.DocumentPath);
                Assert.StartsWith("열기 실패", window.Session.Status);
                Assert.Equal("새 문서 — ked-motion-tool-characterRig", window.Title);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
