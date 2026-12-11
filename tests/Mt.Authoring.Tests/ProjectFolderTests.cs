using Mt.Authoring.Delivery;

namespace Mt.Authoring.Tests;

/// <summary>프로젝트 폴더(<c>ked-project.json</c>이 든 곳)를 알아본다 — 지어낸 폴더로 본다.</summary>
public sealed class ProjectFolderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"project-{Guid.NewGuid():N}");
    private readonly string _project;

    public ProjectFolderTests()
    {
        _project = Path.Combine(_directory, "sample-project");
        Directory.CreateDirectory(Path.Combine(_project, "motions"));
        File.WriteAllText(Path.Combine(_project, ProjectFolder.FileName), "{}");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void 위로_올라가며_프로젝트를_찾는다()
    {
        Assert.Equal(_project, ProjectFolder.Find(Path.Combine(_project, "motions")));
        Assert.Equal(_project, ProjectFolder.Find(_project));

        // 아직 없는 폴더에서도 위로 올라간다 — 처음 쓰는 자리를 볼 때.
        Assert.Equal(_project, ProjectFolder.Find(Path.Combine(_project, "game", "story", "s1")));
        Assert.Null(ProjectFolder.Find(_directory));
    }

    [Fact]
    public void motions의_저작본에는_game의_두_파일을_권한다()
    {
        SuggestedTargets suggested = ProjectFolder.Suggest(Path.Combine(_project, "motions", "cards.motion-authoring.json"))!;

        Assert.Equal(_project, suggested.Project);
        Assert.Equal(Path.Combine(_project, "game", "motions.json"), suggested.Motions);
        Assert.Equal(Path.Combine(_project, "game", "emojis.json"), suggested.Emojis);
    }

    [Fact]
    public void 이야기의_샷_저작본에는_그_이야기의_모션_파일만_권한다()
    {
        // 플레이어는 이모지를 game/emojis.json 하나에서만 읽는다 — 샷 저작본의 이모지는 보낼 곳이 없다.
        SuggestedTargets suggested = ProjectFolder.Suggest(Path.Combine(_project, "stories", "leafia", "shots", "leafia01.motion-authoring.json"))!;

        Assert.Equal(Path.Combine(_project, "game", "story", "leafia", "leafia01.motions.json"), suggested.Motions);
        Assert.Null(suggested.Emojis);
    }

    [Fact]
    public void 정해진_곳_밖의_저작본에는_권하지_않는다()
    {
        Assert.Null(ProjectFolder.Suggest(Path.Combine(_project, "cards.motion-authoring.json")));
        Assert.Null(ProjectFolder.Suggest(Path.Combine(_project, "motions", "old", "cards.motion-authoring.json")));
        Assert.Null(ProjectFolder.Suggest(Path.Combine(_project, "stories", "leafia", "cards.motion-authoring.json")));
        Assert.Null(ProjectFolder.Suggest(Path.Combine(_directory, "motions", "cards.motion-authoring.json")));
    }

    [Fact]
    public void 프로젝트의_game_안인지_본다()
    {
        Assert.True(ProjectFolder.IsInGameFolder(Path.Combine(_project, "game", "motions.json")));
        Assert.True(ProjectFolder.IsInGameFolder(Path.Combine(_project, "GAME", "story", "s1", "cards.motions.json")));

        Assert.False(ProjectFolder.IsInGameFolder(Path.Combine(_project, "game.json")));
        Assert.False(ProjectFolder.IsInGameFolder(Path.Combine(_project, "motions", "motions.json")));
        Assert.False(ProjectFolder.IsInGameFolder(Path.Combine(_directory, "game", "motions.json")));
    }

    [Fact]
    public void 프로젝트_안의_저작본은_이모지_그림을_assets_emojis에서_찾는다()
    {
        string pictures = ProjectFolder.EmojiPicturesOf(Path.Combine(_project, "motions", "cards.motion-authoring.json"))!;
        Assert.Equal(Path.Combine(_project, "assets", "emojis"), pictures);

        // 프로젝트 안이면 어디든 — 이야기의 샷 저작본도 같은 폴더다. 프로젝트 밖은 없다(전처럼 문서 기준 경로).
        Assert.Equal(pictures, ProjectFolder.EmojiPicturesOf(Path.Combine(_project, "stories", "s1", "shots", "a.motion-authoring.json")));
        Assert.Null(ProjectFolder.EmojiPicturesOf(Path.Combine(_directory, "loose.motion-authoring.json")));

        // 키는 적힌 경로의 파일 이름이다 — 적힌 폴더는 보지 않는다(내보낸 emojis.json의 그림 이름과 같다).
        Assert.Equal(Path.Combine(pictures, "star.png"), ProjectFolder.EmojiPictureIn(pictures, "art/star.png"));
        Assert.Equal(Path.Combine(pictures, "star.png"), ProjectFolder.EmojiPictureIn(pictures, "../assets/emojis/star.png"));
    }
}
