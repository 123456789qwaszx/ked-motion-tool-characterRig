using Avalonia;
using Avalonia.Media;
using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Preview;
using Mt.Authoring.Model;

namespace Mt.App.Views;

public sealed partial class ViewportView
{
    public bool ShowHandles { get; set; } = true;
    public bool Onion { get; set; }
    public bool Trail { get; set; }
    public bool CompareStart { get; set; }

    // 초상 비율에 맞춰 보기만 바꾼다. 캐릭터의 배치와 카메라 키는 그대로 둔다.
    public void FramePortrait(double fraction)
    {
        if (CurrentPortraitQuad() is not { } q || Bounds.Height <= 1) return;
        ResetView();
        Point a = ToControl(q.TopLeft), b = ToControl(q.TopRight);
        Point c = ToControl(q.BottomLeft), d = ToControl(q.BottomRight);
        Point top = a + (b - a) * 0.5, bottom = c + (d - c) * 0.5;
        double height = Math.Max(1, ((Vector)(bottom - top)).Length * fraction);
        double width = Math.Max(1, ((Vector)(b - a)).Length * (fraction == 1 ? 1 : fraction * 1.4));
        _viewZoom = Math.Clamp(0.88 * Math.Min(Bounds.Height / height, Bounds.Width / width), MinViewZoom, MaxViewZoom);
        Point center = new(Bounds.Width / 2, Bounds.Height / 2);
        _viewPan = (Vector)(center - (top + (bottom - top) * (fraction / 2))) * _viewZoom;
        InvalidateVisual();
    }

    private static readonly Pen TrailPen = new(new SolidColorBrush(Color.Parse("#B981D9FF")), 1.5);
    // 시간이나 확대율만 달라진 프레임에서는 궤적을 다시 계산하지 않는다.
    private readonly List<Vec2> _trailPoints = new();
    private MotionAsset? _trailMotion;

    private static readonly IBrush PreviousTint = new SolidColorBrush(Color.Parse("#63D1FF"));
    private static readonly IBrush NextTint = new SolidColorBrush(Color.Parse("#FF967A"));
    private static readonly IBrush StartTint = new SolidColorBrush(Color.Parse("#D9ACFF"));
    private static readonly IBrush LegendBackground = new SolidColorBrush(Color.Parse("#DC18202C"));
    public bool OnionSelectionOnly { get; set; }
    private IReadOnlySet<CurveRef> _guideCurves = new HashSet<CurveRef>();
    internal IReadOnlySet<CurveRef> GuideCurves
    {
        set
        {
            if (_guideCurves.SetEquals(value)) return;
            _guideCurves = value;
            if (Onion && OnionSelectionOnly) InvalidateVisual();
        }
    }

    internal readonly record struct GhostFrames(float? Previous, float? Next, bool Start);

    internal GhostFrames Neighbors(MotionAsset motion)
    {
        var curves = OnionSelectionOnly && _guideCurves.Count > 0 ? _guideCurves : null;
        var times = Onion ? _editor!.TimesFor(motion, curves) : Array.Empty<float>();
        float? previous = KeyTimes.Previous(times, EditTime);
        return new(previous, KeyTimes.Next(times, EditTime),
            CompareStart && EditTime > MotionRules.Tolerance && !(previous <= MotionRules.Tolerance));
    }

    private void DrawGuideLabels(DrawingContext context, GhostFrames frames)
    {
        double x = 8;
        void Tag(string text, IBrush tint)
        {
            var label = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, 11, tint);
            if (x + label.Width + 12 > Bounds.Width) return;
            context.FillRectangle(LegendBackground, new Rect(x, Bounds.Height - 26, label.Width + 12, 19), 3);
            context.DrawText(label, new Point(x + 6, Bounds.Height - 24));
            x += label.Width + 16;
        }
        if (frames.Start) Tag("시작 0f", StartTint);
        if (frames.Previous is { } prev) Tag($"이전 {TimeSnap.ToFrames(prev):0.##}f", PreviousTint);
        if (frames.Next is { } next) Tag($"다음 {TimeSnap.ToFrames(next):0.##}f", NextTint);
    }

    private GhostFrames DrawGuides(DrawingContext context)
    {
        if ((!Onion && !Trail && !CompareStart) || EditMotion is not { } motion ||
            (ContextActor ?? SelectedObject) is not { Visible: true } o || _rig is null || !ScenePreview.CanWear(_rig, o, motion) || _template is null) return default;
        var frames = Neighbors(motion);
        double offset = ClipBlockTimeOffset;
        void Ghost(double time, IBrush tint)
        {
            if (PoseAt(time + offset) is not { } pose) return;
            using (context.PushOpacity(0.33)) DrawObject(context, pose, o, false, tint);
        }
        if (frames.Start) Ghost(0, StartTint);
        if (frames.Previous is { } prev) Ghost(prev, PreviousTint);
        if (frames.Next is { } next) Ghost(next, NextTint);
        if (!Trail || ShownClip != null || _previewCache?.Preview != null ||
            ScenePreview.ImageKeyOf(_template, o) is not { } image) return frames;
        if (!ReferenceEquals(_trailMotion, motion))
        {
            _trailPoints.Clear();
            int count = Math.Clamp((int)Math.Ceiling(motion.Duration * 30), 2, 60);
            for (int i = 0; i <= count; i++)
            {
                if (PoseAt(motion.Duration * i / count) is not { } pose) continue;
                var quad = PortraitLayout.VisualQuad(pose, image, AspectOf(o));
                _trailPoints.Add((quad.TopLeft + quad.BottomRight) * 0.5f);
            }
            _trailMotion = motion;
        }

        Point? last = null;
        foreach (var center in _trailPoints)
        {
            Point point = ToControl(center);
            if (last is { } p) context.DrawLine(TrailPen, p, point);
            context.DrawEllipse(Brushes.SkyBlue, null, point, 2, 2);
            last = point;
        }
        return frames;
    }
}
