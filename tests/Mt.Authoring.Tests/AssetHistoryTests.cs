using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;
using Mt.Authoring.Schema;
using Mt.Authoring.Validation;

namespace Mt.Authoring.Tests;

public sealed class AssetHistoryTests
{
    private const string Node = "CharacterPortrait_Track_Move";
    private static string Read(MotionEditor e) => MotionDocumentJson.Write(e.Document);

    private static MotionEditor Create()
    {
        var e = new MotionEditor(Fixtures.NodBowDocument());
        e.AddChannel("nod", "spare", ChannelKind.Scale);
        e.AddClip("greet");
        e.AddClipRole("greet", "a", "character", "s1");
        e.AddClipTrack("greet", "a");
        e.AddClipTrack("greet", "a");
        e.AddClipBlock("greet", 0, "nod", 0);
        e.AddClipBlock("greet", 0, "bow", 0);
        e.AddClipBlock("greet", 1, "nod", .4f);
        e.AddEmoji("star");
        e.AddEmojiRig("star", "body", ["a.png", "b.png"]);
        e.AddEmojiRig("star", "spark", ["c.png"]);
        e.LayEmojiImageFlips("star", "body", 0, 2, 4);
        e.AddEmojiSpan("star", "loop", 0, 6);
        e.SetEmojiLinks("star", null, "loop", null);
        return new MotionEditor(e.Document);
    }

    private const ChannelKind Position = ChannelKind.Position;
    private static SchemaPrint Print(string node)
        => new() { Rigs = [new() { Kind = "character", Nodes = ["Root", node + " < Root"] }] };

