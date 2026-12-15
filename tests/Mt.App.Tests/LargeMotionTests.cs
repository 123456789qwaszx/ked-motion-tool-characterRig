using System.Diagnostics;
using Avalonia;
using Avalonia.Media.Imaging;
using Ked.Presentation.Core;
using Mt.App.Views;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Rig;

namespace Mt.App.Tests;

public sealed class LargeMotionTests
{
    [Fact]
    public void ViewportAndStackedLanesRefreshOnEditMuteAndHistory() => HeadlessUi.Run(() =>
    {
        var editor = TestDocuments.Nod();
        var graph = new GraphEditorView { Stacked = true };
        graph.Measure(new Size(960, 400));
        graph.Arrange(new Rect(0, 0, 960, 400));
        graph.Bind(editor, "nod");
        var curve = graph.Curves.Single().Curve;
        var view = new ViewportView();
        view.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
        float Read() => view.ComponentValue(curve.Node, curve.Kind, curve.Axis)!.Value;
        float observed = 0;
        editor.Changed += (_, _) => observed = Read();
        view.Bind(editor, "nod");
        view.ScrubTo(.3);
        Assert.Equal(-18f, Read(), 3);
        view.Flags.SetMuted(curve, true);
        Assert.Equal(0f, Read(), 3);
        view.Flags.SetMuted(curve, false);
        Assert.Equal(-18f, Read(), 3);

        var initial = graph.Lanes().Single();
        graph.SetVisible(curve, false);
        Assert.Empty(graph.Lanes());
        graph.SetVisibleAll(_ => true);
        Assert.Equal(initial, graph.Lanes().Single());
        void Change(float value) => editor.SetKeys("nod", curve.Node, curve.Kind, curve.Axis,
            [TestDocuments.Key(0, 0), TestDocuments.Key(.3f, value), TestDocuments.Key(.6f, 0)]);
        Change(-51);
        Assert.Equal(-51f, observed, 3);
        Assert.NotEqual(initial, graph.Lanes().Single());
        editor.Undo();
        Assert.Equal(-18f, Read(), 3);
        Assert.Equal(initial, graph.Lanes().Single());
        editor.BeginGesture(MotionChangeKind.Keys);
        Change(-90);
        Assert.Equal(-90f, Read(), 3);
        editor.GestureChanged();
        Assert.Equal(-90f, observed, 3);
        editor.CancelGesture();
        Assert.Equal(-18f, Read(), 3);
        editor.Redo();
        Assert.Equal(-51f, Read(), 3);
        view.Bind(TestDocuments.Nod(), "nod");
        view.ScrubTo(.3);
        Assert.Equal(-18f, Read(), 3);
    });

    // 같은 문서를 일반 회귀 검사와 선택 실행하는 Release 측정에 사용한다.
    private static MotionEditor Create()
    {
        var motion = new MotionAsset { Name = "large", Rig = "character", Duration = 34 };
        string[] nodes = ["CharacterPortrait_Track_Move", "CharacterPortrait_Shake", "CharSlot_Track", "CharacterPortrait_VisualOffset"];
        foreach (string node in nodes)
        {
            var channel = new ChannelAsset { Node = node, Kind = ChannelKind.Position };
            foreach (Axis axis in new[] { Axis.X, Axis.Y, Axis.Z })
            {
                var curve = new ComponentCurve();
                for (int i = 0; i < 1000; i++)
                    curve.Keys.Add(TestDocuments.Key(i / 30f, MathF.Sin(i * .05f + (int)axis) * 20));
                channel.Set(axis, curve);
            }
            motion.Channels.Add(channel);
        }
        return new MotionEditor(new MotionDocument { Motions = [motion] });
    }

    [Fact]
    public void ReselectDenseCurve() => HeadlessUi.Run(() =>
    {
        const int count = 12000;
        var motion = new MotionAsset { Name = "many", Duration = 500, Rig = "character" };
        var axis = new CurveRef("body", ChannelKind.Position, Axis.Y);
        var curve = new ComponentCurve();
        motion.Channels.Add(new ChannelAsset { Node = axis.Node, Kind = axis.Kind, Y = curve });
        var targets = new List<(CurveRef, float)>(count);
        for (int i = 0; i < count; i++)
        {
            curve.Keys.Add(TestDocuments.Key(i / 30f, 1));
            targets.Add((axis, i / 30f));
        }
        var graph = new GraphEditorView();
        graph.Measure(new Size(1280, 500));
        graph.Arrange(new Rect(0, 0, 1280, 500));
        graph.Bind(new MotionEditor(new MotionDocument { Motions = [motion] }), motion.Name);
        void Reselect() => graph.Selection.SetByTime(motion, targets);
        Reselect();
        Assert.Equal(count, graph.Selection.Count);
        Assert.All(graph.Selection, key => Assert.Equal(key.Index / 30f, key.Resolve(motion)!.T));

        if (Environment.GetEnvironmentVariable("MT_RESELECT") is not { } output) return;
        graph.Selection.Clear();
        Reselect(); // 두 번째 예열
        var samples = new List<double>();
        for (int i = 0; i < 7; i++)
        {
            graph.Selection.Clear();
            long start = Stopwatch.GetTimestamp();
            Reselect();
            samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Assert.Equal(count, graph.Selection.Count);
        }

        samples.Sort();
        File.WriteAllText(output, FormattableString.Invariant($"reselect-12000 median={samples[3]:F3} ms"));
    });

