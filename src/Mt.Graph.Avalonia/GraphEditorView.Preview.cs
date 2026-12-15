using Avalonia;
using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.App.Views;

public sealed partial class GraphEditorView
{
    private readonly List<((KeyRef Key, bool Inward) Handle, Pixel End)> _handleDrag = new();
    private readonly Dictionary<CurveRef, List<KeyAsset>> _preview = new();
    private readonly Dictionary<KeyRef, KeyAsset> _previewKeys = new();

    public event Action<TangentPreview?>? TangentPreviewChanged;
    private TangentPreview? _tangentPreview;

    private void ClearTangentPreview()
    {
        if (_tangentPreview is null) return;
        _tangentPreview = null;
        TangentPreviewChanged?.Invoke(null);
    }

    private void BeginPreview(MotionAsset motion, IEnumerable<CurveRef> curves)
    {
        _preview.Clear();
        _previewKeys.Clear();

        foreach (CurveRef curveRef in curves)
        {
            if (curveRef.Resolve(motion) is not { } curve)
            {
                continue;
            }

            var copy = new List<KeyAsset>();

            for (int i = 0; i < curve.Keys.Count; i++)
            {
                KeyAsset k = curve.Keys[i];
                var clone = new KeyAsset
                {
                    T = k.T, V = k.V, InTangent = k.InTangent, OutTangent = k.OutTangent, Tangent = k.Tangent, Broken = k.Broken,
                };
                copy.Add(clone);
                _previewKeys[new KeyRef(curveRef, i)] = clone;
            }

            _preview[curveRef] = copy;
        }
    }

    private void PreviewDrag(MotionAsset motion, double dx, double dy, bool shift)
    {
        switch (_drag)
        {
            case Drag.Scale:
                ScaleSelectionPreview(motion, dx, dy, shift);
                break;
            case Drag.RegionLeft:
            case Drag.RegionRight:
            case Drag.RegionTop:
            case Drag.RegionBottom:
                RegionScalePreview(motion, _dragNow);
                break;
            case Drag.Keys:
                MoveSelectionPreview(motion, dx, dy, shift);
                break;
            case Drag.KeysAxis:
                _horizontalAxis ??= Math.Abs(dx) >= Math.Abs(dy);
                MoveSelectionPreview(motion, _horizontalAxis.Value ? dx : 0, _horizontalAxis.Value ? 0 : dy,
                    axisLock: false, wholeSnap: shift);
                break;
            case Drag.InHandle:
            case Drag.OutHandle:
            case Drag.Handles:
                PreviewHandles(motion, dx, dy);
                break;
        }
    }

    private void PreviewHandles(MotionAsset motion, double dx, double dy)
    {
        if (_drag == Drag.Handles)
        {
            foreach (((KeyRef key, bool inward), Pixel end) in _handleDrag)
                ApplyHandleSlope(motion, key, inward, new Pixel(end.X + dx, end.Y + dy));
        }
        else
        {
            ApplyHandleSlope(motion, _handleKey, _drag == Drag.InHandle, ToPixel(_dragNow));
        }
        _tangentPreview ??= new TangentPreview(motion, _preview);
        TangentPreviewChanged?.Invoke(_tangentPreview);
    }

    private void MoveSelectionPreview(MotionAsset motion, double dx, double dy, bool axisLock, bool wholeSnap = false)
    {
        if (axisLock)
        {
            if (Math.Abs(dx) >= Math.Abs(dy))
            {
                dy = 0;
            }
            else
            {
                dx = 0;
            }
        }

        GraphPoint delta = Camera.DeltaToGraph(dx, dy);

        foreach (KeyRef keyRef in _selection)
        {
            if (keyRef.Resolve(motion) is not { } original || !_previewKeys.TryGetValue(keyRef, out KeyAsset? preview))
            {
                continue;
            }

            // 값의 변위는 그 곡선의 칸의 눈금으로 — 종류별 칸이면 칸마다 한 픽셀의 값이 다르다.
            double t = original.T + delta.T;
            double v = original.V + CameraOf(keyRef.Curve).DeltaToGraph(dx, dy).V;

            if (wholeSnap)
            {
                // Shift: 정확히 1fr·2fr… 정수 프레임, 값은 정수.
                t = Math.Round(t * TimeSnap.FramesPerSecond) / TimeSnap.FramesPerSecond;
                v = Math.Round(v);
            }
            else
            {
                t = SnapTime(t);
                v = SnapValue((float)v);
            }

            preview.T = (float)Math.Max(0, t);
            preview.V = (float)v;
        }

        if (SoftDrag)
        {
            SoftFollowPreview(motion, dx, dy);
        }
    }

    // 부드럽게 끌기 — 고르지 않은 곁의 키가 값만 덜 따라온다(시각은 그대로 — 차례가 뒤집히지 않는다).
    private void SoftFollowPreview(MotionAsset motion, double dx, double dy)
    {
        foreach ((CurveRef curveRef, List<KeyAsset> keys) in _preview)
        {
            if (curveRef.Resolve(motion) is not { } original)
            {
                continue;
            }

            List<float> picked = _selection.Where(k => k.Curve == curveRef && k.Index < original.Keys.Count).Select(k => original.Keys[k.Index].T).ToList();

            if (picked.Count == 0)
            {
                continue;
            }

            double dv = CameraOf(curveRef).DeltaToGraph(dx, dy).V;

            for (int i = 0; i < keys.Count && i < original.Keys.Count; i++)
            {
                if (_selection.Contains(new KeyRef(curveRef, i)))
                {
                    continue;
                }

                KeyAsset from = original.Keys[i];
                double weight = Mt.Authoring.Graph.SoftDrag.Weight(picked.Min(t => Math.Abs(t - from.T)), SoftRadius);
                keys[i].V = (float)(from.V + dv * weight);
            }
        }
    }

