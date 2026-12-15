using Mt.App.Views;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;
using Mt.Authoring.Rig;

namespace Mt.App.Tests;

public class InvalidationTests
{
    private static readonly CurveRef Y = new("CharacterPortrait_Track_Move", ChannelKind.Position, Axis.Y);

    [Fact]
    public void UnrelatedConversionsAndSceneTreeSurviveEditAndReplay() => HeadlessUi.Run(() =>
    {
        var e = TestDocuments.Nod();
        var copy = e.DuplicateMotion("nod");
        var first = e.Document.Find("nod")!;
        var other = e.Document.Find(copy)!;
        var cache = new MotionPreviewCache(e);
        var view = new ViewportView();
        view.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
        view.Bind(e, "nod");
        int builds = view.TemplateBuildCount;
        var initial = cache.Get(first);
        var unused = cache.Get(other);
        var times = e.TimesFor(first);
        var otherTimes = e.TimesFor(other);
        MotionChangedEventArgs? message = null;
        e.Changed += (_, args) => message = args;
        e.UpdateKey("nod", Y.Node, Y.Kind, Y.Axis, 1, TestDocuments.Key(.3f, 47));
        Assert.False(Assert.Single(message!.Updates!).TimesChanged);
        Assert.Same(times, e.TimesFor(first));
        Assert.NotSame(initial, cache.Get(first));
        e.UpdateKey("nod", Y.Node, Y.Kind, Y.Axis, 1, TestDocuments.Key(.4f, 47));
        Assert.True(Assert.Single(message!.Updates!).TimesChanged);
        Assert.Contains(.4f, e.TimesFor(first));
        cache.Get(first);
        e.Undo();
        Assert.Contains(.3f, e.TimesFor(first));
        cache.Get(first);
        e.Redo();
        Assert.Contains(.4f, e.TimesFor(first));
        cache.Get(first);
        Assert.Same(unused, cache.Get(other));
        Assert.Equal(6, cache.ConversionCount);
        Assert.Same(otherTimes, e.TimesFor(other));
        Assert.Equal(builds, view.TemplateBuildCount);
        e.SetObjectVisible(null, "s1", false);
        Assert.True(view.TemplateBuildCount > builds);
        Assert.Same(unused, cache.Get(other));
    });

    [Fact]
    public void PublicGestureAndNestedCommandsDoNotCaptureDocuments()
    {
        var e = TestDocuments.Nod();
        long state = e.StateId;
        e.BeginGesture(MotionChangeKind.Structure);
        e.AssetBatch(MotionChangeKind.Metadata, () =>
        {
            e.SetDuration("nod", 1);
            e.AddMotion("copy", "character", 2);
        });
        e.GestureChanged();
        e.CancelGesture();
        Assert.Equal(state, e.StateId);
        Assert.Null(e.Document.Find("copy"));
        e.BeginGesture(MotionChangeKind.Metadata);
        e.SetDuration("nod", 1);
        e.EndGesture();
        e.Undo();
        e.Redo();
        Assert.Equal((0, 0), e.SnapshotIo);
        Assert.Null(typeof(MotionEditor).GetMethod("SnapshotBatch"));
        Assert.Null(typeof(MotionEditor).GetMethod("BeginSnapshotGesture"));
    }
}
