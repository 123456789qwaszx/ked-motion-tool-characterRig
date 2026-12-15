using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Tests;

public sealed class MixedHistoryTests
{
    private static readonly CurveRef Y = new("CharacterPortrait_Track_Move", ChannelKind.Position, Axis.Y);
    private static MotionEditor Create() => new(Fixtures.NodBowDocument());

    [Fact]
    public void ReplayAcrossRenameRestoresReferencesSelectionAndState()
    {
        var setup = Create();
        setup.AddClip("greet");
        setup.AddClipRole("greet", "a", "character", "s1");
        setup.AddClipTrack("greet", "a");
        setup.AddClipBlock("greet", 0, "nod", 0);
        var e = new MotionEditor(setup.Document);
        var selection = new KeySelection();
        selection.Set([new KeyRef(Y, 1)]);
        (string, long, int) Read() => (MotionDocumentJson.Write(e.Document), e.StateId, selection.Single().Index);

        var initial = Read();
        e.SetDuration("nod", 1);
        var longer = Read();
        e.RenameMotion("nod", "wave");
        var renamed = Read();
        selection.EditAndSelect(e, "wave", () => e.Document.Find("wave"), () =>
        {
            e.SetKeys("wave", Y.Node, Y.Kind, Y.Axis, [Fixtures.Key(0, 0), Fixtures.Key(.5f, 4), Fixtures.Key(1, 0)]);
            return [new KeyRef(Y, 2)];
        });
        var selected = Read();
        e.UpdateKey("wave", Y.Node, Y.Kind, Y.Axis, 2, Fixtures.Key(.9f, -1));
        var final = Read();

        for (int cycle = 0; cycle < 3; cycle++)
        {
            foreach (var expected in new[] { selected, renamed, longer, initial })
            {
                e.Undo();
                Assert.Equal(expected, Read());
            }
            Assert.False(e.CanUndo);
            foreach (var expected in new[] { longer, renamed, selected, final })
            {
                e.Redo();
                Assert.Equal(expected, Read());
            }
            Assert.False(e.CanRedo);
        }
    }

    [Fact]
    public void LocalChangesPreserveOtherMotionsAndNormalizedTangentsWithoutSnapshots()
    {
        var e = Create();
        var doc = e.Document;
        var other = doc.Find("bow");
        string Read() => MotionDocumentJson.Write(e.Document);
        var original = Read();
        e.SetDuration("nod", 1);
        KeyAsset Linear(float t, float v) => new() { T = t, V = v, Tangent = TangentMode.Linear };
        e.SetKeysMany("nod", [(Y, new[] { Linear(0, 0), Linear(.3f, 2), Linear(.6f, 6) })]);
        var linear = Read();
        var input = new KeyAsset { T = .4f, V = 8, Tangent = TangentMode.Free, Broken = true, InTangent = 3, OutTangent = -5 };
        e.UpdateKey("nod", Y.Node, Y.Kind, Y.Axis, 1, input);
        var free = Read();
        input.V = 999;
        e.SetKeys("nod", Y.Node, Y.Kind, Y.Axis, []);
        Assert.Null(Y.Resolve(doc.Find("nod")!));
        e.Undo();
        Assert.Equal(free, Read());
        e.Undo();
        Assert.Equal(linear, Read());
        e.Undo();
        e.Undo();
        Assert.Equal(original, Read());
        e.Redo();
        e.Redo();
        e.Redo();
        Assert.Equal(free, Read());
        e.Redo();
        Assert.Null(Y.Resolve(doc.Find("nod")!));
        Assert.Same(doc, e.Document);
        Assert.Same(other, doc.Find("bow"));
        Assert.Equal(0, e.SnapshotCount);
    }

    [Fact]
    public void EmojiImageKeepsSteppedKeysAcrossRename()
    {
        var e = Create();
        string name = e.AddEmoji("star").Timeline.Name;
        const string node = "body/EmojiRig_Image";
        e.AddChannel(name, node, ChannelKind.Image);
        e.SetKeys(name, node, ChannelKind.Image, Axis.X, [Fixtures.Key(0, 1)]);
        e.RenameEmoji("star", "spark");
        string expected = MotionDocumentJson.Write(e.Document);
        e.Undo();
        e.Undo();
        Assert.Null(e.Document.Find(name)!.FindChannel(node, ChannelKind.Image)!.X);
        e.Redo();
        Assert.Equal(TangentMode.Step, e.Document.Find(name)!.FindChannel(node, ChannelKind.Image)!.X!.Keys.Single().Tangent);
        e.Redo();
        Assert.Equal(expected, MotionDocumentJson.Write(e.Document));
    }