    private float SnapValue(float value) => ValueSnapEnabled ? MathF.Round(value) : value;

    /// <summary>리전 모서리 드래그 — 한 축만, 반대쪽 모서리(<see cref="_scalePivot"/>, 보기값) 기준. 시간 축은 값을 안 건드린다.</summary>
    private void RegionScalePreview(MotionAsset motion, Point position)
    {
        GraphPoint at = _regionCurve is { } regionCurve ? ToGraphOf(regionCurve, position) : ToGraph(position);
        double timeFactor = 1;
        double valueFactor = 1;

        if (_drag is Drag.RegionLeft or Drag.RegionRight)
        {
            double span = _regionEdge - _scalePivot.T;
            timeFactor = Math.Abs(span) < 1e-9 ? 1 : Math.Max(0.01, (at.T - _scalePivot.T) / span);
        }
        else
        {
            double span = _regionEdge - _scalePivot.V;
            valueFactor = Math.Abs(span) < 1e-9 ? 1 : (at.V - _scalePivot.V) / span;
        }

        foreach (KeyRef keyRef in _selection)
        {
            if (keyRef.Resolve(motion) is not { } original || !_previewKeys.TryGetValue(keyRef, out KeyAsset? preview))
            {
                continue;
            }

            preview.T = (float)Math.Max(0, SnapTime(_scalePivot.T + (original.T - _scalePivot.T) * timeFactor));
            preview.V = SnapValue((float)(_scalePivot.V + (original.V - _scalePivot.V) * valueFactor));
        }
    }

    /// <summary>스케일 툴 — 오른쪽으로 끌면 시간이, 위로 끌면 값이 피벗 기준으로 늘어난다(1px = 1%). Shift = 한 축만.</summary>
    private void ScaleSelectionPreview(MotionAsset motion, double dx, double dy, bool axisLock)
    {
        if (axisLock)
        {
            if (Math.Abs(dx) >= Math.Abs(dy))
            {
                dy = 0;
            }
            else
            {
                dx = 0;
            }
        }

        double timeFactor = Math.Max(0.01, 1 + dx / 100.0);
        double valueFactor = 1 - dy / 100.0;

        foreach (KeyRef keyRef in _selection)
        {
            if (keyRef.Resolve(motion) is not { } original || !_previewKeys.TryGetValue(keyRef, out KeyAsset? preview))
            {
                continue;
            }

            preview.T = (float)Math.Max(0, SnapTime(_scalePivot.T + (original.T - _scalePivot.T) * timeFactor));
            preview.V = SnapValue((float)(_scalePivot.V + (original.V - _scalePivot.V) * valueFactor));
        }
    }

    /// <summary>MMB 핸들 드래그 시작 — 고른 핸들 끝의 지금 픽셀을 기억하고 그 커브들을 미리보기로 든다.</summary>
    private bool BeginHandleDrag(MotionAsset motion)
    {
        _handleDrag.Clear();

        foreach ((KeyRef key, bool inward) in _selectedHandles)
        {
            if (_flags.IsLocked(key.Curve) || ChannelKinds.IsAlwaysStepped(key.Curve.Kind) ||
                key.Resolve(motion) is not { } k)
            {
                continue;
            }

            Pixel origin = ToPixel(ScreenOf(key.Curve, k.T, k.V));
            _handleDrag.Add(((key, inward), HandleMath.HandleEnd(origin, (inward ? k.InTangent : k.OutTangent), inward, CameraOf(key.Curve))));
        }

        if (_handleDrag.Count == 0)
        {
            return false;
        }

        BeginPreview(motion, _handleDrag.Select(h => h.Handle.Key.Curve).Distinct());
        return true;
    }

    /// <summary>핸들 끝 픽셀 → 기울기 미리보기. 끊긴 키는 그쪽만, 아니면 양쪽 같이.</summary>
    private void ApplyHandleSlope(MotionAsset motion, KeyRef keyRef, bool inward, Pixel handleEnd)
    {
        if (keyRef.Resolve(motion) is not { } original || !_previewKeys.TryGetValue(keyRef, out KeyAsset? preview))
        {
            return;
        }

        Pixel origin = ToPixel(ScreenOf(keyRef.Curve, original.T, original.V));
        float slope = (float)HandleMath.SlopeFromHandle(origin, handleEnd, inward, CameraOf(keyRef.Curve));

        preview.Tangent = TangentMode.Free;
        if (original.Broken)
        {
            if (inward)
            {
                preview.InTangent = slope;
            }
            else
            {
                preview.OutTangent = slope;
            }
        }
        else
        {
            preview.InTangent = slope;
            preview.OutTangent = slope;
        }
    }
}
