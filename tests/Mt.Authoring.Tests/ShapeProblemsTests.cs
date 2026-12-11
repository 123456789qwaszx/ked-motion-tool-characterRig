using Ked.Presentation.Core;
using Mt.Authoring.Delivery;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;
using Mt.Authoring.Validation;

namespace Mt.Authoring.Tests;

/// <summary>
/// 모양 규칙의 문제를 전부 말한다 — 코어의 검사는 처음 걸린 하나에서 멈추지만 파일로 만드는 사람은 한 번에 다 봐야 한다.
/// 규칙은 코어의 것 그대로여야 한다: 코어가 됐다고 하면 문제가 없고, 코어가 말한 첫 문제는 목록의 맨 앞이다.
/// </summary>
public class ShapeProblemsTests
{
    private static MotionDocument Read(string motions) => MotionDocumentJson.Read("{ \"schema\": \"motion-authoring/3\", \"motions\": [" + motions + "] }");

    private const string Broken = """
        { "name": "Bad Name", "rig": "character", "duration": 1, "end": "restore", "channels": [
          { "node": "CharacterPortrait_Track_Move", "kind": "position",
            "x": { "keys": [ { "t": 0.1, "v": 0, "tangent": "flat" }, { "t": 1, "v": 0, "tangent": "flat" } ] },
            "y": { "keys": [ { "t": 0, "v": 0, "tangent": "flat" }, { "t": 0.8, "v": 0, "tangent": "flat" } ] } },
          { "node": "CharacterPortrait_SwayPivot", "kind": "euler",
            "z": { "keys": [ { "t": 0, "v": 0, "tangent": "flat" } ] } } ] }
        """;

