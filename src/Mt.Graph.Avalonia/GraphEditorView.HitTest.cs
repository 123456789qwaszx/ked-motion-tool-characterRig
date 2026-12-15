using Avalonia;
using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.App.Views;

public sealed partial class GraphEditorView
{
    private List<(KeyRef Item, Pixel At)> KeyCandidates(MotionAsset motion)
    {
        var candidates = new List<(KeyRef, Pixel)>();

        foreach (CurveSlot slot in _curves)
        {
            if (!slot.Visible || _flags.IsLocked(slot.Curve) || slot.Curve.Resolve(motion) is not { } curve)
            {
                continue;
            }

            for (int i = 0; i < curve.Keys.Count; i++)
            {
                candidates.Add((new KeyRef(slot.Curve, i), ToPixel(ScreenOf(slot.Curve, curve.Keys[i].T, curve.Keys[i].V))));
            }
        }

        return candidates;
    }

    private bool TryHitHandle(MotionAsset motion, Pixel at, out KeyRef key, out bool inward)
    {
        if (GraphHitTest.TryNearest(HandleCandidates(motion), at, GraphHitTest.HandleRadius, out (KeyRef Key, bool Inward) hit))
        {
            key = hit.Key;
            inward = hit.Inward;
            return true;
        }

        key = default;
        inward = false;
        return false;
    }

    /// <summary>고른 키들의 핸들 끝(in·out) 픽셀 — 핸들 클릭·박스 선택의 후보.</summary>
    private List<((KeyRef Key, bool Inward) Item, Pixel At)> HandleCandidates(MotionAsset motion)
    {
        var candidates = new List<((KeyRef Key, bool Inward) Item, Pixel At)>();

        foreach (KeyRef keyRef in _selection)
        {
            if (ChannelKinds.IsAlwaysStepped(keyRef.Curve.Kind) || _flags.IsLocked(keyRef.Curve) || keyRef.Curve.Resolve(motion) is not { } curve || keyRef.Index < 0 || keyRef.Index >= curve.Keys.Count)
            {
                continue;
            }

            KeyAsset k = curve.Keys[keyRef.Index];
            Pixel origin = ToPixel(ScreenOf(keyRef.Curve, k.T, k.V));

            if (keyRef.Index > 0)
            {
                candidates.Add(((keyRef, true), HandleMath.HandleEnd(origin, k.InTangent, inward: true, CameraOf(keyRef.Curve))));
            }

            if (keyRef.Index < curve.Keys.Count - 1)
            {
                candidates.Add(((keyRef, false), HandleMath.HandleEnd(origin, k.OutTangent, inward: false, CameraOf(keyRef.Curve))));
            }
        }

        return candidates;
    }

    /// <summary>선택 키들의 화면 둘레. 없으면 null.</summary>
    private Rect? SelectionScreenBounds(MotionAsset motion)
    {
        double left = double.PositiveInfinity, top = double.PositiveInfinity, right = double.NegativeInfinity, bottom = double.NegativeInfinity;

        foreach (KeyRef keyRef in _selection)
        {
            if (keyRef.Resolve(motion) is not { } k)
            {
                continue;
            }

            Point p = ScreenOf(keyRef.Curve, k.T, k.V);
            left = Math.Min(left, p.X);
            right = Math.Max(right, p.X);
            top = Math.Min(top, p.Y);
            bottom = Math.Max(bottom, p.Y);
        }

        return double.IsInfinity(left) ? null : new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>선택 키들의 가운데(시각·값) — 스케일 툴의 피벗.</summary>
    private GraphPoint SelectionCenter(MotionAsset motion)
    {
        var keys = new List<KeyAsset>();

        foreach (KeyRef keyRef in _selection)
        {
            if (keyRef.Resolve(motion) is { } k)
            {
                keys.Add(k);
            }
        }

        return CurveSampler.TryBounds(keys, out double t0, out double t1, out double v0, out double v1)
            ? new GraphPoint((t0 + t1) / 2, (v0 + v1) / 2)
            : new GraphPoint(CurrentTime, 0);
    }

    // 클릭, 더블클릭과 박스 선택은 같은 구간을 같은 해상도로 검사한다.
    private IEnumerable<(CurveRef Curve, List<Pixel> Points)> EditablePolylines(MotionAsset motion)
    {
        GraphPoint left = ToGraph(new Point(Plot.X, Plot.Y));
        GraphPoint right = ToGraph(new Point(Plot.Right, Plot.Y));

        foreach (CurveSlot slot in _curves)
        {
            if (!slot.Visible || _flags.IsLocked(slot.Curve) || slot.Curve.Resolve(motion) is not { } curve || curve.Keys.Count == 0)
            {
                continue;
            }

            List<Pixel> polyline = CurveSampler.Sample(curve.Keys, left.T, right.T, 256).Select(p => ToPixel(ScreenOf(slot.Curve, p.T, p.V))).ToList();
            yield return (slot.Curve, polyline);
        }
    }

    private bool TryHitCurve(MotionAsset motion, Pixel at, double radius, out CurveRef hit)
    {
        hit = default;
        double best = radius;
        foreach (var (curve, points) in EditablePolylines(motion))
        {
            double distance = GraphHitTest.DistanceToPolyline(points, at);
            if (distance < best)
            {
                best = distance;
                hit = curve;
            }
        }
        return best < radius;
    }

    private IEnumerable<CurveRef> CurvesInBox(MotionAsset motion, Pixel a, Pixel b)
    {
        foreach (var (curve, points) in EditablePolylines(motion))
            if (GraphHitTest.PolylineIntersectsBox(points, a, b)) yield return curve;
    }
}
