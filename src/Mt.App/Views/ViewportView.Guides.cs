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

    private void DrawGuides(DrawingContext context)
    {
        if ((!Onion && !Trail && !CompareStart) || Motion is not { } motion ||
            SelectedObject is not { Visible: true } o || !CanWear(o) || _template is null) return;
        void Ghost(RectNodeTree? pose)
        {
            if (pose is null) return;
            using (context.PushOpacity(0.23)) DrawObject(context, pose, o, false);
        }
        if (CompareStart) Ghost(PoseAt(0));
        if (Onion)
        {
            var times = KeyTimes.All(motion);
            if (KeyTimes.Previous(times, Time) is { } prev && prev < Time) Ghost(PoseAt(prev));
            if (KeyTimes.Next(times, Time) is { } next && next > Time) Ghost(PoseAt(next));
        }
        if (!Trail || ScenePreview.ImageKeyOf(_template, o) is not { } image) return;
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
    }
}
