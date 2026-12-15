using Avalonia.Controls;
using Avalonia.Threading;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    [Fact]
    public void ClipKeyMoveKeepsSceneTreeAndUpdatesPoseAndTicks() => InEditor(w =>
    {
        PlaceNod(w);
        w.ChooseWorkspace(WorkspaceKind.Graph);
        w.Viewport.ScrubTo(9d / 30); // 블록 3f + 모션 6f
        w.Graph.Selection.Set([new KeyRef(Body, 1)]);
        Dispatcher.UIThread.RunJobs();
        var tree = Assert.IsType<TreeView>(w.Hierarchy);
        var root = Assert.IsType<TreeViewItem>(tree.Items[0]);
        var before = w.ControllerValueText("body", Axis.Y);
        var block = w.Timeline.SelectedBlock;
        var offset = w.BlockContext.Offset;
        w.MoveKeyTime("+=1f");
        Dispatcher.UIThread.RunJobs();
        Assert.Same(root, tree.Items[0]);
        Assert.Equal(block, w.Timeline.SelectedBlock);
        Assert.Equal(offset, w.BlockContext.Offset);
        Assert.Equal(6d / 30, w.Graph.CurrentTime, 5);
        Assert.Equal(7f / 30, BodyKeys(w)[1].T, 5);
        Assert.Contains(w.Viewport.ContextKeyTimes(), t => Math.Abs(t - 10d / 30) < 1e-5);
        var after = w.ControllerValueText("body", Axis.Y);
        Assert.NotEqual(before, after);
        w.Session.Editor.Undo();
        Assert.Equal(before, w.ControllerValueText("body", Axis.Y));
        w.Session.Editor.Redo();
        Assert.Equal(after, w.ControllerValueText("body", Axis.Y));
    });

    [Fact]
    public void SelectionScrubAndHistoryRefreshTweenWithCurrentNeighbors() => InEditor(w =>
    {
        w.OpenTweenFromForm();
        w.Graph.Selection.Set([new KeyRef(Body, 1)]);
        w.Viewport.ScrubTo(3d / 30);
        Assert.Contains("3fr에", w.TweenNote);
        Assert.Contains("뒤 키 6fr", w.TweenNote);
        w.MoveKeyTime("+=1f");
        Assert.Contains("뒤 키 7fr", w.TweenNote);
        w.Session.Editor.Undo();
        Assert.Contains("뒤 키 6fr", w.TweenNote);
        w.Session.Editor.Redo();
        Assert.Contains("뒤 키 7fr", w.TweenNote);
        w.CloseTweenFromForm();
    });

    [Fact]
    public void ClosedDocumentCannotRefreshCurrentTree() => InEditor(w =>
    {
        var old = w.Session.Editor;
        w.Session.New();
        Dispatcher.UIThread.RunJobs();
        var tree = Assert.IsType<TreeView>(w.Hierarchy);
        var root = Assert.IsType<TreeViewItem>(tree.Items[0]);
        old.SetDuration("nod", 2);
        Assert.Same(root, tree.Items[0]);
        w.AddPresetFromForm("nod");
        Assert.NotNull(w.Graph.Motion);
    });
}