    [Fact]
    public void 걸린_것을_한_번에_다_말한다()
    {
        List<string> messages = MotionValidator.Validate(Read(Broken)).Where(p => p.Blocking).Select(p => p.Message).ToList();

        Assert.Equal(4, messages.Count);
        Assert.Contains(messages, m => m.Contains("이름은 [a-z0-9_]+", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("채널 0: X: 첫 키 시각이 0이 아니다", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("채널 0: Y: 마지막 키 시각이 길이와 다르다", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("채널 1: Z: 키가 2개 이상이어야 한다", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{ "name": "ok", "rig": "character", "duration": 1, "end": "commit", "channels": [ { "node": "N", "kind": "scale", "x": { "keys": [ { "t": 0, "v": 1 }, { "t": 1, "v": 2 } ] } } ] }""")]
    [InlineData("""{ "name": "ok", "rig": "character", "duration": 0, "end": "commit", "channels": [] }""")]
    [InlineData("""{ "name": "NO", "rig": "character", "duration": -1, "end": "commit", "channels": [] }""")]
    [InlineData("""{ "name": "ok", "rig": "character", "duration": 1, "end": "commit", "channels": [ { "node": "CharFocus_Track", "kind": "position", "x": { "keys": [ { "t": 0, "v": 1 }, { "t": 1, "v": 2 } ] }, "y": { "keys": [ { "t": 0, "v": 1 } ] } } ] }""")]
    [InlineData("""{ "name": "ok", "rig": "character", "duration": 1, "end": "commit", "channels": [ { "node": "N", "kind": "position", "x": { "keys": [ { "t": 0, "v": 1 }, { "t": 1, "v": 2 } ] } }, { "node": "N", "kind": "position", "y": { "keys": [ { "t": 0, "v": 1 }, { "t": 0.5, "v": 1 }, { "t": 0.5, "v": 2 }, { "t": 1, "v": 2 } ] } } ] }""")]
    [InlineData("""{ "name": "ok", "rig": "character", "duration": 1, "end": "commit", "channels": [ { "node": "N", "kind": "euler" } ] }""")]
    [InlineData(Broken)]
    public void 코어의_판정과_어긋나지_않는다(string motion)
    {
        MotionClip clip = MotionAssetCodec.ToClip(Read(motion).Motions[0], skipEmojiOnly: true);
        List<string> all = MotionValidator.ShapeProblems(clip).ToList();

        if (MotionRules.TryValidate(clip, null, out string first))
        {
            Assert.Empty(all);
        }
        else
        {
            Assert.Equal(first, all[0]);
            Assert.Equal(all.Count, all.Distinct().Count());
        }
    }

    [Fact]
    public void 모르는_키는_자리와_함께_알린다()
    {
        const string json = """
            { "schema": "motion-authoring/3", // 주석은 읽어 준다
              "motions": [ { "name": "m", "rig": "character", "duration": 0.5, "end": "restore", "ednn": "commit",
                "channels": [ { "node": "N", "kind": "position",
                  "y": { "keyz": [], "keys": [ { "t": 0, "v": 0, "tangent": "flat", "tangnt": "x" }, { "T": 0.5, "v": 0 } ] } } ] } ],
              "emojis": [ { "name": "e", "rigs": [ { "name": "a", "images": [ "x.png" ], "plaseX": 5, "placex": 5 } ],
                "timeline": { "duration": 1, "channels": [] }, "spans": [ { "name": "hold", "start": 0, "end": 3, "loop": true } ], "hold": "hold" } ],
              "scenes": [ { "name": "scene", "objects": [ { "id": "s1", "rig": "character", "plase": "left" } ] } ], }
            """;

        Assert.Equal(
            new[] { "motions[0].ednn", "motions[0].channels[0].y.keyz", "motions[0].channels[0].y.keys[0].tangnt", "emojis[0].rigs[0].plaseX", "emojis[0].spans[0].loop", "scenes[0].objects[0].plase" },
            MotionDocumentJson.UnknownKeys(json));

        // 대소문자는 가리지 않는다(읽기가 그렇다). 툴이 쓴 문서에는 모르는 키가 없다.
        Assert.Empty(MotionDocumentJson.UnknownKeys(MotionDocumentJson.Write(MotionDocumentJson.Read(json))));
        Assert.Empty(MotionDocumentJson.UnknownKeys("{ broken"));
    }

    [Fact]
    public void 머묾이_되풀이할_때_튀면_알린다_막지는_않는다()
    {
        const string emoji = """
            { "schema": "motion-authoring/3", "motions": [], "emojis": [ { "name": "e",
              "rigs": [ { "name": "a", "images": [ "x.png", "y.png" ] } ],
              "timeline": { "duration": 1, "channels": [
                { "node": "Emoji_Offset", "kind": "scale",
                  "x": { "keys": [ { "t": 0.2, "v": 1, "tangent": "flat" }, { "t": 0.8, "v": SCALE_END, "tangent": "flat" } ] } },
                { "node": "a/EmojiRig_Image", "kind": "image",
                  "x": { "keys": [ { "t": 0.2, "v": 0, "tangent": "step" }, { "t": 0.5, "v": 1, "tangent": "step" } ] } } ] },
              "spans": [ { "name": "hold", "start": 6, "end": 24 } ], "hold": "hold" } ] }
            """;

        IReadOnlyList<EmojiProblem> popping = EmojiValidator.Validate(MotionDocumentJson.Read(emoji.Replace("SCALE_END", "2", StringComparison.Ordinal)));
        EmojiProblem seam = Assert.Single(popping); // 그림 바꾸기는 보지 않는다
        Assert.False(seam.Blocking);
        Assert.Contains("이모지 전체의 크기 X이 끝(24프레임) 2에서 처음(6프레임) 1으로", seam.Message, StringComparison.Ordinal);

        Assert.Empty(EmojiValidator.Validate(MotionDocumentJson.Read(emoji.Replace("SCALE_END", "1", StringComparison.Ordinal))));
    }

    [Fact]
    public void 이모지의_키가_프레임에_안_맞으면_알린다_막지는_않는다()
    {
        const string emoji = """
            { "schema": "motion-authoring/3", "motions": [], "emojis": [ { "name": "e",
              "rigs": [ { "name": "a", "images": [ "x.png" ] } ],
              "timeline": { "duration": 1, "channels": [
                { "node": "Emoji_Offset", "kind": "scale",
                  "x": { "keys": [ { "t": 0, "v": 1, "tangent": "flat" }, { "t": SECOND, "v": 1, "tangent": "flat" }, { "t": 1, "v": 1, "tangent": "flat" } ] } } ] },
              "spans": [ { "name": "hold", "start": 0, "end": 30 } ], "hold": "hold" } ] }
            """;

        EmojiProblem off = Assert.Single(EmojiValidator.Validate(MotionDocumentJson.Read(emoji.Replace("SECOND", "0.21", StringComparison.Ordinal))));
        Assert.False(off.Blocking);
        Assert.Contains("프레임에 안 맞는 키가 1개다", off.Message, StringComparison.Ordinal);
        Assert.Contains("0.21초 = 6.3프레임", off.Message, StringComparison.Ordinal);

        // 6프레임 = 0.2초 — 맞는다.
        Assert.Empty(EmojiValidator.Validate(MotionDocumentJson.Read(emoji.Replace("SECOND", "0.2", StringComparison.Ordinal))));
    }

    [Fact]
    public void 이모지의_그림이_문서의_폴더_밖에_있으면_알린다()
    {
        string root = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"images-{Guid.NewGuid():N}");
        string documents = Path.Combine(root, "docs");
        Directory.CreateDirectory(Path.Combine(documents, "art"));
        File.WriteAllBytes(Path.Combine(documents, "art", "in.png"), new byte[] { 0 });
        File.WriteAllBytes(Path.Combine(root, "out.png"), new byte[] { 0 });

        try
        {
            var document = new MotionDocument();
            var editor = new Mt.Authoring.Editing.MotionEditor(document);
            editor.AddEmoji("e");
            editor.AddEmojiRig("e", "inside", new[] { "art/in.png" });
            editor.AddEmojiRig("e", "outside", new[] { "../out.png" });
            editor.AddEmojiRig("e", "rooted", new[] { Path.Combine(root, "out.png") });

            IReadOnlyList<EmojiProblem> notices = EmojiValidator.MissingImages(document, documents);
            Assert.Equal(2, notices.Count);
            Assert.All(notices, n => Assert.False(n.Blocking));
            Assert.All(notices, n => Assert.Contains("문서의 폴더 밖에 있다", n.Message, StringComparison.Ordinal));
            Assert.DoesNotContain(notices, n => n.Message.Contains("'inside'", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void 프로젝트_안의_문서는_assets_emojis에_그림이_있는지를_본다()
    {
        string root = Path.Combine(Path.GetTempPath(), "ked-motion-tool-tests", $"project-images-{Guid.NewGuid():N}");
        string motions = Path.Combine(root, "motions");
        string pictures = Path.Combine(root, "assets", "emojis");
        Directory.CreateDirectory(motions);
        Directory.CreateDirectory(pictures);
        File.WriteAllText(Path.Combine(root, ProjectFolder.FileName), "{}");
        File.WriteAllBytes(Path.Combine(pictures, "here.png"), new byte[] { 0 });

        try
        {
            var document = new MotionDocument();
            var editor = new Mt.Authoring.Editing.MotionEditor(document);
            editor.AddEmoji("e");
            editor.AddEmojiRig("e", "relative", new[] { "../assets/emojis/here.png" });   // 문서의 폴더 밖이지만 플레이어의 자리다 — 알리지 않는다
            editor.AddEmojiRig("e", "byname", new[] { "art/here.png" });                   // 적힌 폴더가 아니라 이름으로 찾는다
            editor.AddEmojiRig("e", "missing", new[] { "art/gone.png" });

            string? project = ProjectFolder.EmojiPicturesOf(Path.Combine(motions, "cards.motion-authoring.json"));
            Assert.Equal(pictures, project);

            EmojiProblem notice = Assert.Single(EmojiValidator.MissingImages(document, motions, project));
            Assert.False(notice.Blocking);
            Assert.Contains("'missing'", notice.Message, StringComparison.Ordinal);
            Assert.Contains("assets/emojis/gone.png", notice.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