    [Fact]
    public void SameContentBatchKeepsIdentityButDetachedTargetOrChangedKeyRejectsReplay()
    {
        var e = Create();
        e.SetKeyValues("nod", [new KeyRef(Y, 1)], _ => 42);
        long state = e.StateId;
        var motions = e.Document.Motions;
        e.SnapshotBatch(MotionChangeKind.Structure, () => motions[0] = MotionTransforms.Copy(motions[0]));
        Assert.Equal(state, e.StateId);
        var original = motions[0];
        motions[0] = MotionTransforms.Copy(original);
        Assert.Throws<InvalidOperationException>(e.Undo);
        motions[0] = original;
        Y.Resolve(original)!.Keys[1].V = 5;
        Assert.Throws<InvalidOperationException>(e.Undo);
        Assert.False(e.IsRestoring);
        Assert.False(e.CanRedo);
        Assert.Equal(state, e.StateId);
        Y.Resolve(original)!.Keys[1].V = 42;
        e.Undo();
        Assert.Equal(-18f, Y.Resolve(original)!.Keys[1].V);
        Assert.False(e.CanUndo);
    }

    [Fact]
    public void InvalidInputAndSelectionOnlyEditsDoNotDiscardRedo()
    {
        var e = Create();
        e.SetDuration("nod", 2);
        long future = e.StateId;
        e.Undo();
        var original = MotionDocumentJson.Write(e.Document);
        var selection = new KeySelection();
        selection.EditAndSelect(e, "nod", () => e.Document.Find("nod"), () => [new KeyRef(Y, 1)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => e.SetDuration("nod", float.NaN));
        Assert.Throws<ArgumentException>(() => e.SetKeys("nod", Y.Node, Y.Kind, Y.Axis, [Fixtures.Key(0, float.PositiveInfinity)]));
        Assert.Throws<InvalidOperationException>(() => e.SetKeyValues("nod", selection, k =>
        {
            k.V = 100;
            throw new InvalidOperationException();
        }));
        Assert.False(e.CanUndo);
        Assert.Equal(original, MotionDocumentJson.Write(e.Document));
        e.Redo();
        Assert.Equal(future, e.StateId);
        e.Undo();
        e.SetDuration("nod", 3);
        Assert.NotEqual(future, e.StateId);
        Assert.False(e.CanRedo);
    }

    [Fact]
    public void RecreatingTheSameNameDoesNotRedirectOlderHistory()
    {
        var e = Create();
        string initial = MotionDocumentJson.Write(e.Document);
        e.SetDuration("nod", 1);
        e.RemoveMotion("nod");
        e.AddMotion("nod", "character", 2);
        e.SetDuration("nod", 3);
        string final = MotionDocumentJson.Write(e.Document);
        for (int i = 0; i < 4; i++) e.Undo();
        Assert.Equal(initial, MotionDocumentJson.Write(e.Document));
        for (int i = 0; i < 4; i++) e.Redo();
        Assert.Equal(final, MotionDocumentJson.Write(e.Document));
    }

    [Fact]
    public void EmptyAxisRoundTripsAndAmbiguousChannelFailsBeforeWriting()
    {
        var e = Create();
        var motion = e.Document.Find("nod")!;
        var channel = motion.FindChannel(Y.Node, Y.Kind)!;
        channel.X = new ComponentCurve();
        e.SetKeys("nod", Y.Node, Y.Kind, Axis.X, []);
        Assert.Null(channel.X);
        e.Undo();
        Assert.Empty(channel.X!.Keys);
        motion.Channels.Add(new ChannelAsset { Node = Y.Node, Kind = Y.Kind });
        Assert.Throws<InvalidOperationException>(() => e.SetKeys("nod", Y.Node, Y.Kind, Axis.Y, []));
        Assert.Equal(3, channel.Y!.Keys.Count);
        Assert.True(e.CanRedo);
    }

    [Fact]
    public void CancelAndRollbackKeepThePriorLocalEntryUsable()
    {
        var e = Create();
        e.SetDuration("nod", 2);
        var state = e.StateId;
        void Edit() => e.AssetBatch(MotionChangeKind.Keys, () =>
        {
            e.SetDuration("nod", 4);
            e.SetKeys("nod", Y.Node, Y.Kind, Y.Axis, []);
        });
        e.BeginGesture(MotionChangeKind.Keys);
        Edit();
        e.GestureChanged();
        e.CancelGesture();
        Assert.Throws<InvalidOperationException>(() => e.AssetBatch(MotionChangeKind.Keys, () =>
        {
            Edit();
            throw new InvalidOperationException();
        }));
        Assert.Equal(state, e.StateId);
        Assert.Equal(1, e.Revision);
        Assert.Equal(3, Y.Resolve(e.Document.Find("nod")!)!.Keys.Count);
        e.Undo();
        Assert.Equal(.6f, e.Document.Find("nod")!.Duration);
    }
}
