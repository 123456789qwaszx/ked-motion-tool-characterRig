using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Mt.App.Views;
using Mt.Authoring.Graph;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    private static void PrepareCrossing(MainWindow w)
    {
        w.Session.Editor.SetKeys("nod", Body.Node, Body.Kind, Body.Axis,
            [TestDocuments.Key(0, 0), TestDocuments.Key(.1f, -30), TestDocuments.Key(.2f, 40), TestDocuments.Key(.5f, 0)]);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData("graph")]
    [InlineData("dope")]
    [InlineData("time")]
    public void CrossingUndoRedoKeepsTheMovedKeyAndProtectsItsNeighbor(string input) => InEditor(w =>
    {
        bool graph = input != "dope";
        w.ChooseWorkspace(graph ? WorkspaceKind.Graph : WorkspaceKind.Timing);
        PrepareCrossing(w);
        var g = w.Graph;
        var d = w.Dope;
        Control panel = graph ? g : d;
        panel.Focus();
        var key = new KeyRef(Body, 1);
        if (input == "time")
        {
            g.Selection.Set([key]);
            w.MoveKeyTime("9f");
        }
        else
        {
            Point start;
            if (graph)
            {
                g.FitAll();
                g.Tool = GraphTool.Move;
                start = g.ScreenPositionOf(key)!.Value;
            }
            else
            {
                var row = d.Rows.Single(r => r.Curve == Body);
                start = d.BlockPosition(row, row.Blocks[1])!.Value;
            }
            Point from = panel.TranslatePoint(start, w)!.Value;
            var to = from + new Vector(.2 * (graph ? g.Camera.PixelsPerSecond : d.PixelsPerSecond), 0);
            w.MouseDown(from, MouseButton.Left);
            w.MouseMove(to, RawInputModifiers.LeftMouseButton);
            w.MouseUp(to, MouseButton.Left);
        }

        void AssertMovedKey(int index, int frame)
        {
            Assert.Equal(new KeyRef(Body, index), Assert.Single(g.Selection));
            Assert.Equal(-30, BodyKeys(w)[index].V);
            Assert.Equal(frame / 30d, BodyKeys(w)[index].T, 5);
        }

        AssertMovedKey(2, 9);
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        AssertMovedKey(1, 3);
        w.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Control);
        AssertMovedKey(2, 9);
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        AssertMovedKey(1, 3);
        if (input == "time")
        {
            w.KeyPressQwerty(PhysicalKey.Period, RawInputModifiers.Shift);
            AssertMovedKey(1, 4);
            Assert.False(w.Session.Editor.CanRedo);
        }
        else
        {
            w.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
            Assert.DoesNotContain(BodyKeys(w), k => k.V == -30);
        }
        Assert.Contains(BodyKeys(w), k => k.V == 40 && k.T == .2f);
    }, 1440, 900);

    [Fact]
    public void CrossingSelectionDoesNotReappearOnALockedCurve() => InEditor(w =>
    {
        PrepareCrossing(w);
        w.Graph.Selection.Set([new KeyRef(Body, 1)]);
        w.MoveKeyTime("9f");
        w.SharedFlags.SetLocked(Body, true);
        w.Session.Editor.Undo();
        Assert.Empty(w.Graph.Selection);
        w.Session.Editor.Redo();
        Assert.Empty(w.Graph.Selection);
        Assert.Equal(-30, BodyKeys(w)[2].V);
    });

    [Fact]
    public void CrossingMultipleKeysRestoresBothSidesAndIgnoresDetachedEditor() => InEditor(w =>
    {
        PrepareCrossing(w);
        var editor = w.Session.Editor;
        var selection = w.Graph.Selection;
        selection.Set([new KeyRef(Body, 0), new KeyRef(Body, 1)]);
        w.MoveKeyTime("+=9f");
        Assert.Equal(new[] { 1, 2 }, selection.Select(k => k.Index).Order());
        editor.Undo();
        Assert.Equal(new[] { 0, 1 }, selection.Select(k => k.Index).Order());
        editor.Redo();
        Assert.Equal(new[] { 1, 2 }, selection.Select(k => k.Index).Order());

        w.Session.New();
        w.AddPresetFromForm("nod");
        var current = new KeyRef(Body, 2);
        selection.Set([current]);
        editor.Undo();
        Assert.Equal(current, Assert.Single(selection));
    });
}