    private static readonly Dictionary<string, Action<MotionEditor>> Commands = new()
    {
        [nameof(MotionEditor.AddMotion)] = e => e.AddMotion("walk", "character", 1),
        [nameof(MotionEditor.RemoveMotion)] = e => e.RemoveMotion("nod"),
        [nameof(MotionEditor.DuplicateMotion)] = e => e.DuplicateMotion("nod"),
        [nameof(MotionEditor.ImportClips)] = e => e.ImportClips([MotionAssetCodec.ToClip(e.Document.Find("nod")!)], true),
        [nameof(MotionEditor.RenameMotion)] = e => e.RenameMotion("nod", "wave"),
        [nameof(MotionEditor.SetDuration)] = e => e.SetDuration("nod", 1.5f),
        [nameof(MotionEditor.SetEnd)] = e => e.SetEnd("nod", MotionEnd.Commit),
        [nameof(MotionEditor.SetPreviewMode)] = e => e.SetPreviewMode("nod", MotionChannelMode.Absolute),
        [nameof(MotionEditor.Retime)] = e => e.Retime("nod", 1.2f),
        [nameof(MotionEditor.AddChannel)] = e => e.AddChannel("nod", "extra", Position),
        [nameof(MotionEditor.RemoveChannel)] = e => e.RemoveChannel("nod", Node, Position),
        [nameof(MotionEditor.SplitMotion)] = e => e.SplitMotion("nod", "part", c => c.Node == Node, MotionChannelMode.Absolute),
        [nameof(MotionEditor.SetRigSchemas)] = e => e.SetRigSchemas("rig.json", "hash"),
        [nameof(MotionEditor.SetBaseResolution)] = e => e.SetBaseResolution("resolution.json"),
        [nameof(MotionEditor.SetBuiltOn)] = e => e.SetBuiltOn(Print(Node)),
        [nameof(MotionEditor.FollowSchemaRenames)] = e => e.FollowSchemaRenames(SchemaDiff.Compare(Print(Node), Print("new_node"))),

        [nameof(MotionEditor.AddSceneObject)] = e => e.AddSceneObject(null, "s2", "character"),
        [nameof(MotionEditor.RemoveSceneObject)] = e => e.RemoveSceneObject(null, "s1"),
        [nameof(MotionEditor.RenameSceneObject)] = e => e.RenameSceneObject(null, "s1", "actor"),
        [nameof(MotionEditor.DuplicateSceneObject)] = e => e.DuplicateSceneObject(null, "s1"),
        [nameof(MotionEditor.SetObjectPlacement)] = e => e.SetObjectPlacement(null, "s1", 17, 23, 5),
        [nameof(MotionEditor.SetObjectLayer)] = e => e.SetObjectLayer(null, "s1", SceneLayers.Back),
        [nameof(MotionEditor.SetObjectVisible)] = e => e.SetObjectVisible(null, "s1", false),
        [nameof(MotionEditor.SetCamera)] = e => e.SetCamera(null, 2, 17, 20),
        [nameof(MotionEditor.SetObjectStage)] = e => e.SetObjectStage(null, "s1", "stage01"),
        [nameof(MotionEditor.SetObjectPlace)] = e => e.SetObjectPlace(null, "s1", "left", "face"),
        [nameof(MotionEditor.SetObjectCharacter)] = e => e.SetObjectCharacter(null, "s1", "alice"),
        [nameof(MotionEditor.SetObjectPortrait)] = e => e.SetObjectPortrait(null, "s1", "alice.png"),

        [nameof(MotionEditor.AddClip)] = e => e.AddClip("next"),
        [nameof(MotionEditor.RemoveClip)] = e => e.RemoveClip("greet"),
        [nameof(MotionEditor.RenameClip)] = e => e.RenameClip("greet", "hello"),
        [nameof(MotionEditor.SetClipDuration)] = e => e.SetClipDuration("greet", 3),
        [nameof(MotionEditor.AddClipRole)] = e => e.AddClipRole("greet", "b", "character"),
        [nameof(MotionEditor.RemoveClipRole)] = e => e.RemoveClipRole("greet", "a"),
        [nameof(MotionEditor.BindClipRole)] = e => e.BindClipRole("greet", "a", null),
        [nameof(MotionEditor.AddClipTrack)] = e => e.AddClipTrack("greet", "a"),
        [nameof(MotionEditor.RemoveClipTrack)] = e => e.RemoveClipTrack("greet", 0),
        [nameof(MotionEditor.AddClipBlock)] = e => e.AddClipBlock("greet", 0, "nod", .2f),
        [nameof(MotionEditor.UpdateClipBlock)] = e => e.UpdateClipBlock("greet", 0, 0, new ClipBlock { Motion = "bow", Repeat = 2 }),
        [nameof(MotionEditor.MoveClipBlock)] = e => e.MoveClipBlock("greet", 1, 0, 0, 0),
        [nameof(MotionEditor.RemoveClipBlock)] = e => e.RemoveClipBlock("greet", 0, 1),
        [nameof(MotionEditor.SetClipBlockMode)] = e => e.SetClipBlockMode("greet", 0, 0, MotionChannelMode.Absolute),
        [nameof(MotionEditor.SetClipBlockMuted)] = e => e.SetClipBlockMuted("greet", 0, 0, true),
        [nameof(MotionEditor.MakeClipBlockUnique)] = e => e.MakeClipBlockUnique("greet", 0, 0, "wave"),

        [nameof(MotionEditor.AddEmoji)] = e => e.AddEmoji("moon"),
        [nameof(MotionEditor.StartEmoji)] = e => e.StartEmoji(new EmojiStart("sun", ["x.png"], true, EmojiMove.PopIn, EmojiMove.Pulse, EmojiMove.FloatOut)),
        [nameof(MotionEditor.RemoveEmoji)] = e => e.RemoveEmoji("star"),
        [nameof(MotionEditor.RenameEmoji)] = e => e.RenameEmoji("star", "sun"),
        [nameof(MotionEditor.DuplicateEmoji)] = e => e.DuplicateEmoji("star", "moon"),
        [nameof(MotionEditor.SetEmojiOffset)] = e => e.SetEmojiOffset("star", 2, 3),
        [nameof(MotionEditor.SetEmojiFixedSide)] = e => e.SetEmojiFixedSide("star", true),
        [nameof(MotionEditor.AddEmojiRig)] = e => e.AddEmojiRig("star", "tail"),
        [nameof(MotionEditor.RemoveEmojiRig)] = e => e.RemoveEmojiRig("star", "body"),
        [nameof(MotionEditor.RenameEmojiRig)] = e => e.RenameEmojiRig("star", "body", "light"),
        [nameof(MotionEditor.MoveEmojiRig)] = e => e.MoveEmojiRig("star", "body", 1),
        [nameof(MotionEditor.SetEmojiRigPlace)] = e => e.SetEmojiRigPlace("star", "body", 2, 3, 4, 5),
        [nameof(MotionEditor.SetEmojiRigUpright)] = e => e.SetEmojiRigUpright("star", "body", true),
        [nameof(MotionEditor.SetEmojiRigImages)] = e => e.SetEmojiRigImages("star", "body", ["b.png", "a.png"]),
        [nameof(MotionEditor.LayEmojiImageFlips)] = e => e.LayEmojiImageFlips("star", "body", 1, 2, 2),
        [nameof(MotionEditor.LayEmojiMove)] = e => e.LayEmojiMove("star", ["body"], EmojiMove.PopIn, 0, 10),
        [nameof(MotionEditor.AddEmojiSpan)] = e => e.AddEmojiSpan("star", "extra", 10, 20),
        [nameof(MotionEditor.AddEmojiLifeSpan)] = e => e.AddEmojiLifeSpan("star", EmojiLifeRole.Out),
        [nameof(MotionEditor.SetEmojiSpan)] = e => e.SetEmojiSpan("star", "loop", 0, 8),
        [nameof(MotionEditor.RenameEmojiSpan)] = e => e.RenameEmojiSpan("star", "loop", "hold"),
        [nameof(MotionEditor.RemoveEmojiSpan)] = e => e.RemoveEmojiSpan("star", "loop"),
        [nameof(MotionEditor.SetEmojiLinks)] = e => e.SetEmojiLinks("star", null, null, null),
    };

