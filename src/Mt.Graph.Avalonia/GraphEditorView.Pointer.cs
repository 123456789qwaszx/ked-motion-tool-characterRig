using Avalonia;
using Avalonia.Input;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.App.Views;

public sealed partial class GraphEditorView
{
    private const double DragThreshold = 3;
    private enum Drag { None, Keys, KeysAxis, CurveInsert, InHandle, OutHandle, Handles, Box, Pan, Scrub, Zoom, Scale, Lasso, RegionLeft, RegionRight, RegionTop, RegionBottom }

    private Drag _drag = Drag.None;
    private Point _dragStart;
    private Point _dragNow;
    private bool _dragMoved;
    private KeyRef _handleKey;
    private KeyRef? _grabbedKey;
    private bool _addToSelection;
    private bool? _horizontalAxis;
    private readonly List<Point> _lasso = new();
    private GraphPoint _scalePivot;
    private double _regionEdge;
    private GraphCamera _panStart;
    private readonly PointerDrag _interaction;

    public bool IsInteracting => _interaction.Active;

    public bool CancelInteraction() => _interaction.Cancel();

    private void ResetDrag()
    {
        ClearTangentPreview();
        _dragMoved = false;
        _preview.Clear();
        _previewKeys.Clear();
        _handleDrag.Clear();
        _lasso.Clear();
        _drag = Drag.None;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_interaction.Active) return;
        Focus();

        PointerPoint point = e.GetCurrentPoint(this);
        Point at = point.Position;
        var buttons = point.Properties;
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        MotionAsset? motion = Motion;

