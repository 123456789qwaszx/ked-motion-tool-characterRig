using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Mt.App.Views;
using Mt.Authoring.Graph;

namespace Mt.App.Tests;

public partial class GraphEditorViewTests
{
    [Theory]
    [InlineData("escape")]
    [InlineData("capture")]
    [InlineData("detach")]
    [InlineData("release")]
    public void TangentDragClearsPreviewAndCommitsOnlyOnRelease(string end) => HeadlessUi.Run(() =>
    {
        var (window, view, editor) = Show();
        long state = editor.StateId;
        try
        {
            IPointer? pointer = null;
            view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel, true);
            int cleared = 0;
            TangentPreview? preview = null;
            view.TangentPreviewChanged += p =>
            {
                preview = p;
                if (p == null) cleared++;
            };
            float Slope() => Y.Resolve(editor.Document.Find("nod")!)!.Keys[1].OutTangent;
            float before = Slope();
            long revision = editor.Revision;
            view.Selection.Set([new KeyRef(Y, 1)]);
            Point key = At(view, 1);
            Pixel handle = HandleMath.HandleEnd(new Pixel(key.X, key.Y), before, false, view.Camera);
            Point start = InWindow(window, view, new Point(handle.X, handle.Y));
            Point to = start.WithY(start.Y - 30);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start.WithY(start.Y - 15), RawInputModifiers.LeftMouseButton);
            window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Assert.NotNull(preview);
            Assert.Equal(before, Slope());
            Assert.Equal(revision, editor.Revision);
            switch (end)
            {
                case "escape": window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); break;
                case "capture": pointer!.Capture(null); break;
                case "detach": window.Content = null; break;
            }
            window.MouseUp(to, MouseButton.Left);
            Assert.False(view.IsInteracting);
            Assert.NotSame(view, pointer!.Captured);
            Assert.Null(preview);
            Assert.Equal(1, cleared);
            if (end == "release")
            {
                float after = Slope();
                Assert.NotEqual(before, after);
                Assert.Equal(revision + 1, editor.Revision);
                editor.Undo();
                Assert.Equal(before, Slope());
                Assert.Equal(state, editor.StateId);
                editor.Redo();
                Assert.Equal(after, Slope());
            }
            else
            {
                Assert.Equal(before, Slope());
                Assert.Equal(revision, editor.Revision);
                Assert.Equal(state, editor.StateId);
            }
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData("escape")]
    [InlineData("capture")]
    [InlineData("replace")]
    [InlineData("add")]
    public void LassoChangesSharedSelectionOnlyOnRelease(string end) => HeadlessUi.Run(() =>
    {
        var (window, view, editor) = Show();
        long state = editor.StateId;
        try
        {
            IPointer? pointer = null;
            view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel, true);
            var old = new KeyRef(Y, 0);
            var hit = new KeyRef(Y, 1);
            view.Selection.Set([old]);
            int changes = 0;
            view.Selection.Changed += (_, _) => changes++;
            RawInputModifiers mods = RawInputModifiers.Control;
            if (end == "add") mods |= RawInputModifiers.Shift;
            Point k = InWindow(window, view, At(view, 1));
            Point a = new(k.X - 12, k.Y - 12);
            Point b = new(k.X + 12, k.Y + 12);
            window.MouseDown(a, MouseButton.Left, mods);
            window.MouseMove(new Point(b.X, a.Y), mods | RawInputModifiers.LeftMouseButton);
            window.MouseMove(b, mods | RawInputModifiers.LeftMouseButton);
            Point last = new(a.X, b.Y);
            window.MouseMove(last, mods | RawInputModifiers.LeftMouseButton);
            int during = changes;
            if (end == "escape") window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            if (end == "capture") pointer!.Capture(null);
            window.MouseUp(last, MouseButton.Left, mods);
            Assert.False(view.IsInteracting);
            Assert.Equal(end != "replace", view.Selection.Contains(old));
            Assert.Equal(end is "replace" or "add", view.Selection.Contains(hit));
            Assert.Equal(0, during);
            Assert.Equal(end is "replace" or "add" ? 1 : 0, changes);
            Assert.Equal(state, editor.StateId);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void MoveToolLeftClickNearKeyDoesNotInsertOnSelectedCurve() => HeadlessUi.Run(() =>
    {
        var (window, view, editor) = Show();
        long state = editor.StateId;
        try
        {
            view.Tool = GraphTool.Move;
            view.SnapEnabled = false;
            view.SelectCurve(Y, false);
            var middle = new KeyRef(Y, 1);
            Point k = InWindow(window, view, At(view, 1));
            Point p = new(k.X + 4, k.Y);
            window.MouseDown(p, MouseButton.Left);
            window.MouseUp(p, MouseButton.Left);
            Assert.Equal(3, Y.Resolve(editor.Document.Find("nod")!)!.Keys.Count);
            Assert.Equal(middle, Assert.Single(view.Selection));
            Assert.Equal(state, editor.StateId);

            window.MouseDown(p, MouseButton.Middle);
            window.MouseUp(p, MouseButton.Middle);
            Assert.Equal(4, Y.Resolve(editor.Document.Find("nod")!)!.Keys.Count);
            editor.Undo();
            Assert.Equal(3, Y.Resolve(editor.Document.Find("nod")!)!.Keys.Count);
            Assert.Equal(state, editor.StateId);
            editor.Redo();
            Assert.Equal(4, Y.Resolve(editor.Document.Find("nod")!)!.Keys.Count);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData("escape")]
    [InlineData("capture")]
    [InlineData("release")]
    public void RegionResizeCommitsAllKeysTogetherOrLeavesSelectionIntact(string end) => HeadlessUi.Run(() =>
    {
        var (window, view, editor) = Show();
        try
        {
            IPointer? pointer = null;
            view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel, true);
            view.Tool = GraphTool.Region;
            view.SelectAll();
            var selection = view.Selection.ToHashSet();
            var region = view.Region;
            long state = editor.StateId;
            long revision = editor.Revision;
            float[] Times() => Y.Resolve(editor.Document.Find("nod")!)!.Keys.Select(k => k.T).ToArray();
            float[] before = Times();
            Point right = At(view, 2);
            Point edge = InWindow(window, view, new Point(right.X + 8, (right.Y + At(view, 1).Y) / 2));
            Point to = new(edge.X - (right.X - At(view, 0).X) / 2, edge.Y);
            window.MouseDown(edge, MouseButton.Left);
            window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Assert.NotNull(view.DragFeedback);
            Assert.Equal(before, Times());
            if (end == "escape") window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            if (end == "capture") pointer!.Capture(null);
            window.MouseUp(to, MouseButton.Left);
            Assert.False(view.IsInteracting);
            Assert.Null(view.DragFeedback);
            Assert.True(selection.SetEquals(view.Selection));
            if (end == "release")
            {
                float[] after = Times();
                Assert.True(after[1] < before[1] && after[2] < before[2]);
                Assert.Equal(revision + 1, editor.Revision);
                editor.Undo();
                Assert.Equal(state, editor.StateId);
                Assert.Equal(before, Times());
                editor.Redo();
                Assert.Equal(after, Times());
            }
            else
            {
                Assert.Equal(revision, editor.Revision);
                Assert.Equal(before, Times());
                Assert.Equal(region, view.Region);
            }
        }
        finally { window.Close(); }
    });
}
