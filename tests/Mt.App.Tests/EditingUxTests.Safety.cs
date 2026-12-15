using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    private static (float T, float V)[] BodyKeys(MainWindow w) =>
        Body.Resolve(w.Graph.Motion!)!.Keys.Select(k => (k.T, k.V)).ToArray();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectAndDeleteRespectLocks(bool graph) => InEditor(w =>
    {
        w.ChooseWorkspace(graph ? WorkspaceKind.Graph : WorkspaceKind.Timing);
        w.Graph.SetVisibleAll(_ => true);
        w.SharedFlags.SetLocked(Body, true);
        Dispatcher.UIThread.RunJobs();
        Control panel = graph ? w.Graph : w.Dope;
        panel.Focus();
        var original = BodyKeys(w);
        var revision = w.Session.Editor.Revision;
        w.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        Assert.Equal(3, w.Graph.Selection.Count);
        Assert.DoesNotContain(w.Graph.Selection, k => k.Curve == Body);
        var other = w.Graph.Selection.First().Curve;
        w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Equal(original, BodyKeys(w));
        Assert.Null(other.Resolve(w.Graph.Motion!));
        Assert.Equal(revision + 1, w.Session.Editor.Revision);
        w.Session.Editor.Undo();
        Assert.Equal(3, other.Resolve(w.Graph.Motion!)!.Keys.Count);
        Assert.Equal(original, BodyKeys(w));
    });

    [Fact]
    public void LockedAxisSurvivesPasteTweenAndAutoKey() => InEditor(w =>
    {
        var x = new CurveRef(Body.Node, Body.Kind, Axis.X);
        foreach (float t in new[] { 0f, .5f })
            w.Session.Editor.KeyComponents("nod", x.Node, x.Kind, t, new[] { (Axis.X, t * 60) }, TangentMode.Auto);
        w.Viewport.ScrubTo(0);
        w.CopyKeysAtCurrentTime();
        w.OutlinerClick(Body, false);
        w.SharedFlags.SetLocked(x, true);
        w.Viewport.ScrubTo(8d / 30);
        w.OpenTweenFromForm();
        w.PressTweenButtonFromForm(50);
        w.CloseTweenFromForm();
        Assert.Equal(4, BodyKeys(w).Length);
        Assert.Equal(2, x.Resolve(w.Graph.Motion!)!.Keys.Count);
        w.Viewport.ScrubTo(9d / 30);
        w.PasteKeysAtCurrentTime();
        w.SetAutoKeyFromStrip(true);
        w.Viewport.SetComponent(x.Node, x.Kind, x.Axis, 45);
        w.RemoveComponentFromOutliner(x);
        Assert.Equal(2, x.Resolve(w.Graph.Motion!)!.Keys.Count);
        Assert.Equal(5, BodyKeys(w).Length);
    });

    [Fact]
    public void TweenKeepsUnrelatedPendingAxes() => InEditor(w =>
    {
        w.SetAutoKeyFromStrip(false);
        var v = w.Viewport;
        v.SetComponents(Body.Node, Body.Kind, new[] { (Axis.X, 35f), (Axis.Y, 12f) });
        w.OpenTweenFromForm();
        w.PressTweenButtonFromForm(50);
        w.CloseTweenFromForm();
        Assert.Equal(1, v.PendingAxisCount);
        Assert.Equal(35f, v.ComponentValue(Body.Node, Body.Kind, Axis.X));
        Assert.False(v.IsPending(Body.Node, Body.Kind, Axis.Y));
        w.Session.Editor.Undo();
        Assert.Equal(2, v.PendingAxisCount);
        w.Session.Editor.Redo();
        Assert.Equal(1, v.PendingAxisCount);
    });

    [Fact]
    public void MixedSummaryAndTimeSliderEditOnlyUnlockedAxes() => InEditor(w =>
    {
        var x = Body with { Axis = Axis.X };
        w.Session.Editor.KeyComponents("nod", x.Node, x.Kind, .2f, new[] { (x.Axis, 20f) }, TangentMode.Auto);
        w.ChooseWorkspace(WorkspaceKind.Timing);
        w.SharedFlags.SetLocked(Body, true);
        Dispatcher.UIThread.RunJobs();
        var before = BodyKeys(w);
        var d = w.Dope;
        int row = d.Rows.ToList().FindIndex(r => r.Node == Body.Node && r.Level == DopeRowLevel.Node);
        Point point = d.TranslatePoint(new Point(d.XAtTime(.2), d.RowRect(row).Center.Y), w)!.Value;
        w.MouseDown(point, MouseButton.Left);
        w.MouseUp(point, MouseButton.Left);
        Assert.Equal(x, Assert.Single(d.Selection).Curve);
        d.MoveSelection(1d / 30);
        Assert.Equal(7f / 30, x.Resolve(w.Graph.Motion!)!.Keys[0].T, 5);
        w.TimeSlider.SelectedRange = (0, .5);
        Assert.True(w.TimeSlider.DeleteScopeKeys());
        Assert.Null(x.Resolve(w.Graph.Motion!));
        Assert.Equal(before, BodyKeys(w));
        w.Session.Editor.Undo();
        Assert.Equal(7f / 30, x.Resolve(w.Graph.Motion!)!.Keys[0].T, 5);
    });

    private static void PlaceNod(MainWindow w)
    {
        w.AddClipFromForm();
        w.Viewport.SelectedObjectId = "s1";
        w.AddClipRoleFromForm();
        w.Timeline.PlaceMotion(0, "nod", .1);
        w.Timeline.Select((0, 0));
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void ClipCommandsUseDisplayedCycleAndRejectOutsideBlock() => InEditor(w =>
    {
        PlaceNod(w);
        w.UpdateSelectedClipBlock(b => b.Repeat = 2);
        var original = BodyKeys(w);
        var revision = w.Session.Editor.Revision;
        w.Viewport.ScrubTo(6d / 30);
        w.Graph.Focus();
        w.KeyPressQwerty(PhysicalKey.F, RawInputModifiers.Shift);
        Assert.Equal(original, BodyKeys(w));
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 1) });
        w.Graph.CopySelection();
        w.Viewport.ScrubTo(0);
        w.Graph.InsertKeyAtCurrentTime();
        w.Graph.Paste();
        w.Dope.Paste();
        w.ClearKeysAtCurrentTime();
        w.AddInbetween();
        Assert.Equal(revision, w.Session.Editor.Revision);
        w.Viewport.ScrubTo(24d / 30); // 두 번째 바퀴 6f
        w.Graph.CurrentTime = 0; // 반복 경계는 앞 회차의 끝
        Assert.Equal(.5, w.Graph.CurrentTime, 5);
        Assert.Equal(.5, w.Dope.CurrentTime, 5);
        w.Viewport.ScrubTo(24d / 30);
        w.CopyKeysAtCurrentTime();
        w.ClearKeysAtCurrentTime();
        Assert.Equal(2, BodyKeys(w).Length);
        w.Session.Editor.Undo();
        w.Viewport.ScrubTo(26d / 30);
        w.PasteKeysAtCurrentTime();
        Assert.Equal(8f / 30, BodyKeys(w)[2].T, 5);
        Assert.Equal(-18f, BodyKeys(w)[2].V);
        w.Session.Editor.Undo();
        w.Viewport.ScrubTo(21d / 30);
        w.RemoveInbetween();
        Assert.Equal(5f / 30, BodyKeys(w)[1].T, 5);
        w.Session.Editor.Undo();
        Assert.Equal(original, BodyKeys(w));
    });

    [Fact]
    public void ClipDisablesTweenEvenWithSelectedBlock() => InEditor(w =>
    {
        PlaceNod(w);
        w.Viewport.ScrubTo(9d / 30);
        w.Viewport.SelectedNode = Body.Node;
        w.OpenTweenFromForm();
        Dispatcher.UIThread.RunJobs();
        var button = w.TweenWindow!.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "50");
        Assert.False(button.IsEffectivelyEnabled);
        long before = w.Session.Editor.Revision;
        w.PressTweenButtonFromForm(50);
        w.DragTweenFromForm(25);
        w.ReleaseTweenFromForm();
        w.CloseTweenFromForm();
        Assert.Equal(before, w.Session.Editor.Revision);
    });

    [Theory]
    [InlineData("graph")]
    [InlineData("dope")]
    [InlineData("number")]
    public void CollisionKeepsAllKeysSelectionHistoryAndExport(string input) => InEditor(w =>
    {
        w.ChooseWorkspace(input == "dope" ? WorkspaceKind.Timing : WorkspaceKind.Graph);
        Dispatcher.UIThread.RunJobs();
        var graph = w.Graph;
        graph.Tool = Views.GraphTool.Move;
        var key = new KeyRef(Body, 1);
        var editor = w.Session.Editor;
        editor.SetKeyValues("nod", [key], k => k.V + 1);
        editor.Undo();
        Assert.True(editor.CanRedo);
        var io = editor.SnapshotIo;
        graph.Selection.Set(new[] { key });
        var before = BodyKeys(w);
        long revision = editor.Revision;
        if (input == "number") w.MoveKeyTime("15f");
        else
        {
            var d = w.Dope;
            Point At(int i) => input == "graph"
                ? graph.TranslatePoint(graph.ScreenPositionOf(new KeyRef(Body, i))!.Value, w)!.Value
                : d.TranslatePoint(new Point(d.XAtTime(before[i].T),
                    d.RowRect(d.Rows.ToList().FindIndex(row => row.Curve == Body)).Center.Y), w)!.Value;
            Point a = At(1), b = new(At(2).X, a.Y);
            w.MouseDown(a, MouseButton.Left);
            w.MouseMove(b, RawInputModifiers.LeftMouseButton);
            Assert.Contains("겹칩니다", input == "graph" ? graph.DragFeedback : d.DragFeedback);
            w.MouseUp(b, MouseButton.Left);
        }
        Assert.Equal(before, BodyKeys(w));
        Assert.Equal(revision, w.Session.Editor.Revision);
        Assert.Equal(key, Assert.Single(graph.Selection));
        Assert.True(editor.CanRedo);
        Assert.Equal(io, editor.SnapshotIo);
        var dir = Directory.CreateTempSubdirectory();
        try { Assert.True(w.Session.Export(Path.Combine(dir.FullName, "motion.json"))); }
        finally { dir.Delete(true); }
    });
}