    [Fact]
    public void LargeMotionRoundTrip() => HeadlessUi.Run(() =>
    {
        var editor = Create();
        var viewport = new ViewportView();
        viewport.SetRig(RigSchemaFile.Load(TestDocuments.FixturePath("rig-schemas.json")));
        viewport.Bind(editor, "large");
        var graph = new GraphEditorView { Stacked = true };
        graph.Measure(new Size(1280, 500));
        graph.Arrange(new Rect(0, 0, 1280, 500));
        graph.Bind(editor, "large");
        var first = graph.Curves[0].Curve;
        var key = new KeyRef(first, 500);
        Point? before = graph.ScreenPositionOf(key);
        Assert.NotNull(before);
        Assert.NotNull(viewport.SelectedObject);
        Assert.NotNull(viewport.PoseAt(12));
        Assert.Equal(12, graph.Curves.Count);
        editor.SetDuration("large", 35);
        editor.Undo();
        Assert.Equal(before, graph.ScreenPositionOf(key));
        Assert.Equal(34f, viewport.Motion!.Duration);

        if (Environment.GetEnvironmentVariable("MT_LARGE_MOTION") is not { } output) return;
        var curves = graph.Curves.Select(c => c.Curve.Resolve(viewport.Motion!)!.Keys).ToList();
        var results = new List<string> { $"authoring {typeof(MotionEditor).Assembly.ManifestModule.ModuleVersionId}" };
        var longMotion = new MotionAsset();
        var longCurve = new ComponentCurve();
        for (int i = 0; i < 12000; i++) longCurve.Keys.Add(TestDocuments.Key(i / 30f, 0));
        longMotion.Channels.Add(new ChannelAsset { Y = longCurve });
        Measure("key-times-12x1000", 1, () => KeyTimes.All(viewport.Motion!));
        Measure("key-times-1x12000", 1, () => KeyTimes.All(longMotion));
        Measure("key-times-reused", 100, () => editor.TimesFor(viewport.Motion!));
        Measure("sample-12x1000", 1, () =>
        {
            foreach (var keys in curves) CurveSampler.Sample(keys, 0, 34, 640);
        });
        Measure("stacked-512-points", 1, () =>
        {
            for (int i = 0; i < 512; i++) graph.ScreenOfForTest(first, i / 30d, i % 20);
        });
        if (RenderShots.Directory != null)
        {
            graph.SetVisibleAll(c => c.Node == first.Node);
            using var bitmap = new RenderTargetBitmap(new PixelSize(1280, 500));
            Measure("stacked-render-3000", 1, () => bitmap.Render(graph));
        }
        double seconds = 0;
        Measure("viewport-pose", 100, () => viewport.PoseAt(seconds = (seconds + .13) % 33));

        // 그래프와 뷰포트를 연결한 상태에서 두 축을 묶어 편집한다. 렌더링은 별도 항목이다.
        var selected = graph.Curves.Take(2).Select(c => new KeyRef(c.Curve, 500)).ToList();
        Measure("graph-two-axis-edit", 1, () => ((IGraphEditor)editor).Batch(() =>
            editor.SetKeyValues("large", selected, k => k.V + 1)));
        Measure("graph-two-axis-undo-redo", 1, () => { editor.Undo(); editor.Redo(); });

        // 화면 알림 비용과 이력 자체의 비용을 분리한다.
        var history = Create();
        int n = 35;
        Measure("history-edit", 1, () => history.SetDuration("large", n++));
        Measure("undo-redo-pair", 1, () => { history.Undo(); history.Redo(); });
        File.WriteAllLines(output, results);

        void Measure(string name, int repeat, Action operation)
        {
            var times = new List<double>();
            var bytes = new List<long>();
            for (int i = -2; i < 7; i++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                long clock = Stopwatch.GetTimestamp();
                for (int j = 0; j < repeat; j++) operation();
                double ms = Stopwatch.GetElapsedTime(clock).TotalMilliseconds;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
                if (i < 0) continue;
                times.Add(ms / repeat);
                bytes.Add(allocated / repeat);
            }
            results.Add(FormattableString.Invariant($"{name} {times.Order().ElementAt(3):F4} {bytes.Order().ElementAt(3)}"));
        }
    });
}
