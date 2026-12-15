using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;

namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    private static void AssertEditorTime(MainWindow w, double expected)
    {
        Assert.Equal(expected, w.Graph.CurrentTime, 6);
        Assert.Equal(expected, w.Dope.CurrentTime, 6);
        if (w.Viewport.EmojiName is not null)
            Assert.Equal(expected, w.LifeStrip.CurrentTime, 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestartAtRangeEdgeSynchronizesBeforeTheFirstTick(bool reverse) => InEditor(w =>
    {
        var view = w.Viewport;
        view.Mode = PlaybackMode.Once;
        view.SetRange(.1, .4);
        view.ScrubTo(reverse ? .1 : .4);
        int events = 0;
        view.TimeChanged += (_, _) => events++;
        if (reverse) view.PlayBackward();
        else view.Play();
        view.Pause();
        Assert.Equal(reverse ? .4 : .1, view.Time, 6);
        AssertEditorTime(w, view.Time);
        Assert.Equal(1, events);
    });

    [Fact]
    public void ShorteningMotionSynchronizesOnlyWhenClockIsClamped() => InEditor(w =>
    {
        w.Viewport.ScrubTo(.4);
        int events = 0;
        w.Viewport.TimeChanged += (_, _) => events++;
        w.Session.Editor.SetDuration("nod", .25f);
        Assert.Equal(.25, w.Viewport.Time, 6);
        AssertEditorTime(w, .25);
        w.Session.Editor.Undo();
        AssertEditorTime(w, .25);
        Assert.Equal(1, events);
    });

    [Fact]
    public void DopeAndGraphPreserveOutOfRangeCursorWithoutEchoingTheClock() => InEditor(w =>
    {
        int graph = 0, dope = 0, clock = 0;
        w.Graph.CurrentTimeChanged += (_, _) => graph++;
        w.Dope.CurrentTimeChanged += (_, _) => dope++;
        w.Viewport.TimeChanged += (_, _) => clock++;
        w.Dope.CurrentTime = 2;
        AssertEditorTime(w, 2);
        Assert.Equal(w.Viewport.Clock.Duration, w.Viewport.Time);
        Assert.Equal((1, 1, 1), (graph, dope, clock));
        w.Graph.CurrentTime = .2;
        AssertEditorTime(w, .2);
        Assert.Equal(.2, w.Viewport.Time, 6);
        Assert.Equal((2, 2, 2), (graph, dope, clock));
    });

    [Fact]
    public void EmojiLifeSwitchAndDopeSeekAgreeWithTheLifeStrip() => EmojiExampleWindow.Run(w =>
    {
        w.SelectEmoji("star");
        w.Viewport.ScrubTo(EmojiAsset.SecondsOf(8));
        w.SetEmojiLifeFromForm(true);
        Assert.Equal(0, w.Viewport.Time);
        AssertEditorTime(w, 0);
        w.Viewport.ScrubTo(EmojiAsset.SecondsOf(29));
        AssertEditorTime(w, w.Viewport.EmojiTimelineTime!.Value);
        double last = w.Graph.CurrentTime;
        w.Viewport.ScrubTo(w.Viewport.Clock.Duration);
        Assert.Null(w.Viewport.EmojiTimelineTime);
        AssertEditorTime(w, last);
        var seen = new List<double>();
        w.Viewport.TimeChanged += (_, _) => seen.Add(w.Viewport.Time);
        w.Dope.CurrentTime = .1;
        Assert.Equal(.1, Assert.Single(seen), 6);
        Assert.False(w.Viewport.EmojiLife);
        Assert.Equal(.1, w.Viewport.Time, 6);
        AssertEditorTime(w, .1);
    });

    [Fact]
    public void EditingHoldSpanRemapsTheCurrentFrameWithoutMovingTheClock() => EmojiExampleWindow.Run(w =>
    {
        w.SelectEmoji("star");
        w.SetEmojiLifeFromForm(true);
        w.Viewport.ScrubTo(EmojiAsset.SecondsOf(9));
        double clock = w.Viewport.Time;
        double original = w.Graph.CurrentTime;
        w.Session.Editor.SetEmojiSpan("star", "hold", 7, 26);
        Assert.Equal(clock, w.Viewport.Time);
        AssertEditorTime(w, original + EmojiAsset.SecondsOf(1));
        w.Session.Editor.Undo();
        Assert.Equal(clock, w.Viewport.Time);
        AssertEditorTime(w, original);
    });

    [Fact]
    public void MutingAndRestoringClipRoleReprojectsTimeWithoutSeeking() => InEditor(w =>
    {
        PlaceNod(w);
        w.UpdateSelectedClipBlock(b => b.Repeat = 2);
        var role = w.Viewport.ShownClip!.Tracks[0].Role;
        w.Viewport.ScrubTo(.8);
        AssertEditorTime(w, .2);
        int seeks = 0;
        w.Viewport.TimeChanged += (_, _) => seeks++;
        w.Viewport.SetClipRoleMuted(role, true);
        Assert.Null(w.Viewport.EditMotion);
        AssertEditorTime(w, w.Viewport.EditTime);
        w.Viewport.SetClipRoleMuted(role, false);
        AssertEditorTime(w, .2);
        Assert.Equal(0, seeks);
        w.Dope.CurrentTime = 0;
        Assert.Equal(.6, w.Viewport.Time, 6);
        AssertEditorTime(w, .5);
        Assert.Equal(1, seeks);
    });

    [Theory]
    [InlineData("lock")]
    [InlineData("delete")]
    public void RemovedCurveFocusDoesNotLingerInTheDopeSheet(string change) => InEditor(w =>
    {
        w.Graph.SetVisibleAll(_ => true);
        w.Graph.SelectCurve(Body, false);
        Assert.Contains(Body, w.Dope.ActiveCurves);
        if (change == "lock") w.SharedFlags.SetLocked(Body, true);
        else w.Session.Editor.RemoveChannel("nod", Body.Node, Body.Kind);
        Assert.DoesNotContain(Body, w.Graph.SelectedCurves);
        Assert.DoesNotContain(Body, w.Dope.ActiveCurves);
        Assert.Empty(w.SharedSelection);
    });

    [Fact]
    public void ManualControllerChoiceSurvivesSharedKeySelectionAndRebindingRestoresFollow() => InEditor(w =>
    {
        w.Graph.SetVisibleAll(_ => true);
        var other = w.Graph.Curves.First(s => s.Curve.Node != Body.Node).Curve;
        w.Dope.Selection.Set([new KeyRef(other, 0)]);
        Assert.Equal(Body.Node, w.Viewport.SelectedNode);
        Assert.True(w.Dope.ActiveCurves.SetEquals([other]));
        PlaceNod(w);
        w.Graph.Selection.Set([new KeyRef(other, 0)]);
        Assert.Equal(other.Node, w.Viewport.SelectedNode);
        Assert.Same(w.Graph.Selection, w.Viewport.Selection);
        Assert.Same(w.Graph.Selection, w.Dope.Selection);
    });
}
