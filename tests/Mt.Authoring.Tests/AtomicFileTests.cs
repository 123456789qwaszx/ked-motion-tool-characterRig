using Mt.Authoring.Delivery;

namespace Mt.Authoring.Tests;

/// <summary>
/// 게임 파일은 한 번에 바꿔 쓴다(<see cref="AtomicFile"/> — 런타임 docs/PLAN_player.md §5.2). 켜 둔 플레이어가 0.5초마다 <c>game/</c>을 읽는다.
/// 읽는 쪽이 파일을 잡고 있으면 이름 바꾸기가 막히는 것은 Windows다 — 그 시험은 Windows에서만 뜻이 있다(다른 곳에서는 막히지 않고 바로 쓴다).
/// </summary>
public sealed class AtomicFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"atomic-{Guid.NewGuid():N}");

    public AtomicFileTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string PathOf(string name) => Path.Combine(_directory, name);

    private string[] Leftovers() => Directory.GetFiles(_directory, "*" + AtomicFile.TempSuffix);

    [Fact]
    public void 새_파일을_쓰고_임시_파일을_남기지_않는다()
    {
        string path = PathOf("motions.json");

        AtomicFile.WriteAllText(path, "{ \"a\": \"가\" }\n");

        Assert.Equal("{ \"a\": \"가\" }\n", File.ReadAllText(path));
        Assert.Empty(Leftovers());

        // UTF-8, BOM 없이 — 게임 파일의 바이트 비교가 깨지지 않게.
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);
    }

    [Fact]
    public void 있는_파일을_바꿔_쓴다()
    {
        string path = PathOf("emojis.json");
        File.WriteAllText(path, "old");

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void 앞선_쓰기가_남긴_임시_파일이_있어도_쓴다()
    {
        string path = PathOf("motions.json");
        File.WriteAllText(AtomicFile.TempOf(path), "쓰다 만 것");

        AtomicFile.WriteAllText(path, "new");

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task 읽는_쪽이_잠깐_열고_있으면_기다렸다_쓴다()
    {
        string path = PathOf("motions.json");
        File.WriteAllText(path, "old");

        // 플레이어가 읽는 꼴 — 읽기로 열고 남의 읽기만 허락한다. 0.2초 뒤에 닫는다(다시 해 보는 1초 안).
        var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Task release = Task.Run(async () =>
        {
            await Task.Delay(200);
            reader.Dispose();
        });

        AtomicFile.WriteAllText(path, "new");
        await release;

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void 끝내_열려_있으면_임시_파일을_걷고_옛_파일을_둔다()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // 이름 바꾸기가 막히는 것은 Windows다.
        }

        string path = PathOf("motions.json");
        File.WriteAllText(path, "old");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            IOException failed = Assert.Throws<IOException>(() => AtomicFile.WriteAllText(path, "new"));
            Assert.Contains("바꿔 쓰지 못했다", failed.Message);
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Empty(Leftovers());
    }
}