        // Alt 내비게이션은 도구와 선택보다 먼저 처리한다.
        if (alt && (buttons.IsMiddleButtonPressed || buttons.IsLeftButtonPressed))
            StartDrag(Drag.Pan, at, e);
        else if (alt && buttons.IsRightButtonPressed)
            StartDrag(Drag.Zoom, at, e);
        else if (buttons.IsMiddleButtonPressed)
            PressMiddle(motion, at, e);
        else if (buttons.IsRightButtonPressed)
            PressRight(motion, at, e);
        else if (buttons.IsLeftButtonPressed)
            PressLeft(motion, at, e);
    }

    private void PressMiddle(MotionAsset? motion, Point at, PointerPressedEventArgs e)
    {
        if (motion is null) return;

        if (_selectedHandles.Count > 0 && BeginHandleDrag(motion))
            StartDrag(Drag.Handles, at, e);
        else if (_selection.Count > 0)
            StartKeyDrag(motion, Drag.Keys, at, e);
        else if (_selectedCurves.Count > 0)
            StartDrag(Drag.CurveInsert, at, e);
    }

    private void PressRight(MotionAsset? motion, Point at, PointerPressedEventArgs e)
    {
        // 선택 둘레에서는 처음 움직인 축으로 고정한다. 빈 곳에서는 팬한다.
        if (motion is not null && _selection.Count > 0
            && SelectionScreenBounds(motion) is { } bounds && bounds.Inflate(12).Contains(at))
            StartKeyDrag(motion, Drag.KeysAxis, at, e);
        else
            StartDrag(Drag.Pan, at, e);
    }

    private void PressLeft(MotionAsset? motion, Point at, PointerPressedEventArgs e)
    {
        if (at.Y < Plot.Y)
        {
            CurrentTime = Math.Max(0, SnapTime(ToGraph(at).T));
            StartDrag(Drag.Scrub, at, e);
            return;
        }
        if (motion is null || _editor is null || _motionName is null) return;

        Pixel pixel = ToPixel(at);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.ClickCount == 2)
        {
            InsertKeyAt(motion, at);
            e.Handled = true;
        }
        else if (TryHitHandle(motion, pixel, out KeyRef handle, out bool inward))
        {
            _handleKey = handle;
            BeginPreview(motion, [handle.Curve]);
            StartDrag(inward ? Drag.InHandle : Drag.OutHandle, at, e);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            // 선택은 도프시트와 공유한다. 캡처가 끝날 때까지 기존 선택을 유지한다.
            _lasso.Add(at);
            StartDrag(Drag.Lasso, at, e);
        }
        else if (_selection.Count > 0 && Tool == GraphTool.Region && RegionDragAt(at) is { } region)
            StartKeyDrag(motion, region, at, e);
        else if (_selection.Count > 0 && Tool == GraphTool.Scale)
        {
            _scalePivot = SelectionCenter(motion);
            StartKeyDrag(motion, Drag.Scale, at, e);
        }
        else if (GraphHitTest.TryNearest(KeyCandidates(motion), pixel, GraphHitTest.KeyRadius, out KeyRef key))
            PressKey(motion, key, shift, at, e);
        else if (TryHitCurve(motion, pixel, 6, out CurveRef curve))
        {
            if (!shift) _selection.Clear();
            SelectCurve(curve, additive: shift);
            e.Handled = true;
        }
        else
            StartDrag(Drag.Box, at, e);
    }

    private void PressKey(MotionAsset motion, KeyRef key, bool shift, Point at, PointerPressedEventArgs e)
    {
        if (shift) _selection.Toggle(key);
        else if (!_selection.Contains(key)) _selection.Set([key]);

        if (Tool == GraphTool.Move && _selection.Contains(key))
            StartKeyDrag(motion, Drag.Keys, at, e, key);
        else
        {
            InvalidateVisual();
            e.Handled = true;
        }
    }

    private Drag? RegionDragAt(Point at)
    {
        if (_region is not { } region) return null;
        Rect box = RegionScreenRect(region);
        const double edge = 7;
        if (!box.Inflate(edge).Contains(at)) return null;

        // 7px 이내의 모서리는 반대편을 고정한다. 가로와 세로가 겹치면 시간 축이 우선이다.
        if (Math.Abs(at.X - box.X) <= edge)
        {
            _scalePivot = new GraphPoint(region.T1, region.V0);
            _regionEdge = region.T0;
            return Drag.RegionLeft;
        }
        if (Math.Abs(at.X - box.Right) <= edge)
        {
            _scalePivot = new GraphPoint(region.T0, region.V0);
            _regionEdge = region.T1;
            return Drag.RegionRight;
        }
        if (Math.Abs(at.Y - box.Y) <= edge)
        {
            _scalePivot = new GraphPoint(region.T0, region.V0);
            _regionEdge = region.V1;
            return Drag.RegionTop;
        }
        if (Math.Abs(at.Y - box.Bottom) <= edge)
        {
            _scalePivot = new GraphPoint(region.T0, region.V1);
            _regionEdge = region.V0;
            return Drag.RegionBottom;
        }
        return Drag.Keys;
    }

    private void StartKeyDrag(MotionAsset motion, Drag drag, Point at, PointerPressedEventArgs e, KeyRef? grabbed = null)
    {
        BeginPreview(motion, _selection.Select(k => k.Curve).Distinct());
        StartDrag(drag, at, e, grabbed);
    }

    private void StartDrag(Drag drag, Point at, PointerPressedEventArgs e, KeyRef? grabbed = null)
    {
        _grabbedKey = grabbed;
        _drag = drag;
        _dragStart = _dragNow = at;
        _dragMoved = false;
        _horizontalAxis = null;
        _addToSelection = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (drag is Drag.Pan or Drag.Zoom) _panStart = Camera;
        _interaction.Begin(e.Pointer);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_interaction.Owns(e.Pointer) || _drag == Drag.None) return;

        _dragNow = e.GetPosition(this);
        double dx = _dragNow.X - _dragStart.X;
        double dy = _dragNow.Y - _dragStart.Y;
        if (!_dragMoved && _drag is not (Drag.Pan or Drag.Zoom or Drag.Scrub or Drag.Box or Drag.Lasso)
            && Math.Abs(dx) < DragThreshold && Math.Abs(dy) < DragThreshold) return;

        _dragMoved = true;
        switch (_drag)
        {
            case Drag.Pan:
                Camera = _panStart.Pan(dx, dy);
                break;
            case Drag.Scrub:
                CurrentTime = Math.Max(0, SnapTime(ToGraph(_dragNow).T));
                break;
            case Drag.Zoom:
                Camera = _panStart.ZoomAt(ToPlotPixel(_dragStart), Plot.Height, Math.Pow(1.01, dx), Math.Pow(1.01, -dy));
                break;
            case Drag.Lasso:
                _lasso.Add(_dragNow);
                break;
            case Drag.Box:
            case Drag.CurveInsert:
                break;
            default:
                if (Motion is { } motion) PreviewDrag(motion, dx, dy, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;
        }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_interaction.Finish(e.Pointer)) return;

        // 확정 과정에서 편집기와 선택 알림이 동기적으로 돌아와도 같은 드래그를 다시 끝내지 않는다.
        Drag drag = _drag;
        _drag = Drag.None;
        try
        {
            ClearTangentPreview();
            if (Motion is { } motion)
                CommitDrag(motion, drag, e.InitialPressMouseButton);
        }
        finally
        {
            ResetDrag();
        }
        e.Handled = true;
    }

    private void CommitDrag(MotionAsset motion, Drag drag, MouseButton button)
    {
        switch (drag)
        {
            case Drag.CurveInsert:
            case Drag.Keys when !_dragMoved:
                if (button == MouseButton.Middle && !_dragMoved && _selectedCurves.Count > 0)
                    InsertKeysOnSelectedCurves(ToGraph(_dragStart).T);
                break;
            case Drag.Keys:
            case Drag.KeysAxis:
            case Drag.Scale:
            case Drag.RegionLeft:
            case Drag.RegionRight:
            case Drag.RegionTop:
            case Drag.RegionBottom:
                if (_dragMoved) CommitMove(motion);
                break;
            case Drag.InHandle:
            case Drag.OutHandle:
            case Drag.Handles:
                if (_dragMoved) CommitHandles(drag);
                break;
            case Drag.Lasso:
                SelectAreaKeys(GraphHitTest.InPolygon(KeyCandidates(motion), _lasso.Select(ToPixel).ToList()));
                break;
            case Drag.Box:
                CommitBox(motion);
                CurveFocusChanged?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private void CommitHandles(Drag drag)
    {
        if (_editor is not { } editor || _motionName is not { } name) return;
        if (drag != Drag.Handles)
        {
            if (!_flags.IsLocked(_handleKey.Curve) && _previewKeys.TryGetValue(_handleKey, out var preview))
                editor.SetTangents(name, _handleKey, preview.InTangent, preview.OutTangent);
            return;
        }

        // 한 키의 양쪽이 선택돼도 한 번만 쓴다. 변경 알림으로 초기화되는 핸들 선택은 확정 후 복원한다.
        var keep = _selectedHandles.ToList();
        var edits = _handleDrag.Select(h => h.Handle.Key).Distinct()
            .Where(k => !_flags.IsLocked(k.Curve) && _previewKeys.ContainsKey(k))
            .Select(k => (Key: k, Preview: _previewKeys[k])).ToList();
        editor.Batch(() =>
        {
            foreach (var (key, preview) in edits)
                editor.SetTangents(name, key, preview.InTangent, preview.OutTangent);
        });
        _selectedHandles.UnionWith(keep);
    }

    private void SelectAreaKeys(List<KeyRef> keys)
    {
        if (_addToSelection)
        {
            _selection.AddRange(keys);
            return;
        }
        _selectedHandles.Clear();
        _selection.Set(keys);
    }

    private void CommitBox(MotionAsset motion)
    {
        Pixel a = ToPixel(_dragStart);
        Pixel b = ToPixel(_dragNow);
        List<KeyRef> keys = _dragMoved ? GraphHitTest.InBox(KeyCandidates(motion), a, b) : [];

        // 키가 없고 핸들 끝만 포함하면 기존 키를 유지한 채 핸들을 고른다.
        if (_dragMoved && keys.Count == 0)
        {
            var handles = GraphHitTest.InBox(HandleCandidates(motion), a, b);
            if (handles.Count > 0)
            {
                if (!_addToSelection) _selectedHandles.Clear();
                _selectedHandles.UnionWith(handles);
                return;
            }
        }

        if (!_addToSelection) _selectedCurves.Clear();
        SelectAreaKeys(keys);
        if (_dragMoved && keys.Count == 0) _selectedCurves.UnionWith(CurvesInBox(motion, a, b));
    }

    /// <summary>드래그 확정 — 건드린 커브마다 키 목록을 통째로, 한 번의 조작으로. 선택은 새 시각으로 다시 푼다.</summary>
    private void CommitMove(MotionAsset motion)
    {
        if (_editor is null || _motionName is null)
        {
            return;
        }

        var moved = new List<(CurveRef Curve, float T)>();

        foreach (KeyRef keyRef in _selection)
        {
            if (_previewKeys.TryGetValue(keyRef, out KeyAsset? preview))
            {
                moved.Add((keyRef.Curve, preview.T));
            }
        }

        if (_preview.Keys.Any(_flags.IsLocked) || PreviewCollision() is not null) return;
        var edits = _preview.Select(pair => (pair.Key, (IEnumerable<KeyAsset>)pair.Value)).ToList();
        _selection.EditWithSelection(_editor, _motionName, () => Motion, () =>
        {
            _editor.SetKeysMany(_motionName, edits);
            SelectByTime(moved);
        });
        UpdateRegion();
    }

    /// <summary>더블클릭 — 가장 가까운 보이는 커브 위, 그 시각(스냅)에 키.</summary>
    private void InsertKeyAt(MotionAsset motion, Point position)
    {
        if (_editor is null || _motionName is null || !TryHitCurve(motion, ToPixel(position), 14, out var target)
            || target.Resolve(motion) is not { } targetCurve)
        {
            return;
        }

        float t = (float)SnapTime(ToGraph(position).T);
        _editor.SetKeysMany(_motionName, new[] { (target, (IEnumerable<KeyAsset>)KeyOps.WithKeyOnCurve(targetCurve.Keys, t)) });
        SelectByTime(new[] { (target, t) });
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        double factor = e.Delta.Y > 0 ? 1.15 : 1 / 1.15;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        double timeFactor = shift ? 1 : factor;
        double valueFactor = ctrl ? 1 : factor;

        Camera = Camera.ZoomAt(ToPlotPixel(e.GetPosition(this)), Plot.Height, timeFactor, valueFactor);
        InvalidateVisual();
        e.Handled = true;
    }
}
