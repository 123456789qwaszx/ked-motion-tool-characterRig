using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Ked.Presentation.Core;
using Mt.App.Services;
using Mt.App.Views;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;
using Mt.Authoring.Rig;

namespace Mt.App.Tests;

public class InteractionStabilityTests
{
    private const string Node = "CharacterPortrait_Track_Move";
    private const ChannelKind Position = ChannelKind.Position;
    private static readonly CurveRef Y = new(Node, Position, Axis.Y);

    [Theory]
    [InlineData("escape")]
    [InlineData("capture")]
    [InlineData("bind")]
    [InlineData("lock")]
    [InlineData("hide")]
    [InlineData("tool")]
    [InlineData("undo")]
    [InlineData("release")]
    public void GraphDragHasExactlyOneOwner(string end) => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        editor.SetDuration("nod", 2);
        var view = new GraphEditorView { Tool = GraphTool.Move };
        var window = new Window { Width = 900, Height = 500, Content = view };
        IPointer? pointer = null;
        view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel, true);
        window.Show();
        try
        {
            view.Bind(editor, "nod");
            Dispatcher.UIThread.RunJobs();
            Point p = view.TranslatePoint(view.ScreenPositionOf(new KeyRef(Y, 1))!.Value, window)!.Value;
            Point to = new(p.X, p.Y - 40);
            window.MouseDown(p, MouseButton.Left);
            window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Assert.Same(view, pointer!.Captured);
            switch (end)
            {
                case "escape": window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); break;
                case "capture": pointer.Capture(null); break;
                case "bind": view.Bind(editor = TestDocuments.Nod(), "nod"); break;
                case "undo": editor.Undo(); break;
                case "lock": view.Flags.SetLocked(Y, true); break;
                case "hide": view.SetVisibleAll(_ => false); break;
                case "tool": view.Tool = GraphTool.Select; break;
            }
            if (end != "release") Assert.NotSame(view, pointer.Captured);
            if (end == "capture")
            {
                // 캡처 상실 뒤 다시 들어온 포인터도 이전 편집을 끝낼 수 없다.
                window.MouseMove(to, RawInputModifiers.LeftMouseButton);
                Assert.False(view.CancelInteraction());
            }
            long revision = editor.Revision;
            window.MouseUp(to, MouseButton.Left);
            Assert.Equal(revision + (end == "release" ? 1 : 0), editor.Revision);
            if (end == "undo") Assert.True(editor.CanRedo);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void GraphSelectionCannotTargetHiddenOrReboundCurves() => HeadlessUi.Run(() =>
    {
        var view = new GraphEditorView();
        view.Bind(TestDocuments.Nod(), "nod");
        view.SelectCurve(Y, false);
        view.SetVisible(Y, false);
        Assert.Empty(view.InsertKeysOnSelectedCurves(.15));
        view.SetVisible(Y, true);
        view.SelectCurve(Y, false);
        view.Bind(TestDocuments.Nod(), "nod");
        Assert.Empty(view.SelectedCurves);
    });

    [Theory]
    [InlineData("key")]
    [InlineData("click")]
    [InlineData("capture")]
    [InlineData("switch")]
    [InlineData("escape")]
    public void PendingPoseSurvivesPartialEdit(string action) => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var view = new ViewportView { SnapStep = 1d / 60, SelectedNode = Node, Manipulator = ManipulatorMode.Move, AutoKey = false };
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        try
        {
            IPointer? pointer = null;
            view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel, true);
            view.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
            view.Bind(editor, "nod");
            Dispatcher.UIThread.RunJobs();
            var io = editor.SnapshotIo;
            view.ScrubTo(.15);
            view.SetComponents(Node, Position, new[] { (Axis.X, 25f), (Axis.Y, 32f) });
            Assert.True(view.IsPending(Node, Position, Axis.Y));
            long revision = editor.Revision;
            if (action == "key")
            {
                view.KeyComponent(Node, Position, Axis.X);
                Assert.False(view.IsPending(Node, Position, Axis.X));
                editor.Undo();
                Assert.True(view.IsPending(Node, Position, Axis.X));
                editor.Redo();
                Assert.False(view.IsPending(Node, Position, Axis.X));
                editor.KeyComponents("nod", Node, Position, .15f, new[] { (Axis.X, 77f) }, TangentMode.Auto);
                Assert.Equal(77f, view.ComponentValue(Node, Position, Axis.X)!.Value, 3);
            }
            else
            {
                Point p = view.TranslatePoint(view.GizmoCenter()!.Value, window)!.Value;
                window.MouseDown(p, MouseButton.Left);
                if (action != "click")
                {
                    p = new Point(p.X + 50, p.Y + 30);
                    window.MouseMove(p, RawInputModifiers.LeftMouseButton);
                    Assert.NotEqual(32f, view.ComponentValue(Node, Position, Axis.Y)!.Value);
                    if (action == "capture") pointer!.Capture(null);
                    else if (action == "switch")
                    {
                        var other = TestDocuments.Nod();
                        long initial = other.Revision;
                        view.Bind(other, "nod");
                        window.MouseUp(p, MouseButton.Left);
                        editor.Undo();
                        editor.Redo();
                        Assert.False(view.HasPending);
                        Assert.Equal(initial, other.Revision);
                        return;
                    }
                    else window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                }
                window.MouseUp(p, MouseButton.Left);
                Assert.Equal(revision, editor.Revision);
            }
            Assert.True(view.IsPending(Node, Position, Axis.Y));
            Assert.Equal(32f, view.ComponentValue(Node, Position, Axis.Y)!.Value, 3);
            view.SetKey();
            Assert.False(view.IsPending(Node, Position, Axis.Y));
            Assert.Equal(io, editor.SnapshotIo);
            Assert.Equal(32f, view.ComponentValue(Node, Position, Axis.Y)!.Value, 3);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(PhysicalKey.Escape, RawInputModifiers.None)]
    [InlineData(PhysicalKey.Z, RawInputModifiers.Control)]
    public void ShellCancelsGestureBeforeTouchingHistory(PhysicalKey key, RawInputModifiers modifiers)
        => EmojiExampleWindow.Run(window =>
        {
            window.SelectEmoji("star");
            var editor = window.Session.Editor;
            editor.AddMotion("gesture", "character", 1f);
            long revision = editor.Revision;
            window.Viewport.Focus();
            editor.BeginGesture(MotionChangeKind.Keys);
            editor.SetDuration("gesture", 2f);
            editor.GestureChanged();
            window.KeyPressQwerty(key, modifiers);
            Assert.False(editor.InGesture);
            Assert.Equal(1f, editor.Document.Find("gesture")!.Duration);
            Assert.Equal(revision, editor.Revision);
            Assert.False(editor.CanRedo);
        });

    [Fact]
    public void SavedStateFollowsUndoRedoAndBranches()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "motion.json");
        try
        {
            var session = new DocumentSession();
            var editor = session.Editor;
            editor.AddMotion("a", "character", 1);
            session.Save(path);
            editor.BeginGesture(MotionChangeKind.Keys);
            editor.SetDuration("a", 4);
            editor.GestureChanged();
            Assert.True(session.IsDirty);
            Assert.Null(session.AutoSave());
            editor.CancelGesture();
            Assert.False(session.IsDirty);
            editor.SetDuration("a", 2);
            editor.Undo();
            Assert.False(session.IsDirty);
            editor.Redo();
            Assert.True(session.IsDirty);
            session.Save();
            editor.Undo();
            editor.SetDuration("a", 3);
            Assert.True(session.IsDirty);
            Assert.False(editor.CanRedo);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }
}
