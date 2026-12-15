using Mt.Authoring.Editing;
using Mt.Authoring.Model;
using Mt.Authoring.Serialization;

namespace Mt.Authoring.Tests;

public class HistoryStabilityTests
{
    [Fact]
    public void FailedBatchRevertsBothDocumentAndExternalChanges()
    {
        var editor = new MotionEditor(new MotionDocument());
        int pose = 0;
        Assert.Throws<InvalidOperationException>(() => editor.AssetBatch(MotionChangeKind.Keys, () =>
        {
            editor.AddMotion("a", "character", 1);
            pose = 1;
            editor.RecordExternal(() => pose = 0, () => pose = 1);
            pose = 2;
            editor.RecordExternal(() => pose = 1, () => pose = 2);
            throw new InvalidOperationException();
        }));
        Assert.Null(editor.Document.Find("a"));
        Assert.Equal(0, pose);
        Assert.False(editor.CanUndo);
        Assert.Equal(0, editor.Revision);
    }

    [Fact]
    public void FailedReplayCanBeRetried()
    {
        var editor = new MotionEditor(new MotionDocument());
        bool fail = true;
        int pose = 1;
        editor.AssetBatch(MotionChangeKind.Keys, () =>
        {
            editor.AddMotion("a", "character", 1);
            editor.RecordExternal(() => { if (fail) throw new InvalidOperationException(); }, () => { });
            editor.RecordExternal(() => pose = 0, () => pose = 1);
        });
        Assert.Throws<InvalidOperationException>(editor.Undo);
        Assert.True(editor.CanUndo);
        Assert.False(editor.CanRedo);
        Assert.False(editor.IsRestoring);
        Assert.NotNull(editor.Document.Find("a"));
        Assert.Equal(1, pose);
        Assert.Equal(1, editor.Revision);
        fail = false;
        editor.Undo();
        Assert.Null(editor.Document.Find("a"));
        Assert.Equal(0, pose);
        editor.Redo();
        Assert.Equal(1, pose);
    }

    [Fact]
    public void ReplaceClosesGestureAndStartsFreshHistory()
    {
        var editor = new MotionEditor(new MotionDocument());
        editor.BeginGesture(MotionChangeKind.Keys);
        editor.AddMotion("old", "character", 1);
        editor.Replace(new MotionDocument());
        Assert.False(editor.InGesture);
        editor.EndGesture();
        Assert.False(editor.CanUndo);
        editor.AddMotion("new", "character", 1);
        editor.Undo();
        Assert.Null(editor.Document.Find("old"));
        Assert.Null(editor.Document.Find("new"));
    }

    [Fact]
    public void CancelRestoresPendingPoseWithoutDiscardingRedo()
    {
        var editor = new MotionEditor(new MotionDocument());
        editor.AddMotion("a", "character", 1);
        editor.SetDuration("a", 3);
        editor.Undo();
        long revision = editor.Revision;
        int pose = 7;
        editor.BeginGesture(MotionChangeKind.Keys);
        editor.SetDuration("a", 2);
        pose = 0;
        editor.RecordExternal(() => pose = 7, () => pose = 0);
        editor.GestureChanged();
        editor.CancelGesture();
        editor.EndGesture();
        Assert.Equal(revision, editor.Revision);
        Assert.Equal(7, pose);
        Assert.Equal(1f, editor.Document.Find("a")!.Duration);
        editor.Redo();
        Assert.Equal(3f, editor.Document.Find("a")!.Duration);
    }

    [Fact]
    public void HistoryCapAndRoundTripRemainStable()
    {
        var editor = new MotionEditor(new MotionDocument());
        editor.AddMotion("a", "character", 1);
        for (int i = 2; i <= 250; i++) editor.SetDuration("a", i);
        string expected = MotionDocumentJson.Write(editor.Document);
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 0; i < 200; i++) editor.Undo();
            Assert.False(editor.CanUndo);
            Assert.Equal(50f, editor.Document.Find("a")!.Duration);
            for (int i = 0; i < 200; i++) editor.Redo();
            Assert.False(editor.CanRedo);
            Assert.Equal(expected, MotionDocumentJson.Write(editor.Document));
        }
    }
}
