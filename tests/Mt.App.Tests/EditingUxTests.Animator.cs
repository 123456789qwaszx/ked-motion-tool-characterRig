using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;


namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    [Fact]
    public void CrowdedDopeSheetReachesLastRowWithoutChangingZoom() => InEditor(w =>
    {
        var graph = w.Graph;
        foreach (var controller in w.Session.ControllersOf("character")!.Controllers)
            foreach (var axis in controller.Axes)
                if (controller.Primary(axis).Resolve(graph.Motion!) is null)
                    w.Session.Editor.KeyComponents("nod", controller.Node, controller.Kind, .2f,
                        new[] { (axis, 1f) }, TangentMode.Auto);

        w.ChooseWorkspace(WorkspaceKind.Timing);
        Dispatcher.UIThread.RunJobs();
        var sheet = w.Dope;
        sheet.Focus();
        w.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        Assert.Equal(18, graph.Selection.Count);
        Assert.InRange(sheet.OffscreenKeys, 1, 17);
        double zoom = sheet.PixelsPerSecond;
        w.MouseWheel(sheet.TranslatePoint(new Point(32, 120), w)!.Value, new Vector(0, -40));
        Assert.Equal(zoom, sheet.PixelsPerSecond);
        int last = sheet.Rows.Count - 1;
        Assert.Equal(last, sheet.RowIndexAt(sheet.RowRect(last).Center.Y));
        Assert.Equal(-1, sheet.RowIndexAt(0));
        Shot(w, "dope-bottom");
        var first = sheet.Rows.First(row => row.Curve.HasValue).Curve!.Value;
        graph.Selection.Set(new[] { new KeyRef(first, 0) });
        Assert.Equal(0, sheet.OffscreenKeys);
        Assert.True(sheet.RowRect(last).Top >= sheet.Bounds.Height);
    });

    [Fact]
    public void DopeSelectAllLeavesComparisonCurveAlone() => InEditor(w =>
    {
        w.ChooseWorkspace(WorkspaceKind.Graph);
        var other = w.Graph.Curves.First(s => s.Curve != Body).Curve;
        w.Graph.TogglePin(other);
        w.OutlinerClick(Body, false);
        w.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        w.Dope.Focus();
        w.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.Control);
        Assert.Equal(3, w.Graph.Selection.Count);
        Assert.DoesNotContain(w.Graph.Selection, k => k.Curve == other);
        w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Equal(3, other.Resolve(w.Graph.Motion!)!.Keys.Count);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void HandleDragPreviewsWithoutEditingUntilRelease(bool cancel, bool clip) => InEditor(w =>
    {
        if (clip) PlaceNod(w);
        w.ChooseWorkspace(WorkspaceKind.Graph);
        var g = w.Graph;
        var key = new KeyRef(Body, 1);
        g.Selection.Set(new[] { key });
        w.Viewport.ScrubTo((clip ? 6d : 3d) / 30);
        Dispatcher.UIThread.RunJobs();
        float ReadPose() => w.Viewport.ComponentValue(Body.Node, Body.Kind, Axis.Y)!.Value;
        float before = ReadPose();
        var editor = w.Session.Editor;
        var io = editor.SnapshotIo;
        long revision = editor.Revision;
        var start = g.TranslatePoint(g.ScreenPositionOf(key)!.Value, w)!.Value + new Vector(40, 0);
        var end = start + new Vector(0, -26);
        w.MouseDown(start, MouseButton.Left);
        w.MouseMove(end, RawInputModifiers.LeftMouseButton);
        Assert.Contains("OUT", g.DragFeedback);
        Assert.Contains("Auto → Free", g.DragFeedback);
        Assert.Equal(TangentMode.Auto, key.Resolve(g.Motion!)!.Tangent);
        Assert.Equal(revision, editor.Revision);
        float preview = ReadPose();
        Assert.NotEqual(before, preview);
        if (!clip) Assert.Equal(preview.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            w.ControllerValueText("body", Axis.Y));
        if (!cancel && !clip) Shot(w, "handle-preview");
        if (cancel) w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        w.MouseUp(end, MouseButton.Left);
        Assert.Equal(cancel ? revision : revision + 1, editor.Revision);
        Assert.Equal(cancel ? before : preview, ReadPose(), 4);
        if (cancel) Assert.Equal(before.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            w.ControllerValueText("body", Axis.Y));
        Assert.Equal(io, editor.SnapshotIo);
        if (cancel) return;
        editor.Undo();
        Assert.Equal(before, ReadPose(), 4);
        editor.Redo();
        Assert.Equal(preview, ReadPose(), 4);
        Assert.Equal(io, editor.SnapshotIo);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NudgeOnlyMovesSelectedKeysAndKeepsPlayhead(bool graph) => InEditor(w =>
    {
        w.ChooseWorkspace(graph ? WorkspaceKind.Graph : WorkspaceKind.Timing);
        Dispatcher.UIThread.RunJobs();
        Control panel = graph ? w.Graph : w.Dope;
        panel.Focus();
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 1) });
        var old = BodyKeys(w);
        var time = w.Viewport.Time;
        var editor = w.Session.Editor;
        long revision = editor.Revision;
        w.KeyPressQwerty(PhysicalKey.Period, RawInputModifiers.Shift);
        Assert.Equal(revision + 1, editor.Revision);
        Assert.Equal(7f / 30, BodyKeys(w)[1].T, 5);
        Assert.Equal(old[2], BodyKeys(w)[2]);
        Assert.Equal(time, w.Viewport.Time);
        w.KeyPressQwerty(PhysicalKey.Comma, RawInputModifiers.Shift);
        Assert.Equal(old[1].T, BodyKeys(w)[1].T, 5);
        editor.Undo();
        Assert.Equal(7f / 30, BodyKeys(w)[1].T, 5);
        editor.Undo();
        Assert.Equal(old, BodyKeys(w));

        if (!graph || Environment.GetEnvironmentVariable("MT_KEY_INPUT") is not { } output) return;
        var samples = new List<double>();
        for (int i = 0; i < 60; i++)
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            w.KeyPressQwerty(i % 2 == 0 ? PhysicalKey.Period : PhysicalKey.Comma, RawInputModifiers.Shift);
            Dispatcher.UIThread.RunJobs();
            samples.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Assert.Equal((i % 2 == 0 ? 7f : 6f) / 30, BodyKeys(w)[1].T, 5);
        }
        samples.Sort();
        File.WriteAllText(output, FormattableString.Invariant($"nudge-60 median={samples[30]:F3} p95={samples[56]:F3} ms"));
    });

    [Fact]
    public void MultiNudgeStopsAtCollisionOrBoundaryWithNoPartialEdit() => InEditor(w =>
    {
        w.ChooseWorkspace(WorkspaceKind.Graph);
        w.Graph.Focus();
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 1) });
        w.MoveKeyTime("14f");
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 0), new KeyRef(Body, 1) });
        var before = BodyKeys(w);
        long revision = w.Session.Editor.Revision;
        w.KeyPressQwerty(PhysicalKey.Period, RawInputModifiers.Shift);
        Assert.Equal(before, BodyKeys(w));
        w.KeyPressQwerty(PhysicalKey.Comma, RawInputModifiers.Shift);
        Assert.Equal(before, BodyKeys(w));
        Assert.Equal(revision, w.Session.Editor.Revision);
        Assert.Equal(2, w.Graph.Selection.Count);
    });

    [Fact]
    public void GhostTimesFollowSelectedAxisAndDoNotDuplicateStart() => InEditor(w =>
    {
        w.Session.Editor.KeyComponents("nod", Body.Node, Body.Kind, 4f / 30, new[] { (Axis.X, 1f) }, TangentMode.Auto);
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 1) });
        var v = w.Viewport;
        v.ScrubTo(3d / 30);
        v.Onion = v.CompareStart = true;
        Assert.Equal(4f / 30, v.Neighbors(w.Graph.Motion!).Next);
        v.OnionSelectionOnly = true;
        var frames = v.Neighbors(w.Graph.Motion!);
        Assert.Equal(.2f, frames.Next);
        Assert.False(frames.Start);
        v.ScrubTo(8d / 30);
        Assert.True(v.Neighbors(w.Graph.Motion!).Start);
        v.FramePortrait(.56);
        Shot(w, "ghosts");
    });

    [Fact]
    public void TimesRefreshOnMoveUndoRedoAndCancelledGesture() => InEditor(w =>
    {
        var editor = w.Session.Editor;
        IReadOnlyList<float> Times() => editor.TimesFor(w.Graph.Motion!);
        var original = Times();
        Assert.Same(original, Times());
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 1) });
        w.MoveKeyTime("7f");
        Assert.Contains(7f / 30, Times());
        editor.Undo();
        Assert.Equal(original, Times());
        editor.Redo();
        Assert.Contains(7f / 30, Times());
        editor.BeginSnapshotGesture(MotionChangeKind.Keys);
        Body.Resolve(w.Graph.Motion!)!.Keys[1].T = .3f;
        editor.GestureChanged();
        Assert.Contains(.3f, Times());
        editor.CancelGesture();
        Assert.DoesNotContain(.3f, Times());
        Assert.Contains(7f / 30, Times());
    });
}
