using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Mt.App.Services;
using Mt.App.Views;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    private static readonly CurveRef Body = new("CharacterPortrait_Track_Move", ChannelKind.Position, Axis.Y);

    private static void InEditor(Action<MainWindow> verify, int width = 1280, int height = 720)
        => HeadlessUi.Run(() =>
        {
            var dir = Directory.CreateTempSubdirectory("rig-ux");
            var window = new MainWindow(Path.Combine(dir.FullName, "settings.json")) { Width = width, Height = height };
            try
            {
                window.Show();
                if (RenderShots.Enabled)
                    window.Session.SetPortrait("s1", Path.Combine(EmojiExampleWindow.RepoRoot(), "docs", "guide", "art", "portrait.png"));
                window.AddPresetFromForm("nod");
                window.SelectControllerInHierarchy("s1", "body");
                window.Viewport.ScrubTo(8d / 30);
                Dispatcher.UIThread.RunJobs();
                verify(window);
            }
            finally
            {
                window.Close();
                dir.Delete(true);
            }
        });

    private static void Shot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        if (RenderShots.Directory is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var image = window.CaptureRenderedFrame()!;
        image.Save(Path.Combine(dir, name + ".png"), new PngBitmapEncoderOptions());
    }

    [Fact]
    public void SkeletonTogglePreservesSplitAndWorkspace() => InEditor(w =>
    {
        w.ChooseWorkspace(WorkspaceKind.Graph);
        w.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.AxesLinked);
        var size = w.Viewport.Bounds;
        foreach (bool enabled in new[] { true, false, true, false })
        {
            w.ShowStageSkeleton = enabled;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(enabled, w.Settings.ShowStageSkeleton);
            Assert.Equal(enabled, w.HierarchyPathOf("s1", null).Contains("StageZoom_Root  ·  zoom 0"));
            Assert.Equal(WorkspaceKind.Graph, w.Settings.Workspace);
            Assert.True(w.AxesLinked);
            Assert.Equal(size, w.Viewport.Bounds);
        }
    });

    [Fact]
    public void CompactLayoutAllowsManualReopen() => InEditor(w =>
    {
        double wide = w.Viewport.Bounds.Width;
        Assert.True(wide > 600);
        w.ToggleSide(true);
        Shot(w, "compact-open");
        Assert.True(w.Viewport.Bounds.Width < wide);
        w.Width = 990;
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.Viewport.Bounds.Width < wide);
    }, 960, 600);

    [Fact]
    public void LinkedEditorsShareActualKeyPositionAndRestoreIndependentZoom() => InEditor(w =>
    {
        w.ChooseWorkspace(WorkspaceKind.Graph);
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.Viewport.Bounds.Height >= 180, w.Viewport.Bounds.ToString());
        w.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        Assert.True(w.AxesLinked);
        void CheckAlignment()
        {
            var key = new KeyRef(Body, 1);
            double time = key.Resolve(w.Graph.Motion!)!.T;
            Point g = w.Graph.TranslatePoint(w.Graph.ScreenPositionOf(key)!.Value, w)!.Value;
            Point d = w.Dope.TranslatePoint(new Point(w.Dope.XAtTime(time), 2), w)!.Value;
            Assert.Equal(g.X, d.X, 2);
            Assert.Equal(w.Graph.Camera.PixelsPerSecond, w.Dope.PixelsPerSecond, 5);
        }
        CheckAlignment();
        w.Graph.SetTimeAxis(-.1, 730);
        CheckAlignment();
        double start = w.Dope.PixelsPerSecond;
        w.MouseWheel(w.Dope.TranslatePoint(w.Dope.LaneRect.Center, w)!.Value, new Vector(0, 1));
        Assert.True(w.Dope.PixelsPerSecond > start);
        CheckAlignment();
        w.LinkAxes(false);
        double independent = w.Dope.PixelsPerSecond;
        Assert.True(independent > 100);
        w.LinkAxes(true);
        w.Graph.SetTimeAxis(-.03, 880);
        CheckAlignment();
        w.LinkAxes(false);
        Assert.Equal(independent, w.Dope.PixelsPerSecond);
        w.ToggleSplit();
        Assert.False(w.AxesLinked);
    });

    [Fact]
    public void ComparisonDoesNotAddEditableKeysOrHistory() => InEditor(w =>
    {
        long before = w.Session.Editor.Revision;
        var other = w.Graph.Curves.First(s => s.Curve != Body).Curve;
        w.Graph.TogglePin(other);
        w.OutlinerClick(Body, false);
        w.Graph.SelectAll();
        Assert.True(w.Graph.IsPinned(other));
        Assert.NotEmpty(w.Graph.Selection);
        Assert.All(w.Graph.Selection, key => Assert.Equal(Body, key.Curve));
        Assert.Equal("몸 › 상하 (Y)", w.Dope.Rows.Single(row => row.Curve == Body).Label);
        Assert.True(w.Dope.ActiveCurves.SetEquals(new[] { Body }));
        w.Graph.Selection.Set(new[] { new KeyRef(Body, 1) });
        w.ToggleSplit();
        Dispatcher.UIThread.RunJobs();
        w.Graph.FitAll();
        Shot(w, "linked");
        Assert.True(w.Graph.IsPinned(other));
        Assert.Equal(before, w.Session.Editor.Revision);
        var original = other.Resolve(w.Graph.Motion!)!.Keys.Select(k => (k.T, k.V)).ToList();
        w.MoveKeyTime("+=2f");
        Assert.Equal(8d / 30, Body.Resolve(w.Graph.Motion!)!.Keys[1].T, 5);
        Assert.Equal(original, other.Resolve(w.Graph.Motion!)!.Keys.Select(k => (k.T, k.V)));
        w.Session.Editor.Undo();
        Assert.Equal(6d / 30, Body.Resolve(w.Graph.Motion!)!.Keys[1].T, 5);
        Assert.True(w.Graph.IsPinned(other));
        w.Graph.TogglePin(other);
        Assert.False(w.Graph.IsPinned(other));
    }, 1600, 960);

    [Fact]
    public void PendingCountFollowsPartialCommitUndoAndGuideVisibilityIsTemporary() => InEditor(w =>
    {
        var v = w.Viewport;
        w.SetAutoKeyFromStrip(false);
        v.SetComponents(Body.Node, Body.Kind, new[] { (Axis.X, 25f), (Axis.Y, 32f) });
        Shot(w, "pending");
        Assert.Contains("미확정 2축", w.PoseTitle);
        v.KeyComponent(Body.Node, Body.Kind, Axis.X);
        Assert.Contains("미확정 1축", w.PoseTitle);
        w.Session.Editor.Undo();
        Assert.Contains("미확정 2축", w.PoseTitle);
        v.HideGuidesWhilePlaying = true;
        v.ShowGrid = true;
        v.ShowHandles = false;
        v.Play();
        Assert.True(v.CleanPreview);
        v.Pause();
        Assert.False(v.CleanPreview);
        Assert.True(v.ShowGrid);
        Assert.False(v.ShowHandles);
    });

    [Fact]
    public void AutoKeyOffOnlyReplacesAxesWithAnExistingKey() => InEditor(w =>
    {
        w.SetAutoKeyFromStrip(false);
        w.Viewport.ScrubTo(6d / 30);
        w.Viewport.SetComponents(Body.Node, Body.Kind, new[] { (Axis.X, 23f), (Axis.Y, -22f) });
        Assert.True(w.Viewport.IsPending(Body.Node, Body.Kind, Axis.X));
        Assert.False(w.Viewport.IsPending(Body.Node, Body.Kind, Axis.Y));
        Assert.Equal(-22f, Body.Resolve(w.Graph.Motion!)!.Keys[1].V);
        Assert.Contains("미확정 1축", w.PoseTitle);
        w.Session.Editor.Undo();
        Assert.False(w.Viewport.HasPending);
        Assert.Equal(-18f, Body.Resolve(w.Graph.Motion!)!.Keys[1].V);
    });

    [Fact]
    public void DragShowsChangeBeforeCommitAndClearsOnEscape() => InEditor(w =>
    {
        w.ChooseWorkspace(WorkspaceKind.Graph);
        Dispatcher.UIThread.RunJobs();
        var g = w.Graph;
        g.Tool = GraphTool.Move;
        var key = new KeyRef(Body, 1);
        var start = g.TranslatePoint(g.ScreenPositionOf(key)!.Value, w)!.Value;
        long before = w.Session.Editor.Revision;
        w.MouseDown(start, MouseButton.Left);
        var target = start + new Vector(g.Camera.PixelsPerSecond * 2 / 30, 12);
        w.MouseMove(target, RawInputModifiers.LeftMouseButton);
        Shot(w, "drag");
        Assert.Contains("몸 › 상하 (Y)", g.DragFeedback);
        Assert.Contains("+2f", g.DragFeedback);
        w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        w.MouseUp(target, MouseButton.Left);
        Assert.Null(g.DragFeedback);
        Assert.Equal(before, w.Session.Editor.Revision);
    });
}