    public static IEnumerable<object[]> Cases => Commands.Keys.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(Cases))]
    public void StructureRoundTripsWithoutWholeDocumentIo(string operation)
    {
        var e = Create();
        var doc = e.Document;
        var untouched = doc.Find("bow");
        var original = Read(e);
        var reference = Create();
        reference.Batch(MotionChangeKind.Document, () => Commands[operation](reference));
        Commands[operation](e);
        var final = Read(e);
        Assert.NotEqual(original, final);
        Assert.Equal(Read(reference), final);
        for (int i = 0; i < 2; i++)
        {
            e.Undo();
            Assert.False(e.CanUndo);
            Assert.Equal(original, Read(e));
            e.Redo();
            Assert.False(e.CanRedo);
            Assert.Equal(final, Read(e));
        }
        Assert.Equal((0, 0), e.SnapshotIo);
        Assert.Same(doc, e.Document);
        Assert.Same(untouched, doc.Find("bow"));
    }

    [Fact]
    public void AllEditingCommandsHaveADifferentialCase()
    {
        string[] lifecycle = [nameof(MotionEditor.Undo), nameof(MotionEditor.Redo), nameof(MotionEditor.Replace),
            nameof(MotionEditor.RecordExternal), nameof(MotionEditor.Batch), nameof(MotionEditor.KeyBatch),
            nameof(MotionEditor.AssetBatch), nameof(MotionEditor.BeginGesture), nameof(MotionEditor.BeginKeyGesture),
            nameof(MotionEditor.GestureChanged), nameof(MotionEditor.CancelGesture), nameof(MotionEditor.EndGesture),
            nameof(MotionEditor.TimesFor), nameof(MotionEditor.NextObjectId)];
        var actual = typeof(MotionEditor).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName).Select(m => m.Name).Except(lifecycle);
        var tested = Commands.Keys.Concat(KeyHistoryTests.Cases.Select(c => (string)c[0])).ToArray();
        Assert.Equal(85, tested.Length);
        Assert.Equal(tested.Order(), actual.Order());
    }

    [Fact]
    public void GroupedChangesRestoreGameDataAndReferencesAcrossLegacyHistory()
    {
        var doc = Fixtures.NodBowDocument();
        doc.Emojis.AddRange(EmojiExamples.Build().Document.Emojis);
        var e = new MotionEditor(doc);
        (string Json, string Motions, string Emojis, long State) ReadAll()
        {
            Assert.True(EmojiExport.TryExport(e.Document, null, out var emoji, out var problems), string.Join("\n", problems));
            var motions = MotionsJson.Write(e.Document.Motions.Select(m => MotionAssetCodec.ToClip(m)).ToList());
            return (Read(e), motions, emoji, e.StateId);
        }
        var steps = new List<(string, string, string, long)> { ReadAll() };
        e.SetDuration("emoji:star", 1.2f);
        steps.Add(ReadAll());
        e.AssetBatch(MotionChangeKind.Structure, () =>
        {
            e.AddClip("greet");
            e.AddClipRole("greet", "actor", "character", "s1");
            e.AddClipTrack("greet", "actor");
            e.AddClipBlock("greet", 0, "nod", 0);
            e.AddClipBlock("greet", 0, "bow", 0);
            e.RenameSceneObject(null, "s1", "lead");
            e.RenameMotion("nod", "wave");
            e.DuplicateEmoji("star", "sun");
            e.RenameEmoji("star", "moon");
            e.RenameEmojiRig("moon", "body", "orb");
            e.RenameEmojiSpan("moon", "hold", "stay");
            e.SetBuiltOn(Print(Node));
            e.SetRigSchemas("rig.json", "sha");
        });
        var clip = doc.FindClip("greet")!;
        Assert.Equal("lead", clip.Roles.Single().Object);
        Assert.Equal(new[] { "wave", "bow" }, clip.Tracks.Single().Blocks.Select(b => b.Motion));
        Assert.Equal("stay", doc.FindEmoji("moon")!.Hold);
        steps.Add(ReadAll());
        e.MakeClipBlockUnique("greet", 0, 0, "solo");
        steps.Add(ReadAll());
        e.AddKey("solo", Node, Position, Axis.Y, Fixtures.Key(.3f, -27));
        steps.Add(ReadAll());
        Assert.Equal((0, 0), e.SnapshotIo);
        e.Batch(MotionChangeKind.Document, () => e.SetBaseResolution("base.json"));
        steps.Add(ReadAll());
        e.RemoveEmoji("moon");
        steps.Add(ReadAll());
        e.RemoveMotion("solo");
        steps.Add(ReadAll());
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = steps.Count - 2; i >= 0; i--) { e.Undo(); Assert.Equal(steps[i], ReadAll()); }
            for (int i = 1; i < steps.Count; i++) { e.Redo(); Assert.Equal(steps[i], ReadAll()); }
        }
    }

    [Fact]
    public void FailedAssetEditRestoresAllOwnersAndKeepsRedo()
    {
        var e = Create();
        e.SetDuration("nod", 2);
        e.Undo();
        var original = Read(e);
        long revision = e.Revision;
        int pose = 1;
        Assert.Throws<InvalidOperationException>(() => e.AssetBatch(MotionChangeKind.Structure, () =>
        {
            e.RenameMotion("nod", "wave");
            e.RemoveClipRole("greet", "a");
            e.SetBuiltOn(Print(Node));
            e.RemoveEmojiRig("star", "body");
            e.DuplicateSceneObject(null, "s1");
            e.SetKeys("wave", Node, Position, Axis.X, [Fixtures.Key(.2f, 1)]);
            pose = 0;
            e.RecordExternal(() => pose = 1, () => pose = 0);
            throw new InvalidOperationException();
        }));
        Assert.Equal(1, pose);
        Assert.Equal(original, Read(e));
        Assert.Equal(revision, e.Revision);
        Assert.True(e.CanRedo);
        e.Redo();
        Assert.Equal(2, e.Document.Find("nod")!.Duration);
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void FailedReferenceReplayCompensatesFirstChangeAndCanRetry()
    {
        var e = Create();
        string original = Read(e);
        e.RenameMotion("nod", "wave");
        var block = e.Document.Clips[0].Tracks[0].Blocks[0];
        block.Motion = "outside";
        string unexpected = Read(e);
        Assert.Throws<InvalidOperationException>(e.Undo);
        Assert.Equal(unexpected, Read(e));
        Assert.True(e.CanUndo);
        Assert.False(e.CanRedo);
        block.Motion = "wave";
        e.Undo();
        Assert.Equal(original, Read(e));
    }

    [Fact]
    public void InputsAndCopiesDoNotShareWritableValues()
    {
        var e = Create();
        var print = Print(Node);
        e.SetBuiltOn(print);
        print.Rigs.Clear();
        Assert.Single(e.Document.BuiltOn!.Rigs);
        var before = Read(e);
        Assert.Throws<InvalidOperationException>(() => e.SplitMotion("nod", "part", c =>
        {
            c.Node = "changed";
            c.Y!.Keys.Clear();
            throw new InvalidOperationException();
        }, MotionChannelMode.Absolute));
        Assert.Equal(before, Read(e));
        e.SetObjectCharacter(null, "s1", "alice");
        e.SetObjectPortrait(null, "s1", "a.png");
        var copy = e.DuplicateSceneObject(null, "s1");
        Assert.Equal("alice", copy.Character);
        Assert.Equal("a.png", copy.Portrait);
        e.SetObjectCharacter(null, copy.Id, "bob");
        Assert.Equal("alice", e.Document.ActiveSceneAsset!.Find("s1")!.Character);
    }

    [Fact]
    public void ReimportAndNoOpReplacementKeepPreviousKeyTargets()
    {
        var e = Create();
        e.ImportClips([MotionAssetCodec.ToClip(e.Document.Find("nod")!)], true);
        e.SetDuration("nod", 1);
        string saved = Read(e);
        var state = e.StateId;
        e.ImportClips([MotionAssetCodec.ToClip(e.Document.Find("nod")!)], true);
        Assert.Equal(state, e.StateId);
        e.Undo();
        Assert.Equal(.6f, e.Document.Find("nod")!.Duration);
        e.Redo();
        Assert.Equal(saved, Read(e));
        Assert.Equal((0, 0), e.SnapshotIo);
    }
}
