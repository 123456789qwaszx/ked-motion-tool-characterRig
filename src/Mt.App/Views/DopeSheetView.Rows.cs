using Avalonia;
using Avalonia.Media;
using Mt.Authoring.Graph;

namespace Mt.App.Views;

public sealed partial class DopeSheetView
{
    private int _firstRow;
    private double _wheelRows;
    private readonly Dictionary<CurveRef, int> _selectedCounts = new();
    private int PageRows => Math.Max(1, (int)(LaneRect.Height / RowHeight));
    private int LastPage => Math.Max(0, _rows.Count - PageRows);
    private int VisibleEnd => Math.Min(_rows.Count, _firstRow + (int)Math.Ceiling(LaneRect.Height / RowHeight));

    internal int OffscreenKeys
    {
        get
        {
            int count = _selection.Count;
            for (int i = _firstRow; i < Math.Min(_rows.Count, _firstRow + PageRows); i++)
                if (_rows[i].Curve is { } curve) count -= _selectedCounts.GetValueOrDefault(curve);
            return count;
        }
    }

    private void ScrollRows(int delta)
    {
        _firstRow = Math.Clamp(_firstRow + delta, 0, LastPage);
        InvalidateVisual();
    }

    private void UpdateRowSelection()
    {
        _selectedCounts.Clear();
        foreach (var key in _selection)
            _selectedCounts[key.Curve] = _selectedCounts.GetValueOrDefault(key.Curve) + 1;
        RevealSelection();
    }

    // 여러 축을 고른 경우 화면을 임의로 옮기지 않는다. 접은 노드는 요약 행을 유지한다.
    private void RevealSelection()
    {
        if (_selectedCounts.Count != 1 || Bounds.Height <= RulerHeight + RangeHeight) return;
        var curve = _selectedCounts.Keys.First();
        int i = _rows.FindIndex(row => row.Curve == curve);
        if (i < 0) i = _rows.FindIndex(row => row.Level == DopeRowLevel.Node && row.Node == curve.Node);
        if (i < 0) return;
        if (i < _firstRow) ScrollRows(i - _firstRow);
        else if (i >= _firstRow + PageRows) ScrollRows(i + 1 - PageRows - _firstRow);
    }

    private void DrawRowHeader(DrawingContext context)
    {
        if (_rows.Count == 0) return;
        using var clip = context.PushClip(new Rect(0, 0, LaneStart, Bounds.Height));
        string summary = _selection.Count == 0 ? "채널" : $"선택 {_selection.Count}키 · {_selectedCounts.Count}축";
        int hidden = OffscreenKeys;
        if (hidden > 0) summary += $" · 행 밖 {hidden}키";
        DrawLabel(context, summary, new Point(8, 2), hidden > 0 ? Brushes.Orange : LabelBrush);
        if (LastPage == 0) return;
        DrawLabel(context, $"{_firstRow + 1}–{_firstRow + PageRows} / {_rows.Count}행   휠 ↕", new Point(8, 17), DimLabelBrush);
        double unit = LaneRect.Height / _rows.Count;
        context.FillRectangle(EditorMarkers.Accent, new Rect(Math.Max(0, LaneStart - 5),
            LaneRect.Top + unit * _firstRow, 3, unit * PageRows), 1.5f);
    }
}
