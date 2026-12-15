using Mt.App.Views;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Rig;

namespace Mt.App.Tests;

public sealed class ValueHistoryTests
{
    private const string Node = "CharacterPortrait_Track_Move";
    private static readonly CurveRef Y = new(Node, ChannelKind.Position, Axis.Y);
    private static readonly KeyRef Middle = new(Y, 1);

    [Theory]
    [InlineData("graph")]
    [InlineData("dope")]
    [InlineData("time")]
    public void DeletingSelectedKeyNeverSelectsItsNeighbour(string surface) => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var graph = new GraphEditorView();
        var dope = new DopeSheetView { Selection = graph.Selection };
        var slider = new TimeSliderView { Selection = graph.Selection };
        graph.Bind(editor, "nod");
        dope.Bind(editor, "nod");
        slider.Bind(editor, "nod");
        slider.SelectedRange = (.3, .3);
        graph.Selection.Add(Middle);
        if (surface == "graph") graph.DeleteSelection();
        else if (surface == "dope") dope.DeleteSelection();
        else Assert.True(slider.DeleteScopeKeys());
        Assert.Empty(graph.Selection);
        for (int pass = 0; pass < 2; pass++)
        {
            editor.Undo();
            Assert.Equal(Middle, Assert.Single(graph.Selection));
            Assert.Equal(.3f, Middle.Resolve(graph.Motion!)!.T);
            editor.Redo();
            Assert.Empty(graph.Selection);
        }
        Assert.Equal((0, 0), editor.SnapshotIo);
    });

    [Fact]
    public void ReplaceWithSameNamesDropsSelectionAndPendingPose() => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var graph = new GraphEditorView();
        graph.Bind(editor, "nod");
        graph.Selection.Add(Middle);
        var view = new ViewportView { AutoKey = false, SelectedNode = Node };
        view.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
        view.Bind(editor, "nod");
        view.ScrubTo(.15);
        view.SetComponents(Node, Y.Kind, [(Y.Axis, 32f)]);
        Assert.True(view.HasPending);
        editor.Replace(TestDocuments.Nod().Document);
        Assert.False(view.HasPending);
        Assert.Empty(graph.Selection);
        Assert.False(editor.CanUndo);
    });

    [Fact]
    public void HeldPoseIsAnIndependentValueOnEveryReplay() => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var view = new ViewportView { SelectedNode = Node };
        view.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
        view.Bind(editor, "nod");
        view.ScrubTo(.3);
        view.HoldScrubTo(.45);
        view.EndHoldScrub();
        var held = view.CurrentPose()!;
        string node = held.Keys.Single(k => k.EndsWith(Node, StringComparison.Ordinal));
        var initial = held.GetState(node);
        long state = editor.StateId;
        view.DiscardPending();
        for (int pass = 0; pass < 2; pass++)
        {
            held.SetState(node, default);
            editor.Undo();
            Assert.True(view.IsHoldingPose);
            held = view.CurrentPose()!;
            Assert.Equal(initial, held.GetState(node));
            editor.Redo();
            Assert.False(view.HasPending);
            Assert.Equal(state, editor.StateId);
        }
    });

    [Theory]
    [InlineData("hidden")]
    [InlineData("locked")]
    [InlineData("another block")]
    [InlineData("replace block")]
    [InlineData("same block")]
    public void SharedMotionHasSeparateBlockSelections(string mode) => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        editor.AddClip("take");
        editor.AddClipRole("take", "a", "character", "s1");
        editor.AddClipTrack("take", "a");
        editor.AddClipBlock("take", 0, "nod", 0);
        editor.AddClipBlock("take", 0, "nod", 1);
        var view = new ViewportView();
        view.BindClip(editor, "take");
        view.ClipBlockContext = (0, 0);
        var graph = new GraphEditorView();
        graph.Bind(editor, "nod");
        graph.Selection.CurrentBlock = () => view.ActiveBlock;
        graph.Selection.Add(Middle);
        graph.DeleteSelection();
        switch (mode)
        {
            case "hidden": graph.SetVisible(Y, false); break;
            case "locked": graph.Flags.SetLocked(Y, true); break;
            case "another block":
                view.ClipBlockContext = (0, 1);
                graph.Selection.Add(new(Y, 0));
                break;
            case "replace block":
                view.ShownClip!.Tracks[0].Blocks[0] = new ClipBlock { Motion = "nod" };
                break;
            case "same block":
                editor.MoveClipBlock("take", 0, 0, 2);
                editor.Undo();
                break;
        }
        editor.Undo();
        if (mode == "same block") Assert.Equal(Middle, Assert.Single(graph.Selection));
        else if (mode == "another block") Assert.Equal(0, Assert.Single(graph.Selection).Index);
        else Assert.Empty(graph.Selection);
    });

    [Fact]
    public void RangeDeletionPreservesRemainingSelectedKeyByTime() => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var slider = new TimeSliderView();
        slider.Bind(editor, "nod");
        slider.SelectedRange = (.3, .3);
        slider.Selection.Set([Middle, new(Y, 2)]);
        Assert.True(slider.DeleteScopeKeys());
        Assert.Equal(.6f, Assert.Single(slider.Selection).Resolve(slider.Motion!)!.T);
        editor.Undo();
        Assert.Equal(2, slider.Selection.Count);
        editor.Redo();
        Assert.Equal(.6f, Assert.Single(slider.Selection).Resolve(slider.Motion!)!.T);
    });

    [Fact]
    public void DetachedSelectionAndReplacedDocumentAreCollectible()
    {
        var editor = TestDocuments.Nod();
        var selection = EditAndDetach(editor);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(selection.IsAlive);
        editor.Undo();
        editor.Redo();
        var previous = Replace(editor);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(previous.IsAlive);
        GC.KeepAlive(editor);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference EditAndDetach(Mt.Authoring.Editing.MotionEditor editor)
    {
        var selection = new KeySelection();
        selection.Add(Middle);
        selection.Delete(editor, "nod", () => editor.Document.Find("nod"), [Middle]);
        return new WeakReference(selection);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference Replace(Mt.Authoring.Editing.MotionEditor editor)
    {
        var motion = editor.Document.Find("nod")!;
        _ = editor.TimesFor(motion);
        editor.Replace(TestDocuments.Nod().Document);
        return new WeakReference(motion);
    }
}
