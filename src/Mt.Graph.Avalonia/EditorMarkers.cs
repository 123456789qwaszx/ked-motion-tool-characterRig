using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Mt.Authoring.Graph;

namespace Mt.App.Views;

/// <summary>공통 눈금 표시. 재생 헤드와 이동 중인 키의 시간 단위를 일치시킨다.</summary>
public static class EditorMarkers
{
    public static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#5DDBF5"));
    public static readonly Pen HeadPen = new(Accent, 1.25);
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#102334"));
    private static readonly IBrush Tip = new SolidColorBrush(Color.Parse("#ED14202C"));

    public static string Stamp(double time, TimeDisplay display)
        => TimeText.Format(time, display) + (display == TimeDisplay.Frames ? "f" : "");

    public static string Collision(float time, TimeDisplay display)
        => $"{Stamp(time, display)} · 같은 축에 키가 겹칩니다 · 놓으면 취소";

    private static readonly Pen BracketPen = new(Brushes.LightGray, 1.5);

    public static void Brackets(DrawingContext context, Rect ruler, double start, double end)
    {
        void Edge(double x, int direction)
        {
            if (x < ruler.Left || x > ruler.Right) return;
            var point = new Point(x, ruler.Bottom - 2);
            context.DrawLine(BracketPen, point, point + new Vector(0, -6));
            context.DrawLine(BracketPen, point, point + new Vector(direction * 5, 0));
        }
        if (end <= start) return;
        Edge(start, 1);
        Edge(end, -1);
    }

    public static void Diamond(DrawingContext context, Point center, double radius, IBrush brush)
    {
        var x = new Vector(radius, 0);
        var y = new Vector(0, radius);
        var diamond = new PolylineGeometry(new[] { center - y, center + x, center + y, center - x, center - y }, true);
        context.DrawGeometry(brush, null, diamond);
    }

    public static void Playhead(DrawingContext context, Rect bounds, double x, double time, TimeDisplay display)
    {
        if (x < bounds.Left || x > bounds.Right || bounds.Width < 2) return;
        var label = Text(Stamp(time, display), Ink);
        double width = label.Width + 10;
        double left = Math.Clamp(x - width / 2, bounds.Left, Math.Max(bounds.Left, bounds.Right - width));
        context.DrawLine(HeadPen, new Point(x, bounds.Top + 14), new Point(x, bounds.Bottom));
        context.FillRectangle(Accent, new Rect(left, bounds.Top, width, 15), 2);
        context.DrawText(label, new Point(left + 5, bounds.Top + 1));
    }

    public static void DragLabel(DrawingContext context, Rect plot, Point pointer, string text)
    {
        var label = Text(text, Brushes.WhiteSmoke);
        double width = label.Width + 16;
        var rect = new Rect(Math.Clamp(pointer.X + 12, plot.Left, Math.Max(plot.Left, plot.Right - width)),
            Math.Clamp(pointer.Y - 34, plot.Top, Math.Max(plot.Top, plot.Bottom - 24)), width, 24);
        context.DrawRectangle(Tip, HeadPen, rect, 4, 4);
        context.DrawText(label, new Point(rect.X + 8, rect.Y + 5));
    }

    private static FormattedText Text(string text, IBrush brush)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, brush);
}
