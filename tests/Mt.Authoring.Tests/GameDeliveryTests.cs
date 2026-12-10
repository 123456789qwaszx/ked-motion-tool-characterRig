using System.Text.Json.Nodes;
using Mt.Authoring.Delivery;
using Mt.Cli;

namespace Mt.Authoring.Tests;

/// <summary>
/// 저작본을 저장하면 게임 파일을 다시 쓴다(<c>mt target</c> · <c>mt deliver</c> — 화면의 저장과 같은 함수).
/// 실제 세트(<c>library/</c>)의 사본으로 본다.
/// </summary>
public sealed class GameDeliveryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"deliver-{Guid.NewGuid():N}");
    private readonly string _document;

    public GameDeliveryTests()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "work"));
        Directory.CreateDirectory(Path.Combine(_directory, "game"));
        _document = Path.Combine(_directory, "work", "cards.motion-authoring.json");
        File.Copy(Path.Combine(RepoRoot(), "library", "cards.motion-authoring.json"), _document);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static (int Code, JsonNode Json) Run(params string[] args)
    {
        var stdout = new StringWriter();
        int code = MtCli.Run(args, stdout, new StringWriter());
        return (code, JsonNode.Parse(stdout.ToString())!);
    }

    private string Game(string name) => Path.Combine(_directory, "game", name);

    private static string StateOf(JsonNode json, string kind)
        => json["results"]!.AsArray().Single(r => r!["kind"]!.GetValue<string>() == kind)!["state"]!.GetValue<string>();

    [Fact]
    public void 자리를_정하지_않은_저작본은_아무것도_쓰지_않는다()
    {
        (int code, JsonNode json) = Run("deliver", _document);

        Assert.Equal(0, code);
        Assert.Empty(json["results"]!.AsArray());
        Assert.False(File.Exists(GameTargets.PathFor(_document)));
    }

    [Fact]
    public void 자리는_저작본_기준_상대_경로로_적힌다()
    {
        (int code, JsonNode json) = Run("target", _document, "--motions", Game("gestures.motions.json"), "--emojis", Game("emojis.json"));

        Assert.Equal(0, code);
        Assert.Equal("../game/gestures.motions.json", json["motions"]!.GetValue<string>());
        Assert.Equal("../game/emojis.json", json["emojis"]!.GetValue<string>());
        Assert.Equal(Path.Combine(_directory, "work", "cards.game.json"), GameTargets.PathFor(_document));

        GameTargets read = GameTargets.Load(_document)!;
        Assert.Equal("../game/gestures.motions.json", read.Motions);
        Assert.Null(read.DeliveredMotions);
    }

    [Fact]
    public void 내는_내용은_내보내기와_같고_다시_부르면_그대로다()
    {
        Run("target", _document, "--motions", Game("gestures.motions.json"), "--emojis", Game("emojis.json"));

        (int code, JsonNode first) = Run("deliver", _document);
        Assert.Equal(0, code);
        Assert.Equal("written", StateOf(first, "motions"));
        Assert.Equal("written", StateOf(first, "emojis"));

        Run("export", _document, Game("expected.motions.json"));
        Run("emojis", _document, Game("expected.emojis.json"));
        Assert.Equal(File.ReadAllText(Game("expected.motions.json")), File.ReadAllText(Game("gestures.motions.json")));
        Assert.Equal(File.ReadAllText(Game("expected.emojis.json")), File.ReadAllText(Game("emojis.json")));

        (_, JsonNode second) = Run("deliver", _document);
        Assert.Equal("unchanged", StateOf(second, "motions"));
        Assert.Equal("unchanged", StateOf(second, "emojis"));
    }

    [Fact]
    public void 저작본을_고치면_게임_파일이_따라_바뀐다()
    {
        Run("target", _document, "--motions", Game("gestures.motions.json"));
        Run("deliver", _document);
        string before = File.ReadAllText(Game("gestures.motions.json"));

        Run("key", _document, "--motion", "g02_nod", "--node", "CharacterPortrait_Track_Move", "--kind", "position", "--axis", "y", "--time", "0.26666668", "--value", "-60");
        (int code, JsonNode json) = Run("deliver", _document);

        Assert.Equal(0, code);
        Assert.Equal("written", StateOf(json, "motions"));
        Assert.NotEqual(before, File.ReadAllText(Game("gestures.motions.json")));
    }

    [Fact]
    public void 바깥에서_바뀐_게임_파일은_덮지_않고_force면_덮는다()
    {
        Run("target", _document, "--motions", Game("gestures.motions.json"));
        File.WriteAllText(Game("gestures.motions.json"), "{ \"schema\": \"motions/2\", \"motions\": [] }");

        (int code, JsonNode refused) = Run("deliver", _document);
        Assert.Equal(1, code);
        Assert.Equal("refused", StateOf(refused, "motions"));
        Assert.Contains("\"motions\": []", File.ReadAllText(Game("gestures.motions.json")));

        (int forced, JsonNode written) = Run("deliver", _document, "--force", "true");
        Assert.Equal(0, forced);
        Assert.Equal("written", StateOf(written, "motions"));

        // 줄 끝 문자만 바뀐 것(git의 체크아웃)은 바깥에서 바뀐 것이 아니다.
        string path = Game("gestures.motions.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\n", "\r\n"));
        (_, JsonNode same) = Run("deliver", _document);
        Assert.Equal("unchanged", StateOf(same, "motions"));
    }

    [Fact]
    public void 이미_있는_파일은_덮어도_된다고_정해야_다음_저장이_덮는다()
    {
        // 게임에 이미 있는 다른 모션 파일 — 화면의 「게임 파일 자리…」가 사람에게 묻는다(2026-12-09).
        string path = Game("motions.json");
        File.WriteAllText(path, "{ \"schema\": \"motions/2\", \"motions\": [] }");
        Assert.True(GameTargets.HasForeignFile(_document, GameDelivery.MotionsKind, path));
        Assert.False(GameTargets.HasForeignFile(_document, GameDelivery.MotionsKind, Game("none.motions.json")));

        GameTargets.Point(_document, path, null);
        (int refusedCode, JsonNode refused) = Run("deliver", _document);
        Assert.Equal(1, refusedCode);
        Assert.Equal("refused", StateOf(refused, "motions"));

        GameTargets adopted = GameTargets.Point(_document, path, null, adoptExisting: true);
        Assert.Equal("../game/motions.json", adopted.Motions);
        Assert.False(GameTargets.HasForeignFile(_document, GameDelivery.MotionsKind, path));

        (int code, JsonNode written) = Run("deliver", _document);
        Assert.Equal(0, code);
        Assert.Equal("written", StateOf(written, "motions"));
        Assert.False(GameTargets.HasForeignFile(_document, GameDelivery.MotionsKind, path));
    }

    [Fact]
    public void 같은_자리를_다시_정하면_마지막으로_쓴_지문을_지키고_빈_글이면_걷는다()
    {
        GameTargets.Point(_document, Game("gestures.motions.json"), Game("emojis.json"));
        Run("deliver", _document);
        string? delivered = GameTargets.Load(_document)!.DeliveredMotions;
        Assert.NotNull(delivered);

        GameTargets again = GameTargets.Point(_document, Game("gestures.motions.json"), null);
        Assert.Equal(delivered, again.DeliveredMotions);
        Assert.Equal("unchanged", StateOf(Run("deliver", _document).Json, "motions"));

        GameTargets cleared = GameTargets.Point(_document, string.Empty, null);
        Assert.Null(cleared.Motions);
        Assert.Null(cleared.DeliveredMotions);
        Assert.Equal("../game/emojis.json", cleared.Emojis);
    }

    [Fact]
    public void 게임_폴더가_없으면_막힌다()
    {
        Run("target", _document, "--motions", Path.Combine(_directory, "nowhere", "gestures.motions.json"));

        (int code, JsonNode json) = Run("deliver", _document);
        Assert.Equal(1, code);
        Assert.Equal("blocked", StateOf(json, "motions"));
    }

    [Fact]
    public void 프로젝트의_game_안이면_없는_폴더를_만든다()
    {
        // 이야기의 샷 모션은 game/story/<이야기>/에 처음 쓰는 것일 수 있다(2026-12-10 소유자 R6).
        string project = Path.Combine(_directory, "project");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, ProjectFolder.FileName), "{}");
        string path = Path.Combine(project, "game", "story", "s1", "cards.motions.json");
        Run("target", _document, "--motions", path);

        (int code, JsonNode json) = Run("deliver", _document);

        Assert.Equal(0, code);
        Assert.Equal("written", StateOf(json, "motions"));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void 프로젝트_안이라도_game_밖이면_없는_폴더는_막힌다()
    {
        string project = Path.Combine(_directory, "project");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, ProjectFolder.FileName), "{}");
        string path = Path.Combine(project, "other", "cards.motions.json");
        Run("target", _document, "--motions", path);

        (int code, JsonNode json) = Run("deliver", _document);

        Assert.Equal(1, code);
        Assert.Equal("blocked", StateOf(json, "motions"));
        Assert.False(Directory.Exists(Path.Combine(project, "other")));
    }

    [Fact]
    public void 게임_파일과_자리_파일은_임시_파일을_남기지_않는다()
    {
        Run("target", _document, "--motions", Game("gestures.motions.json"), "--emojis", Game("emojis.json"));
        Run("deliver", _document);
        Run("key", _document, "--motion", "g02_nod", "--node", "CharacterPortrait_Track_Move", "--kind", "position", "--axis", "y", "--time", "0.26666668", "--value", "-60");
        Run("deliver", _document);

        Assert.Empty(Directory.GetFiles(_directory, "*" + AtomicFile.TempSuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public void 플레이어가_잡고_있는_파일만_막히고_쓴_것의_지문은_남는다()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // 읽는 쪽이 잡은 파일의 이름 바꾸기가 막히는 것은 Windows다.
        }

        // 이모지 자리에는 이 툴이 쓴 적 없는 파일이 있다 — 덮어도 된다고 정한다.
        string emojis = Game("emojis.json");
        File.WriteAllText(emojis, "{}");
        GameTargets.Point(_document, Game("gestures.motions.json"), emojis, adoptExisting: true);
        Run("key", _document, "--motion", "g02_nod", "--node", "CharacterPortrait_Track_Move", "--kind", "position", "--axis", "y", "--time", "0.26666668", "--value", "-60");

        // 플레이어가 이모지 파일을 다시 해 보는 1초보다 오래 잡고 있다 — 모션은 쓰고 이모지만 막힌다.
        using (new FileStream(emojis, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            (int blockedCode, JsonNode blocked) = Run("deliver", _document);
            Assert.Equal(1, blockedCode);
            Assert.Equal("written", StateOf(blocked, "motions"));
            Assert.Equal("blocked", StateOf(blocked, "emojis"));
        }

        Assert.Equal("{}", File.ReadAllText(emojis));
        Assert.Equal(GameDelivery.FingerprintOf(Game("gestures.motions.json")), GameTargets.Load(_document)!.DeliveredMotions);

        // 다시 고쳐 저장하면 둘 다 쓴다 — 앞서 쓴 모션을 "바깥에서 바뀌었다"고 보지 않는다.
        Run("key", _document, "--motion", "g02_nod", "--node", "CharacterPortrait_Track_Move", "--kind", "position", "--axis", "y", "--time", "0.26666668", "--value", "-50");
        (int code, JsonNode json) = Run("deliver", _document);
        Assert.Equal(0, code);
        Assert.Equal("written", StateOf(json, "motions"));
        Assert.Equal("written", StateOf(json, "emojis"));
        Assert.Empty(Directory.GetFiles(_directory, "*" + AtomicFile.TempSuffix, SearchOption.AllDirectories));
    }

    private static string RepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "library")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("저장소의 library 폴더를 찾지 못했다");
    }
}
