using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ked.Presentation.Core;
using Mt.App.Views;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;
using Mt.Authoring.Rig;
using Mt.Authoring.Serialization;

namespace Mt.App.Tests;

public class ViewportEvaluationTests
{
    private const string Move = "CharacterPortrait_Track_Move";

    private static void WithView(Action<Window, ViewportView, MotionEditor> test) => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var view = new ViewportView { SelectedNode = Move };
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        try
        {
            view.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
            view.Bind(editor, "nod");
            Dispatcher.UIThread.RunJobs();
            test(window, view, editor);
        }
        finally { window.Close(); }
    });

    private static void Capture(Window window, string name)
    {
        if (RenderShots.Directory is not { } dir) return;
        Directory.CreateDirectory(dir);
        Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(dir, $"viewport-{name}.png"), new PngBitmapEncoderOptions());
    }

    [Fact]
    public void HeldPoseAndGuidesLeaveSampledMotionUntouched() => WithView((window, view, editor) =>
    {
        view.Onion = view.Trail = true;
        string node = view.SelectedObject!.KeyOf(Move);
        long state = editor.StateId;
        view.ScrubTo(.3);
        float y = view.CurrentPose()!.GetState(node).AnchoredPosition.Y;
        Capture(window, "motion");
        view.HoldScrubTo(.45);
        view.EndHoldScrub();
        Assert.Equal(y, view.CurrentPose()!.GetState(node).AnchoredPosition.Y);
        Assert.NotEqual(y, view.PoseAt(.45)!.GetState(node).AnchoredPosition.Y);
        Capture(window, "held");
        view.ScrubTo(.6);
        Assert.Equal(view.TemplateTree!.GetState(node), view.CurrentPose()!.GetState(node));
        Assert.Equal(state, editor.StateId);
    });

    [Fact]
    public void RepeatedClipUsesOneTimeForPoseEditingAndKeyNavigation() => WithView((window, view, editor) =>
    {
        editor.AddClip("take");
        editor.AddClipRole("take", "lead", "character", "s1");
        editor.AddClipTrack("take", "lead");
        editor.AddClipBlock("take", 0, "nod", .5f);
        editor.UpdateClipBlock("take", 0, 0, new ClipBlock { Motion = "nod", At = .5f, Repeat = 3, Mode = MotionChannelMode.Relative });
        editor.SetClipDuration("take", 3);
        view.BindClip(editor, "take");
        view.ClipBlockContext = (0, 0);
        var motion = editor.Document.Find("nod")!;
        var block = view.ShownClip!.Tracks[0].Blocks[0];
        double boundary = .5 + motion.Duration;
        view.ScrubTo(.25);
        Assert.Null(view.EditMotion);
        view.ScrubTo(boundary);
        Assert.Equal(0, view.CycleOf(block, motion).Cycle);
        Assert.Equal(motion.Duration, view.EditTime, 6);
        view.ScrubTo(boundary + .01);
        Assert.Equal(1, view.CycleOf(block, motion).Cycle);
        Assert.Equal(boundary, view.ClipBlockTimeOffset, 6);
        Assert.True(view.JumpToNextKey());
        Assert.Equal(.3, view.EditTime, 5);
        Assert.Equal(-18, view.CurrentPortraitQuad()!.Value.Center.Y, 3);
        Assert.Contains(view.ContextKeyTimes(), t => Math.Abs(t - view.Time) < 1e-5);
        Capture(window, "repeat");
        view.SetClipRoleMuted("lead", true);
        Assert.Null(view.EditMotion);
        Assert.Empty(view.ContextKeyTimes());
        Assert.Equal(0, view.CurrentPortraitQuad()!.Value.Center.Y, 3);
        Capture(window, "muted");
        view.SetClipRoleMuted("lead", false);
        view.ScrubTo(2.5);
        Assert.Null(view.EditMotion);
    });

    private static MotionEditor ShowStar(ViewportView view)
    {
        string path = Path.Combine(EmojiExampleWindow.RepoRoot(), "examples", "emoji", "emoji-examples.motion-authoring.json");
        var editor = new MotionEditor(MotionDocumentJson.Read(File.ReadAllText(path)));
        view.BindEmoji(editor, "star");
        return editor;
    }

    [Fact]
    public void SwitchingSourcesNotifiesOnlyTheReadyClock() => WithView((_, view, editor) =>
    {
        editor.AddClip("take");
        editor.SetClipDuration("take", 2);
        var seen = new List<(string? Clip, string? Emoji, double Duration)>();
        view.TimeChanged += (_, _) => seen.Add((view.ClipName, view.EmojiName, view.Clock.Duration));
        view.BindClip(editor, "take");
        var clip = Assert.Single(seen);
        Assert.Equal("take", clip.Clip);
        Assert.Null(clip.Emoji);
        Assert.Equal(2, clip.Duration);
        seen.Clear();
        ShowStar(view);
        var emoji = Assert.Single(seen);
        Assert.Null(emoji.Clip);
        Assert.Equal("star", emoji.Emoji);
        Assert.Equal(view.ShownEmoji!.Timeline.Duration, emoji.Duration, 6);
    });

    [Fact]
    public void EmojiLifeMapsTheRenderedFrameBackToTheSourceSpan() => WithView((window, view, _) =>
    {
        ShowStar(view);
        view.ScrubTo(EmojiAsset.SecondsOf(8));
        Assert.Equal(view.Time, view.EmojiTimelineTime);
        Capture(window, "timeline");
        view.EmojiHoldCycles = 2;
        view.EmojiLife = true;
        foreach (var (sample, span) in new[] { (2, "in"), (9, "hold"), (29, "hold"), (48, "out") })
        {
            view.ScrubTo(EmojiAsset.SecondsOf(sample));
            var moment = view.EmojiCurrentMoment()!.Value;
            Assert.Equal(span, moment.Clip!.Name);
            int start = view.ShownEmoji!.FindSpan(span)!.Start;
            Assert.Equal(EmojiAsset.SecondsOf(start + moment.Frame), view.EmojiTimelineTime!.Value, 5);
            Assert.True(view.EmojiNow()!.Visible);
            Capture(window, $"life-{sample}");
        }
        view.ScrubTo(view.Clock.Duration);
        Assert.False(view.EmojiNow()!.Visible);
        Assert.Null(view.EmojiTimelineTime);
    });

    [Fact]
    public void EmojiGestureShowsUncommittedKeysAndRollsBackWithoutRevisionChange() => WithView((window, view, _) =>
    {
        var editor = ShowStar(view);
        var emoji = view.ShownEmoji!;
        view.ScrubTo(EmojiAsset.SecondsOf(8));
        float Alpha() => view.EmojiNow()!.Alpha;
        float original = Alpha();
        long revision = editor.Revision;
        editor.BeginGesture(MotionChangeKind.Keys);
        foreach (float alpha in new[] { .25f, .75f })
        {
            editor.KeyComponents(emoji.Timeline.Name, EmojiRigFrame.Builtin.OffsetNode, ChannelKind.Alpha,
                (float)view.Time, [(Axis.X, alpha)], TangentMode.Flat);
            editor.GestureChanged();
            Assert.Equal(revision, editor.Revision);
            Assert.Equal(alpha, Alpha(), 4);
        }
        editor.CancelGesture();
        Assert.Equal(original, Alpha());
        Assert.Equal(revision, editor.Revision);
    });

    [Fact]
    public void EmojiTangentPreviewFollowsTheLatestHandleAndClearsOnCancel() => WithView((window, view, _) =>
    {
        var editor = ShowStar(view);
        var timeline = view.ShownEmoji!.Timeline;
        var node = EmojiRigFrame.Builtin.ImageNodeOf("body");
        var curve = new CurveRef(node, ChannelKind.Alpha, Axis.X);
        view.ScrubTo(EmojiAsset.SecondsOf(8));
        float Alpha() => Assert.Single(view.EmojiNow()!.Rigs).Alpha;
        float original = Alpha();
        long state = editor.StateId;
        var key = TestDocuments.Key(0, .25f);
        var preview = new TangentPreview(timeline, new Dictionary<CurveRef, List<KeyAsset>> { [curve] = [key] });
        view.SetTangentPreview(preview);
        Assert.Equal(.25f, Alpha(), 4);
        key.V = .5f;
        view.SetTangentPreview(preview);
        Assert.Equal(.5f, Alpha(), 4);
        view.SetTangentPreview(null);
        Assert.Equal(original, Alpha());
        Assert.Equal(state, editor.StateId);
    });
}
