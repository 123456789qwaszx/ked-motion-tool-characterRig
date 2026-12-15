using Ked.Presentation.Core;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Tests;

public sealed class KeyHistoryTests
{
    private const string Node = "CharacterPortrait_Track_Move";
    private const ChannelKind Position = ChannelKind.Position;
    private static readonly CurveRef Y = new(Node, Position, Axis.Y);
    private static readonly CurveRef X = Y with { Axis = Axis.X };
    private static readonly KeyRef Middle = new(Y, 1);
    private static MotionEditor Create() => new(Fixtures.NodBowDocument());
    private static string Read(MotionEditor editor) => MotionDocumentJson.Write(editor.Document);

    private static readonly Dictionary<string, Action<MotionEditor>> Commands = new()
    {
        [nameof(MotionEditor.SetKeys)] = e => e.SetKeys("nod", Node, Position, Axis.Y, []),
        [nameof(MotionEditor.SetKeysMany)] = e => e.SetKeysMany("nod", [(X, new[] { Fixtures.Key(0, 7) }), (Y, Array.Empty<KeyAsset>())]),
        [nameof(MotionEditor.SetKeyValues)] = e => e.SetKeyValues("nod", [Middle], k => k.V + 1),
        [nameof(MotionEditor.SetTangentMode)] = e => e.SetTangentMode("nod", [Middle], TangentMode.Linear),
        [nameof(MotionEditor.SetBroken)] = e => e.SetBroken("nod", [Middle], true),
        [nameof(MotionEditor.SetTangents)] = e => e.SetTangents("nod", Middle, 4, -2),
        [nameof(MotionEditor.AddKey)] = e => e.AddKey("nod", Node, Position, Axis.Y, Fixtures.Key(.3f, 4)),
        [nameof(MotionEditor.UpdateKey)] = e => e.UpdateKey("nod", Node, Position, Axis.Y, 1, Fixtures.Key(.7f, -9)),
        [nameof(MotionEditor.RemoveKeys)] = e => e.RemoveKeys("nod", [Middle]),
        [nameof(MotionEditor.RemoveKeysAt)] = e => e.RemoveKeysAt("bow", .4),
        [nameof(MotionEditor.MoveKeys)] = e => e.MoveKeys("nod", [Middle], .4f),
        [nameof(MotionEditor.ScaleKeys)] = e => e.ScaleKeys("nod", [Middle], 0, .5f),
        [nameof(MotionEditor.DuplicateKeys)] = e => e.DuplicateKeys("nod", [Middle], .1f),
        [nameof(MotionEditor.ShiftKeysAfter)] = e => e.ShiftKeysAfter("bow", .1f, .1f),
        [nameof(MotionEditor.TransformKeys)] = e => e.TransformKeys("nod", [Middle], KeyOperation.Amplitude, 2),
        [nameof(MotionEditor.KeyComponents)] = e => e.KeyComponents("nod", Node, Position, .3f, [(Axis.X, 7), (Axis.Y, 9)], TangentMode.Auto),
        [nameof(MotionEditor.KeyPose)] = e => e.KeyPose("nod", .2f,
            [("a", Position, [(Axis.X, 7), (Axis.Y, 9)]), ("b", ChannelKind.Scale, [(Axis.Y, 2)])], TangentMode.Auto),
        [nameof(MotionEditor.PasteKeys)] = e => e.PasteKeys("bow", KeyClipboard.Copy(e.Document.Find("nod")!, [Middle])!, .1f,
            targets: [X, Y, new CurveRef("other", Position, Axis.Z)]),
        [nameof(MotionEditor.TweenKeys)] = e => e.TweenKeys("nod", [X, Y], .1f, .8, TangentMode.Auto),
    };

    public static IEnumerable<object[]> Cases => Commands.Keys.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(Cases))]
    public void KeyCommandsMatchSnapshotBatchInBothDirections(string command)
    {
        var e = Create();
        var baseline = Create();
        var original = Read(e);
        var doc = e.Document;
        baseline.SnapshotBatch(MotionChangeKind.Keys, () => Commands[command](baseline));
        Commands[command](e);
        string expected = Read(baseline);
        Assert.NotEqual(original, expected);
        Assert.Equal(expected, Read(e));
        Assert.Equal(1, e.Revision);
        for (int pass = 0; pass < 2; pass++)
        {
            baseline.Undo();
            e.Undo();
            Assert.Equal(original, Read(e));
            Assert.Equal(Read(baseline), Read(e));
            Assert.False(e.CanUndo);
            baseline.Redo();
            e.Redo();
            Assert.Equal(expected, Read(e));
            Assert.Equal(Read(baseline), Read(e));
            Assert.False(e.CanRedo);
        }
        Assert.Same(doc, e.Document);
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void FirstKeyGroupsPreviewModeNewChannelsAndExternalPose()
    {
        var e = Create();
        int pose = 7;
        string original = Read(e);
        e.KeyBatch(() =>
        {
            e.SetPreviewMode("nod", MotionChannelMode.Absolute);
            Commands[nameof(MotionEditor.KeyPose)](e);
            e.KeyBatch(() => e.KeyComponents("nod", "a", Position, .2f, [(Axis.X, 12)], TangentMode.Auto));
            pose = 0;
            e.RecordExternal(() => pose = 7, () => pose = 0);
        });
        string final = Read(e);
        e.Undo();
        Assert.Equal(original, Read(e));
        Assert.Equal(7, pose);
        Assert.False(e.CanUndo);
        e.Redo();
        Assert.Equal(final, Read(e));
        Assert.Equal(0, pose);
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void FailedReplayRestoresAlreadyAppliedCurvesAndCanRetry()
    {
        var e = Create();
        string original = Read(e);
        bool fail = true;
        e.KeyBatch(() =>
        {
            e.KeyComponents("nod", Node, Position, .3f, [(Axis.X, 7), (Axis.Y, 8)], TangentMode.Auto);
            Commands[nameof(MotionEditor.KeyPose)](e);
            e.RecordExternal(() => { if (fail) throw new InvalidOperationException(); }, () => { });
        });
        var committed = Read(e);
        var motion = e.Document.Find("nod")!;
        Middle.Resolve(motion)!.V = 99;
        string invalid = Read(e);
        Assert.Throws<InvalidOperationException>(e.Undo);
        Assert.Equal(invalid, Read(e));
        Middle.Resolve(motion)!.V = 8;
        Assert.Throws<InvalidOperationException>(e.Undo);
        Assert.Equal(committed, Read(e));
        Assert.False(e.CanRedo);
        Assert.Equal(1, e.Revision);
        fail = false;
        e.Undo();
        Assert.Equal(original, Read(e));
        e.Redo();
        Assert.Equal(committed, Read(e));
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void FailedPasteAndInvalidBatchKeepRedoAndDoNotLeavePartialChannels()
    {
        var e = Create();
        Commands[nameof(MotionEditor.MoveKeys)](e);
        e.Undo();
        string original = Read(e);
        int calls = 0;
        var clipboard = KeyClipboard.Copy(e.Document.Find("nod")!, [Middle])!;
        Assert.Throws<InvalidOperationException>(() => e.PasteKeys("bow", clipboard, .1f,
            t => ++calls == 2 ? throw new InvalidOperationException() : t, [X, Y]));
        Assert.Equal(original, Read(e));
        Assert.Throws<ArgumentException>(() => e.KeyBatch(() =>
        {
            Commands[nameof(MotionEditor.KeyPose)](e);
            e.SetTangents("nod", Middle, 1, float.NaN);
        }));
        Assert.Throws<InvalidOperationException>(() => e.KeyBatch(() =>
        {
            Commands[nameof(MotionEditor.RemoveKeys)](e);
            e.RemoveMotion("nod");
        }));
        Assert.Equal(original, Read(e));
        Assert.True(e.CanRedo);
        Assert.False(e.CanUndo);
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void CaughtNestedFailureAbortsTheEntireKeyOperation()
    {
        var e = Create();
        string original = Read(e);
        Assert.Throws<InvalidOperationException>(() => e.KeyBatch(() =>
        {
            Commands[nameof(MotionEditor.KeyPose)](e);
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                e.KeyComponents("nod", "missing", Position, 0, [((Axis)99, 1)], TangentMode.Auto));
        }));
        Assert.Equal(original, Read(e));
        Assert.False(e.CanUndo);
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void TweenPreviewCancelAndCommitUseTheOriginalAxesOnce()
    {
        var e = Create();
        Commands[nameof(MotionEditor.AddKey)](e);
        e.Undo();
        long revision = e.Revision;
        string original = Read(e);
        foreach (bool cancel in new[] { true, false })
        {
            e.BeginKeyGesture();
            foreach (double bias in new[] { .2, .4, .7, .9 })
            {
                e.TweenKeys("nod", [X, Y], .15f, bias, TangentMode.Auto);
                e.GestureChanged();
                Assert.Equal(revision, e.Revision);
            }
            if (cancel)
            {
                e.CancelGesture();
                Assert.Equal(original, Read(e));
                Assert.True(e.CanRedo);
                continue;
            }
            e.EndGesture();
            Assert.False(e.CanRedo);
            Assert.Equal(revision + 1, e.Revision);
            string final = Read(e);
            e.Undo();
            Assert.Equal(original, Read(e));
            e.Redo();
            Assert.Equal(final, Read(e));
        }
        Assert.Equal((0, 0), e.SnapshotIo);
    }

    [Fact]
    public void EmojiFlipsAndMovesRestoreTimelineOrderAndSteppedKeys()
    {
        var setup = Create();
        setup.AddEmoji("star");
        setup.AddEmojiRig("star", "body", ["a.png", "b.png"]);
        var e = new MotionEditor(setup.Document);
        var original = Read(e);
        e.LayEmojiImageFlips("star", "body", 0, 3, 5);
        var flipped = Read(e);
        e.LayEmojiMove("star", ["body", ""], EmojiMove.PopIn, 0, 10);
        var final = Read(e);
        e.Undo();
        Assert.Equal(flipped, Read(e));
        e.Undo();
        Assert.Equal(original, Read(e));
        e.Redo();
        e.Redo();
        Assert.Equal(final, Read(e));
        Assert.Equal((0, 0), e.SnapshotIo);
    }
}
